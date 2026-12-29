import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../api/client";
import type { ProductionBom, ProductionOrder, Product } from "../api/types";
import { ExcelToolbar } from "../components/ExcelTools";
import { ProductPicker } from "../components/pickers";
import { civilDate } from "../lib/dates";
import { errorText, goodQuantity, ORDER_STATUS, qty } from "../lib/production";

export function ProductionOrdersPage() {
  const navigate = useNavigate();
  const [orders, setOrders] = useState<ProductionOrder[]>([]);
  const [products, setProducts] = useState<Product[]>([]);
  const [boms, setBoms] = useState<ProductionBom[]>([]);
  const [productId, setProductId] = useState("");
  const [bomId, setBomId] = useState("");
  const [quantity, setQuantity] = useState(1);
  const [start, setStart] = useState("");
  const [end, setEnd] = useState("");
  const [notes, setNotes] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    Promise.all([api.listProductionOrders(), api.listProducts("", "Product", "", true)])
      .then(([o, p]) => { setOrders(o); setProducts(p); })
      .catch((e) => setError(errorText(e, "No se pudieron cargar las órdenes.")));
  }, []);

  useEffect(() => {
    setBoms([]);
    setBomId("");
    if (!productId) return;
    let current = true;
    api.listProductionBoms(productId)
      .then((items) => {
        if (!current) return;
        const active = items.filter((b) => b.isActive);
        setBoms(active);
        setBomId(active[0]?.id ?? "");
      })
      .catch((e) => current && setError(errorText(e, "No se pudo leer la lista de materiales.")));
    return () => { current = false; };
  }, [productId]);

  const name = (id: string) => products.find((p) => p.id === id)?.name ?? "Producto dado de baja";

  const create = async () => {
    setError(null);
    setSaving(true);
    try {
      const order = await api.createProductionOrder({
        productId, bomId: bomId || null, plannedQuantity: quantity, unit: products.find((x) => x.id === productId)?.baseUnit || "UN",
        plannedStartUtc: start ? `${start}T00:00:00Z` : null, plannedEndUtc: end ? `${end}T00:00:00Z` : null, notes: notes.trim() || null
      });
      navigate(`/produccion/ordenes/${order.id}`);
    } catch (e) {
      setError(errorText(e, "No se pudo crear la orden."));
      setSaving(false);
    }
  };

  return (
    <div className="production-page page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">PRODUCCIÓN</span>
          <h1>Órdenes de producción</h1>
          <p className="muted">Planificá y seguí cada fabricación desde un único lugar.</p>
        </div>
        <div className="toolbar">
          <Link className="btn btn-outline" to="/produccion/flujo">Ver flujo</Link>
          <Link className="btn btn-outline" to="/produccion/ayuda">? Ayuda</Link>
        </div>
      </div>
      {error && <div className="alert">{error}</div>}
      <section className="card pad">
        <h2>Nueva orden</h2>
        <div className="grid-2">
          <label>Producto terminado<ProductPicker value={productId} onChange={setProductId} products={products} price="none" compact={false} placeholder="Seleccionar producto" /></label>
          <label>Lista de materiales
            <select value={bomId} onChange={(e) => setBomId(e.target.value)} disabled={!productId}>
              <option value="">Sin lista de materiales</option>
              {boms.map((b) => <option key={b.id} value={b.id}>{b.version} · {b.name}</option>)}
            </select>
          </label>
          <label>Cantidad a fabricar<input type="number" min="0.0001" step="any" value={quantity} onChange={(e) => setQuantity(Number(e.target.value))} /></label>
          <label>Observaciones<input value={notes} maxLength={1000} onChange={(e) => setNotes(e.target.value)} placeholder="Opcional" /></label>
          <label>Inicio previsto<input type="date" value={start} onChange={(e) => setStart(e.target.value)} /></label>
          <label>Fin previsto<input type="date" value={end} min={start || undefined} onChange={(e) => setEnd(e.target.value)} /></label>
        </div>
        {productId && !bomId && <p className="muted">Sin lista de materiales la orden se puede hacer igual, pero no va a decir cuánto material falta cargar.</p>}
        <div className="toolbar">
          <button className="btn" disabled={saving || !productId || !(quantity > 0)} onClick={() => void create()}>{saving ? "Creando…" : "Crear orden"}</button>
          <span className="muted">El número lo pone el sistema.</span>
        </div>
      </section>
      <section className="card pad">
        <div className="section-head"><h2>Órdenes registradas</h2><ExcelToolbar fileName="ordenes-de-produccion" rows={orders} columns={[
          { key: "number", header: "Orden" },
          { key: "productId", header: "Producto", value: (o) => name(o.productId) },
          { key: "plannedQuantity", header: "A fabricar" },
          { key: "producedQuantity", header: "Producido" },
          { key: "scrappedQuantity", header: "Merma" },
          { key: "unit", header: "Unidad" },
          { key: "status", header: "Estado", value: (o) => ORDER_STATUS[o.status] }
        ]} /></div>
        {!orders.length ? <p className="muted">Todavía no hay órdenes de producción.</p> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Orden</th><th>Producto</th><th className="t-right">A fabricar</th><th className="t-right">Fabricado</th><th>Fin previsto</th><th>Estado</th></tr></thead>
              <tbody>
                {orders.map((o) => (
                  <tr key={o.id}>
                    <td><Link className="strong-link" to={`/produccion/ordenes/${o.id}`}>{o.number}</Link></td>
                    <td>{name(o.productId)}</td>
                    <td className="t-right">{qty(o.plannedQuantity)} {o.unit}</td>
                    <td className="t-right">{qty(goodQuantity(o))} {o.unit}</td>
                    <td>{o.plannedEndUtc ? civilDate(o.plannedEndUtc) : "—"}</td>
                    <td><span className={`badge ${o.status === "Completed" ? "ok" : o.status === "Cancelled" ? "off" : o.status === "InProgress" ? "info" : ""}`}>{ORDER_STATUS[o.status]}</span></td>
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
