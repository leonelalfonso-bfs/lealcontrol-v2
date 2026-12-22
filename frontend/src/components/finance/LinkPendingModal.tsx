import { useEffect, useState } from "react";
import { api } from "../../api/client";
import { businessDate } from "../../lib/dates";
import { Modal } from "../ui/Modal";

type Options = Awaited<ReturnType<typeof api.listPendingForBankRow>>;

const money = (n: number, c = "ARS") => new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);

/**
 * Une a mano un renglón del extracto con uno o varios movimientos "Pendiente banco" (cobros, depósitos de cheques,
 * pagos) que suman su importe, o con un cheque de ese importe: el emitido pasa a Debitado y el recibido a Acreditado.
 * Queda un solo movimiento conciliado, con el vínculo al documento.
 */
export function LinkPendingModal({ accountId, row, onClose, onDone }: {
  accountId: string;
  row: { id: string; operationDateUtc: string; description: string; amount: number; currency: string; kind: string } | null;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [options, setOptions] = useState<Options | null>(null);
  const [chosen, setChosen] = useState<string[]>([]);
  const [chequeId, setChequeId] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!row) return;
    setOptions(null);
    setChosen([]);
    setChequeId("");
    setError(null);
    api.listPendingForBankRow(accountId, row.id)
      .then((list) => {
        setOptions(list);
        const exact = list.pending.filter((p) => p.amount === row.amount);
        const cheques = list.cheques.filter((c) => !c.blocked);
        if (exact.length === 1 && cheques.length === 0) setChosen([exact[0].id]);
        else if (cheques.length === 1 && exact.length === 0) setChequeId(cheques[0].id);
      })
      .catch((err) => setError(err instanceof Error ? err.message : "No se pudieron leer los pendientes."));
  }, [accountId, row]);

  if (!row) return null;
  const total = (options?.pending ?? []).filter((p) => chosen.includes(p.id)).reduce((sum, p) => sum + p.amount, 0);
  const isDebit = row.kind === "Debit";
  const matches = Math.abs(total - row.amount) < 0.005;

  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      if (chequeId) {
        await api.linkChequeToBankRow(chequeId, accountId, row.id);
        onDone(isDebit ? "Cheque debitado: el movimiento quedó conciliado con su orden de pago." : "Cheque acreditado: el movimiento quedó conciliado.");
      } else {
        await api.linkPendingToBankRow(accountId, row.id, chosen);
        onDone("Movimientos unidos: quedó uno solo, conciliado.");
      }
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo vincular.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal
      open
      onClose={onClose}
      title="🔗 Vincular con un cheque o un pendiente"
      footer={
        <>
          <button type="button" className="btn ghost" onClick={onClose}>Cancelar</button>
          <button type="button" className="btn" disabled={(!chequeId && !matches) || busy} onClick={() => void confirm()}>
            {busy ? "Uniendo…" : chequeId ? "Vincular cheque" : "Unir"}
          </button>
        </>
      }
    >
      <p style={{ marginTop: 0 }}>
        Renglón del banco: <strong>{businessDate(row.operationDateUtc)}</strong> · {row.description} ·{" "}
        <strong>{money(row.amount, row.currency)}</strong>
      </p>
      {error && <div className="alert">{error}</div>}
      {!options ? (
        <p className="muted">Buscando pendientes…</p>
      ) : (
        <>
      {options.cheques.length > 0 && (
        <table style={{ marginBottom: 12 }}>
          <thead>
            <tr><th></th><th>{isDebit ? "Cheque emitido" : "Cheque en cartera"}</th><th>{isDebit ? "Entregado a" : "Recibido de"}</th><th>Vence</th><th className="t-right">Importe</th></tr>
          </thead>
          <tbody>
            {options.cheques.map((c) => (
              <tr key={c.id}>
                <td>
                  <input type="checkbox" checked={chequeId === c.id} disabled={!!c.blocked} aria-label={`Cheque ${c.checkNumber}`}
                    onChange={(e) => { setChequeId(e.target.checked ? c.id : ""); setChosen([]); }} />
                </td>
                <td>N° {c.checkNumber}{c.orderNumber && <span className="muted"> · {c.orderNumber}</span>}
                  {c.blocked && <div className="t-small t-warn">{c.blocked}</div>}</td>
                <td>{c.party || "—"}</td>
                <td>{c.dueDateUtc ? businessDate(c.dueDateUtc) : "—"}</td>
                <td className="t-right t-mono">{money(c.amount, row.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {options.pending.length === 0 ? (
        options.cheques.length === 0 && <p className="muted">No hay cheques de este importe ni movimientos “Pendiente banco” del mismo tipo en esta cuenta.</p>
      ) : (
        <table>
          <thead>
            <tr><th></th><th>Fecha</th><th>Movimiento</th><th className="t-right">Importe</th></tr>
          </thead>
          <tbody>
            {options.pending.map((p) => (
              <tr key={p.id}>
                <td>
                  <input type="checkbox" checked={chosen.includes(p.id)}
                    onChange={(e) => { setChequeId(""); setChosen((c) => e.target.checked ? [...c, p.id] : c.filter((id) => id !== p.id)); }} />
                </td>
                <td>{businessDate(p.operationDateUtc)}</td>
                <td>{p.description}</td>
                <td className="t-right t-mono">{money(p.amount, row.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
        </>
      )}
      {!chequeId && (options?.pending.length ?? 0) > 0 && <p className={matches ? "t-ok t-small" : "muted t-small"}>
        Elegidos: {money(total, row.currency)} de {money(row.amount, row.currency)}.
        {!matches && " Tienen que sumar exactamente el importe del banco (por ejemplo, varios cheques de un mismo depósito)."}
      </p>}
    </Modal>
  );
}
