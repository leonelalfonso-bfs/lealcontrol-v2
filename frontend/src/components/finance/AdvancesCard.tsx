import { useEffect, useState } from "react";
import { api } from "../../api/client";
import type { AdvanceDocument, OpenInvoice, PartyAdvances } from "../../api/types";
import { documentLabel } from "../../lib/documents";
import { Modal } from "../ui/Modal";

const money = (n: number, currency: string) => new Intl.NumberFormat("es-AR", { style: "currency", currency }).format(n || 0);
const day = (value: string) => value.slice(0, 10).split("-").reverse().map(Number).join("/");
const round = (n: number) => Math.round(n * 100) / 100;
const parse = (text: string) => round(Number(text.includes(",") ? text.replace(/\./g, "").replace(",", ".") : text) || 0);
const show = (n: number) => (n > 0 ? String(round(n)).replace(".", ",") : "");

/** Lo que quedó a cuenta de cobros y pagos, para aplicarlo a facturas pendientes. No mueve plata. */
export function AdvancesCard({ partyId, version, onChanged }: { partyId: string; version: unknown; onChanged: () => void }) {
  const [data, setData] = useState<PartyAdvances | null>(null);
  const [selected, setSelected] = useState<AdvanceDocument | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    api.getAdvances(partyId)
      .then((r) => { if (!cancelled) { setData(r); setError(null); } })
      .catch((e) => { if (!cancelled) setError(e instanceof Error ? e.message : "No se pudieron cargar los anticipos."); });
    return () => { cancelled = true; };
  }, [partyId, version]);

  if (error) return <div className="alert error" role="alert" style={{ marginTop: 16 }}>{error}</div>;
  if (!data?.documents.length) return null;

  const remove = async (document: AdvanceDocument, imputationId: string, invoice: string) => {
    const reason = window.prompt(`¿Por qué se quita la factura ${invoice}? El importe vuelve a quedar a cuenta y queda registrado con tu usuario.`);
    if (!reason?.trim()) return;
    try {
      await api.removeAppliedAdvance(document.side, imputationId, reason.trim());
      onChanged();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo quitar.");
    }
  };

  return (
    <section className="card pad" style={{ marginTop: 16 }} aria-label="Anticipos">
      <strong>Anticipos</strong>
      <div className="stack" style={{ gap: 10, marginTop: 8 }}>
        {data.documents.map((d) => (
          <div key={d.id}>
            <div className="toolbar" style={{ gap: 10, flexWrap: "wrap", alignItems: "center" }}>
              <span>
                {d.side === "collections" ? "Recibo" : "Orden de pago"} {d.number} · {day(d.date)}:{" "}
                {d.available > 0.01 ? <><strong>{money(d.available, d.currency)}</strong> a cuenta</> : "aplicado por completo"}
              </span>
              {d.available > 0.01 && (
                (d.side === "collections" ? data.receivables : data.payables).length
                  ? <button type="button" className="btn compact" onClick={() => setSelected(d)}>Aplicar a facturas</button>
                  : <span className="muted t-small">Sin facturas pendientes para aplicarlo.</span>
              )}
            </div>
            {d.applied.map((a) => (
              <div key={a.imputationId} className="muted t-small">
                {money(a.amount, d.currency)} a la factura {a.invoiceNumber} · {a.appliedBy}, {new Date(a.atUtc).toLocaleDateString("es-AR")}{" "}
                <button type="button" className="btn ghost compact" onClick={() => void remove(d, a.imputationId, a.invoiceNumber)}>Quitar</button>
              </div>
            ))}
          </div>
        ))}
      </div>
      {selected && (
        <ApplyModal document={selected} invoices={selected.side === "collections" ? data.receivables : data.payables}
          onClose={() => setSelected(null)} onDone={() => { setSelected(null); onChanged(); }} />
      )}
    </section>
  );
}

function ApplyModal({ document, invoices, onClose, onDone }: {
  document: AdvanceDocument; invoices: OpenInvoice[]; onClose: () => void; onDone: () => void;
}) {
  // Un anticipo en dólares no cancela facturas en pesos; una Proforma se cobra en recibo aparte.
  const usable = invoices.filter((i) => (document.currency === "ARS" || i.currency === document.currency)
    && !(document.side === "collections" && i.invoiceType === "Proforma"));
  const needsRate = document.currency === "ARS" && usable.some((i) => i.currency !== "ARS");
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [rateText, setRateText] = useState(document.exchangeRate ? show(document.exchangeRate) : "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!needsRate || document.exchangeRate) return;
    api.getBnaRate("divisa", document.date.slice(0, 10)).then((r) => { const sell = (r.previous ?? r.current)?.sell; if (sell) setRateText((text) => text || String(sell).replace(".", ",")); }).catch(() => undefined);
  }, [document, needsRate]);

  const rate = Number(rateText.replace(",", ".")) || 0;
  const total = round(usable.reduce((sum, i) => sum + parse(amounts[i.id] ?? ""), 0));
  const left = round(document.available - total);
  const limit = (i: OpenInvoice) => i.currency === document.currency ? i.pending : round(i.pending * rate);
  const fill = (i: OpenInvoice) => {
    const free = left + parse(amounts[i.id] ?? "");
    setAmounts({ ...amounts, [i.id]: show(Math.min(limit(i), free)) });
  };
  const usesRate = usable.some((i) => i.currency !== document.currency && parse(amounts[i.id] ?? "") > 0);

  const save = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.applyAdvance(document.side, document.id, {
        items: usable.map((i) => ({ invoiceId: i.id, amount: parse(amounts[i.id] ?? "") })).filter((i) => i.amount > 0),
        exchangeRate: usesRate ? rate : undefined
      });
      onDone();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo aplicar.");
      setBusy(false);
    }
  };

  return (
    <Modal open onClose={onClose} title={`Aplicar ${document.number} a facturas`} closeOnOverlay={false} contentStyle={{ maxWidth: 720 }}
      footer={(
        <>
          <button type="button" className="btn ghost" onClick={onClose}>Cancelar</button>
          <button type="button" className="btn" disabled={busy || total <= 0 || left < 0 || (usesRate && rate <= 1)} onClick={() => void save()}>
            {busy ? "Guardando…" : "Aplicar"}
          </button>
        </>
      )}>
      <div className="stack" style={{ gap: 12 }}>
        {error && <div className="alert error" role="alert">{error}</div>}
        <p style={{ margin: 0 }}>
          A cuenta: <strong>{money(document.available, document.currency)}</strong>. Queda sin aplicar:{" "}
          <strong className={left < 0 ? "t-danger" : undefined}>{money(left, document.currency)}</strong>
        </p>
        {needsRate && (
          <label>Cotización del día del {document.side === "collections" ? "cobro" : "pago"} ({day(document.date)}), para las facturas en dólares
            <input inputMode="decimal" value={rateText} disabled={Boolean(document.exchangeRate)} onChange={(e) => setRateText(e.target.value)} />
            <span className="muted t-small">{document.exchangeRate ? "La que se guardó con el documento." : "Banco Nación, divisa vendedor. Podés cambiarla por la acordada."}</span>
          </label>
        )}
        {usable.length === 0 ? <p className="muted" style={{ margin: 0 }}>No hay facturas en la moneda de este anticipo.</p> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Factura</th><th className="t-right">Saldo</th><th className="t-right">Aplicar ({document.currency === "USD" ? "US$" : "$"})</th></tr></thead>
              <tbody>
                {usable.map((i) => (
                  <tr key={i.id}>
                    <td>{documentLabel(i.invoiceType)} {i.number}</td>
                    <td className="t-right">{money(i.pending, i.currency)}</td>
                    <td className="t-right" style={{ whiteSpace: "nowrap" }}>
                      <button type="button" className="btn ghost compact" disabled={i.currency !== document.currency && rate <= 1} onClick={() => fill(i)}>Todo</button>{" "}
                      <input inputMode="decimal" aria-label={`Importe para ${i.number}`} style={{ width: 130, textAlign: "right", display: "inline-block" }}
                        value={amounts[i.id] ?? ""} onChange={(e) => setAmounts({ ...amounts, [i.id]: e.target.value })} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </Modal>
  );
}
