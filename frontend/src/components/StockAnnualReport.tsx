import { useEffect, useRef, useState } from "react";
import { api } from "../api/client";
import { type StockReport, type StockReportProduct, type StockTraceKind } from "../api/types";
import { civilDate, todayAr } from "../lib/dates";
import { useDebouncedValue } from "../lib/useDebouncedValue";
import { exportWorkbook, type ExcelSheet } from "./ExcelTools";
import { documents, what, where } from "./StockTrace";

const GROUPS: { label: string; kinds: StockTraceKind[] }[] = [
  { label: "Stock inicial cargado", kinds: ["Initial"] },
  { label: "Compras", kinds: ["Purchase"] },
  { label: "Ventas", kinds: ["Sale"] },
  { label: "Servicios", kinds: ["Service"] },
  { label: "Garantías", kinds: ["Warranty"] },
  { label: "Cortesías", kinds: ["Courtesy"] },
  { label: "Uso interno", kinds: ["Internal"] },
  { label: "Ajustes", kinds: ["Count", "Breakage", "Loss", "LoadError"] },
  { label: "Producción y otros", kinds: ["Production", "Transfer", "Other"] }
];

const qty = (n: number) => n.toLocaleString("es-AR", { maximumFractionDigits: 3 });
const pesos = (n: number) => n.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const sum = (p: StockReportProduct, kinds: StockTraceKind[], field: "quantity" | "value") =>
  p.moves.filter((m) => kinds.includes(m.kind)).reduce((total, m) => total + m[field], 0);
const COST: Record<StockReportProduct["costSource"], string> = { LastPurchase: "Última compra", ProductCost: "Costo del producto", Missing: "SIN COSTO" };

function sheets(report: StockReport): ExcelSheet[] {
  const units = "#,##0.###", money = "#,##0.00";
  const product = [{ header: "Código", width: 16 }, { header: "Producto", width: 42 }];
  return [
    {
      name: "Unidades",
      columns: [...product, { header: "Unidad" }, { header: "Al empezar", format: units }, ...GROUPS.map((g) => ({ header: g.label, format: units })), { header: "Al terminar", format: units }],
      rows: report.products.map((p) => [p.code, p.name, p.unit, p.openingQuantity, ...GROUPS.map((g) => sum(p, g.kinds, "quantity")), p.closingQuantity])
    },
    {
      name: "Pesos",
      columns: [
        ...product, { header: "Al empezar", format: money, width: 16, total: true }, ...GROUPS.map((g) => ({ header: g.label, format: money, width: 16, total: true })),
        { header: "Diferencia de valuación", format: money, width: 16, total: true }, { header: "Al terminar", format: money, width: 16, total: true },
        { header: "Costo unitario al terminar", format: money, width: 16 }, { header: "De dónde sale el costo", width: 20 }
      ],
      rows: report.products.map((p) => [p.code, p.name, p.openingValue, ...GROUPS.map((g) => sum(p, g.kinds, "value")), p.priceDifference, p.closingValue, p.closingUnitCost, COST[p.costSource]])
    },
    {
      name: "Movimientos",
      columns: [
        { header: "Fecha", format: "dd/mm/yyyy" }, ...product, { header: "Movimiento", width: 22 }, { header: "Cantidad", format: units }, { header: "Costo unitario", format: money, width: 16 },
        { header: "Pesos", format: money, width: 16 }, { header: "Cliente / proveedor", width: 34 }, { header: "Comprobantes", width: 44 }, { header: "N° de serie", width: 20 },
        { header: "Lote" }, { header: "Depósito", width: 26 }, { header: "Detalle", width: 40 }, { header: "Cargado por", width: 20 }
      ],
      rows: report.movements.map(({ row: r, unitCost, value }) => [
        new Date(`${r.day}T00:00:00Z`), r.productCode, r.productName, what(r), r.quantity, unitCost, value, where(r), documents(r).map((d) => d.text).join(" · "),
        r.serialNumbers ?? "", r.lotNumber ?? "", r.warehouseName, r.notes ?? "", r.operatorName ?? ""
      ])
    },
    {
      name: "Cómo se calcula",
      columns: [{ header: `Informe de stock del ${civilDate(report.from)} al ${civilDate(report.to)}`, width: 120 }],
      rows: [
        ["Lo que entra suma y lo que sale resta. Al empezar + movimientos = Al terminar."],
        ["Cada movimiento cuenta el día de su comprobante, no el día en que se cargó. Una anulación lleva la fecha del comprobante anulado."],
        ["Las compras van al precio pagado, en pesos y sin IVA. Lo demás, al precio de la última factura de compra a esa fecha; sin compras, al costo cargado en el producto."],
        ["Diferencia de valuación: lo que cambió el valor del stock sin que se moviera, porque cambió el precio de compra o porque empezó o terminó en negativo (que vale cero)."],
        ["Garantías y cortesías son repuestos entregados sin cargo. Ajustes son recuentos, roturas, pérdidas y errores de carga: el motivo está en Movimientos."],
        ["Un producto en negativo se valúa en cero: falta cargar una compra o hacer un recuento."],
        ["SIN COSTO: no tiene factura de compra ni costo cargado, y se valúa en cero."]
      ]
    }
  ];
}

/** Informe anual de stock para la contadora: se mira acá y se baja en Excel. */
export function StockAnnualReport() {
  const thisYear = Number(todayAr().slice(0, 4));
  const [year, setYear] = useState(thisYear);
  const [rate, setRate] = useState("");
  const [report, setReport] = useState<StockReport | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const usdRate = useDebouncedValue(rate);
  const last = useRef(0);

  useEffect(() => {
    const mine = ++last.current;
    setReport(null);
    setError(null);
    api.stockAnnualReport(`${year}-01-01`, `${year}-12-31`, Number(usdRate) || undefined)
      .then((r) => { if (mine === last.current) setReport(r); })
      .catch((e: unknown) => { if (mine === last.current) setError(e instanceof Error ? e.message : "No se pudo armar el informe."); });
  }, [year, usdRate]);

  const download = async () => {
    if (!report) return;
    setSaving(true);
    try { await exportWorkbook(`informe-de-stock-${year}`, sheets(report)); }
    catch (e) { setError(e instanceof Error ? e.message : "No se pudo armar el Excel."); }
    finally { setSaving(false); }
  };

  const products = report?.products ?? [];
  const groups = GROUPS.filter((g) => products.some((p) => sum(p, g.kinds, "quantity") !== 0));
  const missing = products.filter((p) => p.costSource === "Missing").length;
  const negative = products.filter((p) => p.closingQuantity < 0).length;

  return (
    <>
      <div className="card pad" style={{ marginBottom: 16 }}>
        <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(210px, 1fr))", gap: 12, alignItems: "end" }}>
          <label>
            Año
            <select value={year} onChange={(e) => setYear(Number(e.target.value))}>
              {[0, 1, 2, 3, 4].map((n) => <option key={n} value={thisYear - n}>{thisYear - n}{n === 0 ? " (hasta hoy)" : ""}</option>)}
            </select>
          </label>
          <label>
            Dólar (solo para costos en USD sin compras)
            <input type="number" min="0" step="0.01" value={rate} onChange={(e) => setRate(e.target.value)} placeholder="Opcional" />
          </label>
          <div><button type="button" className="btn" disabled={!report || products.length === 0 || saving} onClick={() => void download()}>{saving ? "Armando…" : "↓ Bajar Excel"}</button></div>
        </div>
        <p className="muted t-small" style={{ margin: "12px 0 0" }}>
          El Excel trae las unidades, los pesos y cada movimiento con su cliente y comprobante. Cuenta la fecha del comprobante, no la de carga.
        </p>
      </div>

      {error && <div className="alert" style={{ marginBottom: 16 }}>{error}</div>}
      {missing > 0 && <div className="alert warn" style={{ marginBottom: 16 }}>{missing === 1 ? "1 producto no tiene costo y vale" : `${missing} productos no tienen costo y valen`} cero. Cargales el costo o completá el dólar.</div>}
      {negative > 0 && <div className="alert warn" style={{ marginBottom: 16 }}>{negative === 1 ? "1 producto termina" : `${negative} productos terminan`} en negativo: falta cargar una compra o hacer un recuento.</div>}

      <div className="card">
        {!report && !error ? (
          <p className="pad muted">Armando el informe…</p>
        ) : products.length === 0 ? (
          <p className="pad muted t-center">No hubo stock ni movimientos en {year}.</p>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Producto</th>
                  <th className="t-right">Al empezar</th>
                  {groups.map((g) => <th key={g.label} className="t-right">{g.label}</th>)}
                  <th className="t-right">Al terminar</th>
                  <th className="t-right">En pesos</th>
                </tr>
              </thead>
              <tbody>
                {products.map((p) => (
                  <tr key={p.productId}>
                    <td><strong>{p.code}</strong><div className="muted t-small">{p.name}</div></td>
                    <td className="t-right">{qty(p.openingQuantity)}</td>
                    {groups.map((g) => <td key={g.label} className="t-right">{qty(sum(p, g.kinds, "quantity"))}</td>)}
                    <td className={`t-right t-strong ${p.closingQuantity < 0 ? "t-danger" : ""}`}>{qty(p.closingQuantity)}</td>
                    <td className="t-right t-strong" style={{ whiteSpace: "nowrap" }}>{p.costSource === "Missing" ? <span className="muted">Sin costo</span> : `$ ${pesos(p.closingValue)}`}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <td colSpan={groups.length + 3}><strong>Total al terminar</strong></td>
                  <td className="t-right t-strong" style={{ whiteSpace: "nowrap" }}>$ {pesos(products.reduce((total, p) => total + p.closingValue, 0))}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </div>
    </>
  );
}
