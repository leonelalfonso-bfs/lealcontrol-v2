import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { PurchaseInvoice } from "../../api/types";
import { matchesSearch, parseSearch } from "../../lib/search";
import { Modal } from "../ui/Modal";
import { SearchField } from "../ui/SearchField";
import { businessDate } from "../../lib/dates";

const money = (n: number, c: string) => new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n || 0);

/** Facturas de compra anuladas, para consulta: no se borran ni se pueden modificar. */
export function CancelledPurchaseInvoices({ open, onClose }: { open: boolean; onClose: () => void }) {
  const [invoices, setInvoices] = useState<PurchaseInvoice[] | null>(null);
  const [search, setSearch] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setInvoices(null);
    setError(null);
    api.listPurchaseInvoices("", "Cancelled").then(setInvoices)
      .catch((e) => setError(e instanceof Error ? e.message : "No se pudieron cargar las facturas anuladas."));
  }, [open]);

  const rows = useMemo(() => {
    const tokens = parseSearch(search);
    return (invoices ?? [])
      .filter((i) => matchesSearch(tokens, i.formattedNumber, i.supplierName, i.supplierDocument, i.cancelledBy, i.cancellationReason))
      .sort((a, b) => (b.cancelledAtUtc ?? "").localeCompare(a.cancelledAtUtc ?? ""));
  }, [invoices, search]);

  return (
    <Modal open={open} onClose={onClose} title="🗂 Facturas de compra anuladas" contentStyle={{ maxWidth: 1000, width: "95vw" }}>
      <p className="muted">No se deben, no se pagan y no entran en ningún total. Quedan acá para consultarlas.</p>
      <SearchField value={search} onChange={setSearch} resultCount={rows.length} placeholder="Buscar por número, proveedor, motivo o quién la anuló" />
      {error ? <div className="alert t-danger">{error}</div>
        : !invoices ? <p className="muted">Cargando…</p>
        : rows.length === 0 ? <p className="muted">{invoices.length === 0 ? "No hay facturas anuladas." : "Ninguna coincide con la búsqueda."}</p>
        : (
          <div className="table-wrap" style={{ marginTop: 12 }}>
            <table>
              <thead>
                <tr><th>Comprobante</th><th>Proveedor</th><th className="t-right">Total</th><th>Anulada</th><th>Motivo</th></tr>
              </thead>
              <tbody>
                {rows.map((i) => (
                  <tr key={i.id}>
                    <td>
                      <Link className="t-strong t-mono" to={`/compras/facturas/${i.id}`}>{i.invoiceType} {i.formattedNumber}</Link>
                      <div className="muted t-small">Emitida {businessDate(i.issueDate)}</div>
                    </td>
                    <td>{i.supplierName}<div className="muted t-small">CUIT: {i.supplierDocument}</div></td>
                    <td className="t-right t-mono">{money(i.total, i.currency)}</td>
                    <td>
                      {i.cancelledAtUtc
                        ? <>{new Date(i.cancelledAtUtc).toLocaleString("es-AR")}<div className="muted t-small">{i.cancelledBy}</div></>
                        : <span className="muted t-small">No se registraba cuándo ni quién</span>}
                    </td>
                    <td>{i.cancellationReason || <span className="muted">Sin motivo</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
    </Modal>
  );
}
