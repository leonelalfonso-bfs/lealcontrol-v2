import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import { type Product, type StockTraceKind, type StockTraceResult, type StockTraceRow, type Warehouse } from "../api/types";
import { useDebouncedValue } from "../lib/useDebouncedValue";
import { businessDate, todayAr } from "../lib/dates";
import { ExcelToolbar } from "./ExcelTools";
import { CustomerPicker, ProductPicker } from "./pickers";

export const KINDS: { kind: StockTraceKind; label: string; icon: string }[] = [
  { kind: "Purchase", label: "Compra", icon: "📥" },
  { kind: "Sale", label: "Venta", icon: "📦" },
  { kind: "Service", label: "Servicio", icon: "🔧" },
  { kind: "Warranty", label: "Garantía", icon: "🛡️" },
  { kind: "Courtesy", label: "Cortesía", icon: "🎁" },
  { kind: "Internal", label: "Uso interno", icon: "🏠" },
  { kind: "Initial", label: "Stock inicial", icon: "🏁" },
  { kind: "Count", label: "Recuento", icon: "⚖️" },
  { kind: "Breakage", label: "Rotura", icon: "💥" },
  { kind: "Loss", label: "Pérdida", icon: "❓" },
  { kind: "LoadError", label: "Error de carga", icon: "✏️" },
  { kind: "Production", label: "Producción", icon: "🏭" },
  { kind: "Transfer", label: "Transferencia", icon: "🚚" },
  { kind: "Other", label: "Otro", icon: "•" }
];

const qty = (n: number) => n.toLocaleString("es-AR", { maximumFractionDigits: 3 });
const signed = (n: number) => (n > 0 ? `+${qty(n)}` : qty(n));
const serviceOrder = (r: StockTraceRow) => (r.serviceOrderNumber ? `OS-${String(r.serviceOrderNumber).padStart(5, "0")}` : "");

/** Los que deshacen a otro llevan el mismo motivo, con la aclaración. */
export function what(r: StockTraceRow): string {
  if (r.kind === "Transfer") return r.quantity < 0 ? "Transferencia (sale)" : "Transferencia (entra)";
  const label = KINDS.find((k) => k.kind === r.kind)?.label ?? r.kind;
  if (r.movementType === "SaleDeliveryReturn" || r.movementType === "CreditNoteReturn") return `Devolución (${label.toLowerCase()})`;
  if (["RemitoReverted", "PurchaseReceptionVoid", "SaleDraftDeleted"].includes(r.movementType)) return `Anulación (${label.toLowerCase()})`;
  return label;
}

export function where(r: StockTraceRow): string {
  if (r.partyName) return r.partyName;
  return r.kind === "Internal" ? "Uso interno" : "—";
}

export const documents = (r: StockTraceRow) => [
  r.serviceOrderId && { to: `/ventas/ordenes-servicio/${r.serviceOrderId}`, text: serviceOrder(r) },
  r.remitoId && { to: `/remitos/${r.remitoId}/imprimir`, text: `Remito ${r.remitoNumber}` },
  r.invoiceId && { to: `/facturas/${r.invoiceId}/imprimir`, text: `Factura ${r.invoiceNumber}` },
  r.documentType === "PurchaseReception" && { to: "/compras/recepciones", text: `Recepción ${r.documentNumber}` },
  r.documentType === "ProductionOrder" && { to: `/produccion/ordenes/${r.documentId}`, text: `Orden ${r.documentNumber}` },
  r.documentType === "StockTransfer" && { to: "", text: r.documentNumber ?? "" }
].filter((d): d is { to: string; text: string } => !!d);

/** ¿Dónde se usó?: los movimientos de un producto (o de un cliente) con su comprobante. */
export function StockTrace({ productId = "", customerId, products, warehouses = [], onProductChange }: {
  productId?: string;
  /** Ficha del cliente: solo lo suyo. */
  customerId?: string;
  products?: Product[];
  warehouses?: Warehouse[];
  onProductChange?: (id: string) => void;
}) {
  const [party, setParty] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const [kind, setKind] = useState("");
  const [serial, setSerial] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [data, setData] = useState<StockTraceResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const serialText = useDebouncedValue(serial);
  const last = useRef(0);

  useEffect(() => {
    // Al cambiar rápido de filtro, solo vale la última respuesta.
    const mine = ++last.current;
    setError(null);
    api.stockTrace({ productId, customerId: customerId ?? party, warehouseId, kind, serial: serialText, from, to, limit: 1000 })
      .then((r) => { if (mine === last.current) setData(r); })
      .catch((e: unknown) => { if (mine === last.current) { setData(null); setError(e instanceof Error ? e.message : "No se pudieron cargar los movimientos."); } });
  }, [productId, customerId, party, warehouseId, kind, serialText, from, to]);

  const year = Number(todayAr().slice(0, 4));
  const setYear = (y: number) => { setFrom(`${y}-01-01`); setTo(`${y}-12-31`); };
  const rows = data?.rows ?? [];
  const totals = KINDS.map((k) => ({ ...k, quantity: data?.totals.find((t) => t.kind === k.kind)?.quantity ?? 0 })).filter((k) => k.quantity !== 0);
  // En la ficha del cliente se cuenta lo que recibió: entregar suma y devolver resta.
  const shown = (n: number) => (customerId ? qty(-n) : signed(n));
  // Lo que queda solo se entiende producto por producto.
  const single = !!productId && !customerId;

  return (
    <>
      <div className="card pad" style={{ marginBottom: 16, display: "grid", gap: 12 }}>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(210px, 1fr))", gap: 12, alignItems: "end" }}>
          {products && (
            <div>
              <label>Producto</label>
              <ProductPicker value={productId} onChange={(id) => onProductChange?.(id)} products={products} placeholder="Todos los productos" compact={false} aria-label="Producto" />
            </div>
          )}
          {!customerId && (
            <div>
              <label>Cliente</label>
              <CustomerPicker value={party} onChange={(id) => setParty(id)} placeholder="Todos los clientes" aria-label="Cliente" />
            </div>
          )}
          <label>
            Motivo
            <select value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">Todos</option>
              {KINDS.filter((k) => k.kind !== "Other").map((k) => <option key={k.kind} value={k.kind}>{k.icon} {k.label}</option>)}
            </select>
          </label>
          <label>
            N° de serie o lote
            <input value={serial} onChange={(e) => setSerial(e.target.value)} placeholder="Todo o una parte" />
          </label>
          {warehouses.length > 1 && (
            <label>
              Depósito
              <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
                <option value="">Todos</option>
                {warehouses.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
              </select>
            </label>
          )}
          <label>Desde<input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
          <label>Hasta<input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label>
        </div>
        <div className="row" style={{ gap: 8, flexWrap: "wrap" }}>
          <button type="button" className="btn ghost compact" onClick={() => setYear(year)}>Año {year}</button>
          <button type="button" className="btn ghost compact" onClick={() => setYear(year - 1)}>Año {year - 1}</button>
          {(from || to) && <button type="button" className="btn ghost compact" onClick={() => { setFrom(""); setTo(""); }}>Todas las fechas</button>}
          <ExcelToolbar<StockTraceRow>
            fileName="movimientos-de-stock"
            rows={rows}
            columns={[
              { key: "fecha", header: "Fecha", value: (r) => businessDate(r.day) },
              { key: "productCode", header: "Código" },
              { key: "productName", header: "Producto" },
              { key: "motivo", header: "Movimiento", value: what },
              { key: "quantity", header: "Cantidad", value: (r) => (customerId ? -r.quantity : r.quantity) },
              { key: "destino", header: "Cliente / proveedor", value: where },
              { key: "comprobantes", header: "Comprobantes", value: (r) => documents(r).map((d) => d.text).join(" · ") },
              { key: "serialNumbers", header: "N° de serie" },
              { key: "lotNumber", header: "Lote" },
              { key: "warehouseName", header: "Depósito" },
              ...(single ? [{ key: "balance", header: "Quedan" }] : []),
              { key: "operatorName", header: "Cargado por" },
              { key: "notes", header: "Detalle" }
            ]}
          />
        </div>
      </div>

      {error && <div className="alert" style={{ marginBottom: 16 }}>{error}</div>}

      {totals.length > 0 && (productId || customerId) && (
        <div className="row" style={{ gap: 8, flexWrap: "wrap", marginBottom: 16 }} aria-label="Totales del filtro">
          {totals.map((t) => (
            <button key={t.kind} type="button" className="btn ghost compact" title={`Ver solo ${t.label.toLowerCase()}`} onClick={() => setKind(kind === t.kind ? "" : t.kind)}>
              {t.icon} {t.label}: <strong>{shown(t.quantity)}</strong>
            </button>
          ))}
        </div>
      )}

      <div className="card">
        {!data && !error ? (
          <p className="pad muted">Buscando movimientos…</p>
        ) : rows.length === 0 ? (
          <p className="pad muted t-center">{customerId ? "Todavía no se le entregó ningún producto con stock." : "No hay movimientos con estos filtros."}</p>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Fecha</th>
                  {!productId && <th>Producto</th>}
                  <th>Movimiento</th>
                  <th className="t-right">Cant.</th>
                  {!customerId && <th>¿Dónde?</th>}
                  <th>Comprobante</th>
                  <th>Serie / lote</th>
                  {single && <th className="t-right">Quedan</th>}
                  <th>Cargado por</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={r.id} title={r.notes ?? undefined}>
                    <td style={{ whiteSpace: "nowrap" }}>{businessDate(r.day)}</td>
                    {!productId && <td><strong>{r.productCode}</strong><div className="muted t-small">{r.productName}</div></td>}
                    <td>
                      {KINDS.find((k) => k.kind === r.kind)?.icon} {what(r)}
                      {r.movementType !== "Consumption" && (r.movementType.startsWith("Adjust") || r.movementType === "PhysicalCountAdjustment" || r.kind === "Other") && r.notes && <div className="muted t-small">{r.notes}</div>}
                    </td>
                    <td className={`t-right t-strong ${customerId ? "" : r.quantity > 0 ? "t-ok" : "t-danger"}`}>{shown(r.quantity)}</td>
                    {!customerId && (
                      <td>
                        {r.partyKind === "Customer" && r.partyId ? <Link to={`/clientes/${r.partyId}`}>{r.partyName}</Link> : where(r)}
                        {warehouses.length > 1 && <div className="muted t-small">{r.warehouseName}</div>}
                      </td>
                    )}
                    <td>
                      {documents(r).map((d) => (
                        <div key={d.text} style={{ whiteSpace: "nowrap" }}>{d.to ? <Link to={d.to}>{d.text}</Link> : d.text}</div>
                      ))}
                    </td>
                    <td>{[r.serialNumbers, r.lotNumber && `Lote ${r.lotNumber}`].filter(Boolean).join(" · ") || <span className="muted">—</span>}</td>
                    {single && <td className={`t-right t-strong ${r.balance < 0 ? "t-danger" : ""}`}>{qty(r.balance)}</td>}
                    <td className="t-small muted">
                      {r.operatorName || "Sistema"}
                      <div>{new Date(r.loadedAtUtc).toLocaleDateString("es-AR", { timeZone: "America/Argentina/Buenos_Aires" })}</div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {data?.truncated && <p className="pad muted t-small">Se muestran los últimos {rows.length} movimientos. Elegí un producto o un período para ver el resto.</p>}
      </div>
    </>
  );
}
