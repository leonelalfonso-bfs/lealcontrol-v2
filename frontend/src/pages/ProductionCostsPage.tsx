import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { Product } from "../api/types";
import { ProductPicker } from "../components/pickers";
import { errorText, qty } from "../lib/production";

type Cost = Awaited<ReturnType<typeof api.getProductionCost>>;
const money = (n: number) => n.toLocaleString("es-AR", { style: "currency", currency: "ARS", minimumFractionDigits: 2 });
const SOURCE: Record<Cost["lines"][number]["costSource"], string> = { LastPurchase: "Última compra", ProductCost: "Costo del catálogo", Missing: "Sin costo" };

export function ProductionCostsPage() {
  const [products, setProducts] = useState<Product[]>([]);
  const [selected, setSelected] = useState("");
  const [cost, setCost] = useState<Cost | null>(null);
  const [rate, setRate] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const last = useRef(0);

  useEffect(() => { api.listProducts("", "Product", "", true).then(setProducts).catch((e) => setError(errorText(e, "No se pudo cargar el catálogo."))); }, []);

  const load = async (id: string) => {
    const mine = ++last.current;
    setSelected(id);
    setError(null);
    setCost(null);
    if (!id) return;
    try {
      // Sin cotización se muestra igual: lo que está en dólares queda marcado sin costo.
      const usd = rate ?? (await api.getExchangeRates().then((r) => r.usdDivisaSell).catch(() => 0));
      const result = await api.getProductionCost(id, usd || undefined);
      if (mine !== last.current) return;
      setRate(usd || null);
      setCost(result);
    } catch (e) {
      if (mine === last.current) setError(errorText(e, "No se pudo calcular el costo."));
    }
  };

  const missing = cost?.lines.filter((l) => l.costSource === "Missing").length ?? 0;
  return (
    <div className="production-page page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">PRODUCCIÓN · ANÁLISIS</span>
          <h1>Costos de fabricación</h1>
          <p className="muted">Costo estimado de materiales según la lista de materiales vigente, en pesos y sin IVA.</p>
        </div>
        <Link className="btn btn-outline" to="/produccion">← Maestro</Link>
      </div>
      <section className="card pad">
        <label>Producto<ProductPicker value={selected} onChange={(id) => void load(id)} products={products} price="none" compact={false} placeholder="Seleccionar producto" /></label>
        {error && <div className="alert">{error}</div>}
        {cost && (
          <>
            <div className="kpi kpi-4">
              <div className="card"><span className="muted">Versión</span><strong>{cost.version}</strong></div>
              <div className="card"><span className="muted">Costo de materiales</span><strong>{money(cost.materialCost)}</strong></div>
              <div className="card"><span className="muted">Costo por unidad</span><strong>{money(cost.costPerOutputUnit)}</strong></div>
              <div className="card"><span className="muted">Componentes</span><strong>{cost.lines.length}</strong></div>
            </div>
            {missing > 0 && <div className="alert warn">{missing === 1 ? "Hay un material sin costo" : `Hay ${missing} materiales sin costo`}: el total está incompleto.{!rate && " No se pudo leer la cotización del dólar."}</div>}
            <h2>Detalle de materiales</h2>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Material</th><th className="t-right">Cantidad</th><th className="t-right">Merma</th><th className="t-right">Costo unitario</th><th className="t-right">Total</th><th>De dónde sale</th></tr></thead>
                <tbody>
                  {cost.lines.map((l, i) => (
                    <tr key={i}>
                      <td>{products.find((p) => p.id === l.productId)?.name ?? "Producto dado de baja"}</td>
                      <td className="t-right">{qty(l.quantity)}</td>
                      <td className="t-right">{qty(l.scrapPercent)} %</td>
                      <td className="t-right">{money(l.unitCost)}</td>
                      <td className="t-right">{money(l.extendedCost)}</td>
                      <td>{SOURCE[l.costSource]}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {rate && <p className="muted">Lo que solo tiene costo en dólares se pasa a pesos con el dólar divisa: {money(rate)}.</p>}
          </>
        )}
      </section>
    </div>
  );
}
