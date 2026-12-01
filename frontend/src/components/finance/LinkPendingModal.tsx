import { useEffect, useState } from "react";
import { api } from "../../api/client";
import { businessDate } from "../../lib/dates";
import { Modal } from "../ui/Modal";

type Pending = { id: string; operationDateUtc: string; description: string; amount: number; externalReference?: string | null };

const money = (n: number, c = "ARS") => new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);

/**
 * Une a mano un renglón del extracto con uno o varios movimientos "Pendiente banco" (cobros, depósitos de cheques,
 * pagos) que suman su importe. Queda un solo movimiento conciliado, con el vínculo al documento.
 */
export function LinkPendingModal({ accountId, row, onClose, onDone }: {
  accountId: string;
  row: { id: string; operationDateUtc: string; description: string; amount: number; currency: string } | null;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [options, setOptions] = useState<Pending[] | null>(null);
  const [chosen, setChosen] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!row) return;
    setOptions(null);
    setChosen([]);
    setError(null);
    api.listPendingForBankRow(accountId, row.id)
      .then((list) => {
        setOptions(list);
        const exact = list.filter((p) => p.amount === row.amount);
        if (exact.length === 1) setChosen([exact[0].id]);
      })
      .catch((err) => setError(err instanceof Error ? err.message : "No se pudieron leer los pendientes."));
  }, [accountId, row]);

  if (!row) return null;
  const total = (options ?? []).filter((p) => chosen.includes(p.id)).reduce((sum, p) => sum + p.amount, 0);
  const matches = Math.abs(total - row.amount) < 0.005;

  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.linkPendingToBankRow(accountId, row.id, chosen);
      onDone("Movimientos unidos: quedó uno solo, conciliado.");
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
      title="🔗 Vincular con un pendiente"
      footer={
        <>
          <button type="button" className="btn ghost" onClick={onClose}>Cancelar</button>
          <button type="button" className="btn" disabled={!matches || busy} onClick={() => void confirm()}>
            {busy ? "Uniendo…" : "Unir"}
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
      ) : options.length === 0 ? (
        <p className="muted">No hay movimientos “Pendiente banco” del mismo tipo en esta cuenta.</p>
      ) : (
        <table>
          <thead>
            <tr><th></th><th>Fecha</th><th>Movimiento</th><th className="t-right">Importe</th></tr>
          </thead>
          <tbody>
            {options.map((p) => (
              <tr key={p.id}>
                <td>
                  <input type="checkbox" checked={chosen.includes(p.id)}
                    onChange={(e) => setChosen((c) => e.target.checked ? [...c, p.id] : c.filter((id) => id !== p.id))} />
                </td>
                <td>{businessDate(p.operationDateUtc)}</td>
                <td>{p.description}</td>
                <td className="t-right t-mono">{money(p.amount, row.currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className={matches ? "t-ok t-small" : "muted t-small"}>
        Elegidos: {money(total, row.currency)} de {money(row.amount, row.currency)}.
        {!matches && " Tienen que sumar exactamente el importe del banco (por ejemplo, varios cheques de un mismo depósito)."}
      </p>
    </Modal>
  );
}
