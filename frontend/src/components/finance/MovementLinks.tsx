import { Link } from "react-router-dom";
import type { MovementLink } from "../../api/types";

const money = (n: number, c: string) => new Intl.NumberFormat("es-AR", { style: "currency", currency: c || "ARS" }).format(n);

function title(l: MovementLink): string {
  switch (l.type) {
    case "PaymentOrder": return `Orden de pago ${l.number}`;
    case "CollectionReceipt": return `Recibo ${l.number}`;
    case "Cheque": return `Cheque N° ${l.number}`;
    case "ExpenseReport": return `Rendición ${l.number}`;
    case "Transfer": return `Transferencia con ${l.partyName}`;
    default: return "El documento vinculado ya no existe";
  }
}

const url = (l: MovementLink): string | null =>
  l.type === "PaymentOrder" ? `/finanzas/pagos/${l.id}/imprimir`
    : l.type === "CollectionReceipt" ? `/finanzas/cobranzas/${l.id}/imprimir`
      : l.type === "Cheque" ? "/finanzas/echeqs"
        : l.type === "ExpenseReport" ? `/finanzas/rendiciones/${l.id}` : null;

/** Todo el vínculo en una línea: para buscar y para el Excel. */
export const linkText = (l: MovementLink): string =>
  [title(l), l.type !== "Transfer" && l.partyName, ...l.invoices.map((i) => `Factura ${i.number}`.trim()), l.onAccount > 0.01 && `A cuenta ${money(l.onAccount, l.currency)}`]
    .filter(Boolean).join(" · ");

/** A qué corresponde un movimiento del banco: el pago o cobro, sus facturas y lo que quedó sin aplicar. */
export function MovementLinks({ movement, closedAlone }: {
  movement: { links: MovementLink[]; conceptName?: string; currency: string };
  closedAlone: boolean;
}) {
  if (closedAlone)
    return <div className="t-small muted" style={{ marginTop: 6 }}>Cerrado sin pago ni cobro: no canceló ninguna factura</div>;
  if (movement.links.length === 0) return null;
  return <div style={{ marginTop: 6 }}><LinkList links={movement.links} /></div>;
}

/** Cada documento vinculado, con sus facturas y lo que quedó a cuenta. */
export function LinkList({ links, hideParty }: { links: MovementLink[]; hideParty?: boolean }) {
  return (
    <div className="t-small" style={{ minWidth: hideParty ? 140 : 190, display: "grid", gap: 4 }}>
      {links.map((l, n) => {
        const to = url(l);
        const invoiceBase = l.type === "PaymentOrder" ? "/compras/facturas" : "/facturas";
        return (
          <div key={`${l.type}-${l.id ?? n}`}>
            {to ? <Link to={to}><strong>{title(l)}</strong></Link> : <strong>{title(l)}</strong>}
            {!hideParty && l.type !== "Transfer" && l.partyName && <div className="muted">{l.partyName}</div>}
            {l.invoices.map((i) => (
              <div key={i.id}>
                <Link to={`${invoiceBase}/${i.id}/imprimir`}>{i.number ? `Factura ${i.number}` : "Ver factura"}</Link> <span className="muted">{money(i.amount, l.currency)}</span>
              </div>
            ))}
            {l.onAccount > 0.01 && (
              <div className="t-warn">
                {money(l.onAccount, l.currency)} a cuenta, sin factura{" "}
                {l.partyId && <Link to={`/finanzas/cuenta-corriente?cuenta=${l.partyId}`}>Aplicar</Link>}
              </div>
            )}
          </div>
        );
      })}
    </div>
  );
}
