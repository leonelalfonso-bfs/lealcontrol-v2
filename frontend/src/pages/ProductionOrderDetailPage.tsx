import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { api } from "../api/client";
import type { Product, ProductionBom, ProductionExecutionEntry, ProductionExecutionType, ProductionOrder, ProductionOrderStatus } from "../api/types";
import { ProductPicker } from "../components/pickers";
import { civilDate } from "../lib/dates";
import { acceptsMovements, errorText, goodQuantity, isClosed, materialNeeds, MOVEMENT, ORDER_STATUS, qty } from "../lib/production";
import { confirmStockShortage } from "../lib/stockShortage";

export function ProductionOrderDetailPage() {
  const { id } = useParams();
  const [order, setOrder] = useState<ProductionOrder | null>(null);
  const [bom, setBom] = useState<ProductionBom | undefined>();
  const [products, setProducts] = useState<Product[]>([]);
  const [entries, setEntries] = useState<ProductionExecutionEntry[]>([]);
  const [loading, setLoading] = useState(true);
  const [type, setType] = useState<ProductionExecutionType>("Consumption");
  const [productId, setProductId] = useState("");
  const [quantity, setQuantity] = useState(1);
  const [lot, setLot] = useState("");
  const [serials, setSerials] = useState("");
  const [notes, setNotes] = useState("");
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const load = useCallback(async () => {
    if (!id) return;
    const [orders, moves] = await Promise.all([api.listProductionOrders(), api.listProductionExecutions(id)]);
    const found = orders.find((x) => x.id === id) ?? null;
    setOrder(found);
    setEntries(moves);
    if (found?.bomId) setBom((await api.listProductionBoms(found.productId)).find((b) => b.id === found.bomId));
  }, [id]);

  useEffect(() => {
    setLoading(true);
    Promise.all([load(), api.listProducts("", "Product", "", true).then(setProducts)])
      .catch((e) => setError(errorText(e, "No se pudo cargar la orden.")))
      .finally(() => setLoading(false));
  }, [load]);

  const needs = useMemo(() => (order ? materialNeeds(order, bom, entries) : []), [order, bom, entries]);
  const product = (pid: string) => products.find((p) => p.id === pid);
  const name = (pid: string) => product(pid)?.name ?? "Producto dado de baja";

  if (loading) return <div className="production-page page-wide"><p className="muted">Cargando orden…</p></div>;
  if (!order) return <div className="card pad"><h1>{error ? "No se pudo abrir la orden" : "Orden no encontrada"}</h1>{error && <div className="alert">{error}</div>}<Link to="/produccion/ordenes">Volver</Link></div>;

  // El terminado es siempre el de la orden; los materiales, cualquier otro.
  const chosen = type === "Output" ? order.productId : productId;
  const options = type === "Scrap" ? products : products.filter((p) => p.id !== order.productId);
  const missing = Math.max(0, order.plannedQuantity - goodQuantity(order));

  const pickType = (next: ProductionExecutionType) => {
    setType(next);
    if (next !== "Scrap" && productId === order.productId) setProductId("");
    if (next === "Output") setQuantity(missing || 1);
  };

  const run = async (action: () => Promise<unknown>, done: string, fallback: string) => {
    setError(null);
    setMessage(null);
    setSaving(true);
    try {
      await action();
      setMessage(done);
      await load();
      return true;
    } catch (e) {
      setError(errorText(e, fallback));
      return false;
    } finally {
      setSaving(false);
    }
  };

  const save = async () => {
    if ((type === "Consumption" || type === "Scrap") && !(await confirmStockShortage([{ productId: chosen, quantity }], "el movimiento"))) return;
    if (type === "Output" && quantity > missing && !window.confirm(`La orden es por ${qty(order.plannedQuantity)} ${order.unit} y con esto quedan ${qty(goodQuantity(order) + quantity)} fabricados. ¿Registrarlo igual?`)) return;
    const ok = await run(() => api.createProductionExecution(order.id, {
      productId: chosen, quantity, unit: product(chosen)?.baseUnit || order.unit, type, lotNumber: lot.trim() || null, serialNumbers: serials.trim() || null, notes: notes.trim() || null
    }), "Movimiento registrado.", "No se pudo registrar el movimiento.");
    if (ok) { setQuantity(1); setLot(""); setSerials(""); setNotes(""); }
  };

  const change = async (status: ProductionOrderStatus) => {
    if (status === "Completed") {
      const pending = needs.filter((n) => !n.optional && n.pending > 0);
      const warnings = [
        missing > 0 && `• Se fabricaron ${qty(goodQuantity(order))} de ${qty(order.plannedQuantity)} ${order.unit}.`,
        ...pending.map((n) => `• Falta cargar el consumo de ${name(n.productId)}: ${qty(n.pending)}.`)
      ].filter(Boolean);
      if (!window.confirm(`${warnings.length ? `Revisá antes de cerrar:\n\n${warnings.join("\n")}\n\n` : ""}Una orden completada no se vuelve a abrir. ¿Completarla?`)) return;
    }
    if (status === "Cancelled" && !window.confirm("Una orden cancelada no se vuelve a abrir. ¿Cancelarla?")) return;
    await run(() => api.updateProductionOrderStatus(order.id, status), `Orden ${ORDER_STATUS[status].toLowerCase()}.`, "No se pudo cambiar el estado.");
  };

  return (
    <div className="production-page page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">ORDEN DE PRODUCCIÓN</span>
          <h1>{order.number}</h1>
          <p className="muted">
            {name(order.productId)}
            {order.plannedStartUtc && ` · Inicio previsto ${civilDate(order.plannedStartUtc)}`}
            {order.plannedEndUtc && ` · Fin previsto ${civilDate(order.plannedEndUtc)}`}
          </p>
          {order.notes && <p>{order.notes}</p>}
        </div>
        <div className="toolbar">
          <label>Estado
            <select value={order.status} disabled={saving || isClosed(order)} onChange={(e) => void change(e.target.value as ProductionOrderStatus)}>
              {(Object.keys(ORDER_STATUS) as ProductionOrderStatus[]).map((s) => <option value={s} key={s}>{ORDER_STATUS[s]}</option>)}
            </select>
          </label>
          <Link className="btn btn-outline" to="/produccion/ordenes">← Órdenes</Link>
        </div>
      </div>
      {error && <div className="alert">{error}</div>}
      {message && <div className="alert ok">{message}</div>}
      <div className="kpi kpi-4">
        <div className="card"><span className="muted">A fabricar</span><strong>{qty(order.plannedQuantity)} {order.unit}</strong></div>
        <div className="card"><span className="muted">Producido</span><strong>{qty(order.producedQuantity)} {order.unit}</strong></div>
        <div className="card"><span className="muted">Merma</span><strong>{qty(order.scrappedQuantity)} {order.unit}</strong></div>
        <div className="card"><span className="muted">Falta fabricar</span><strong>{qty(missing)} {order.unit}</strong></div>
      </div>
      {needs.length > 0 && (
        <section className="card pad">
          <h2>Materiales</h2>
          <p className="muted">Lo que pide la lista {bom?.version} para {qty(order.plannedQuantity)} {order.unit}, con su merma prevista.</p>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Material</th><th className="t-right">Necesita</th><th className="t-right">Consumido</th><th className="t-right">Falta</th><th /></tr></thead>
              <tbody>
                {needs.map((n) => (
                  <tr key={n.productId}>
                    <td>{name(n.productId)}{n.optional && <span className="muted"> · opcional o de una variante</span>}</td>
                    <td className="t-right">{qty(n.needed)} {product(n.productId)?.baseUnit}</td>
                    <td className="t-right">{qty(n.used)}</td>
                    <td className="t-right">{qty(n.pending)}</td>
                    <td>{acceptsMovements(order) && n.pending > 0 && (
                      <button className="btn btn-outline compact" onClick={() => { setType("Consumption"); setProductId(n.productId); setQuantity(n.pending); }}>Cargar consumo</button>
                    )}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}
      <section className="card pad">
        <h2>Registrar movimiento</h2>
        {!acceptsMovements(order) ? (
          <p className="muted">{isClosed(order) ? "La orden está cerrada: no acepta más movimientos." : "La orden está en borrador. Pasala a planificada o liberada para empezar a cargar."}</p>
        ) : (
          <>
            <label>Tipo
              <select value={type} onChange={(e) => pickType(e.target.value as ProductionExecutionType)}>
                {(Object.keys(MOVEMENT) as ProductionExecutionType[]).map((t) => <option key={t} value={t}>{MOVEMENT[t]}</option>)}
              </select>
            </label>
            {type === "Output"
              ? <p>Entra al stock: <strong>{name(order.productId)}</strong></p>
              : <label>Producto<ProductPicker value={productId} onChange={setProductId} products={options} price="none" compact={false} placeholder="Seleccionar producto" /></label>}
            <div className="grid-2">
              <label>Cantidad {product(chosen)?.baseUnit && `(${product(chosen)?.baseUnit})`}<input type="number" min="0.0001" step="any" value={quantity} onChange={(e) => setQuantity(Number(e.target.value))} /></label>
              <label>Lote<input value={lot} maxLength={120} onChange={(e) => setLot(e.target.value)} /></label>
              <label>Series<input value={serials} maxLength={2000} onChange={(e) => setSerials(e.target.value)} placeholder="Separadas por coma" /></label>
              <label>Observaciones<input value={notes} maxLength={1000} onChange={(e) => setNotes(e.target.value)} /></label>
            </div>
            <button className="btn" disabled={saving || !chosen || !(quantity > 0)} onClick={() => void save()}>{saving ? "Guardando…" : "Registrar movimiento"}</button>
          </>
        )}
      </section>
      <section className="card pad">
        <h2>Historial de movimientos</h2>
        {!entries.length ? <p className="muted">Todavía no hay movimientos.</p> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Fecha</th><th>Tipo</th><th>Producto</th><th className="t-right">Cantidad</th><th>Lote / serie</th></tr></thead>
              <tbody>
                {entries.map((e) => (
                  <tr key={e.id}>
                    <td>{new Date(e.createdAtUtc).toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" })}</td>
                    <td>{MOVEMENT[e.type]}</td>
                    <td>{name(e.productId)}{e.notes && <div className="muted">{e.notes}</div>}</td>
                    <td className="t-right">{qty(e.quantity)} {e.unit}</td>
                    <td>{[e.lotNumber, e.serialNumbers].filter(Boolean).join(" · ") || "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
