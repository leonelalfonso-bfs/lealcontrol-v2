import { api } from "../api/client";

const qty = (n: number) => n.toLocaleString("es-AR", { maximumFractionDigits: 2 });

/** Si sale más de lo que hay, lo avisa y pregunta. Devuelve false si la persona prefiere no seguir. */
export async function confirmStockShortage(items: { productId?: string | null; code?: string; quantity: number }[], document: string): Promise<boolean> {
  const wanted = items.filter((i) => i.quantity > 0 && (i.productId || i.code));
  if (wanted.length === 0) return true;
  // Es un aviso: si la consulta falla, no impide guardar.
  const missing = await api.stockCheck(wanted.map((i) => ({ productId: i.productId ?? undefined, code: i.code, quantity: i.quantity }))).catch(() => []);
  if (missing.length === 0) return true;
  const lines = missing.map((m) =>
    `• ${m.name}: salen ${qty(m.requested)}, hay ${qty(m.available)}${m.elsewhere > 0 ? ` (y ${qty(m.elsewhere)} en otros depósitos)` : ""}`);
  return window.confirm(`Falta stock en el depósito principal:\n\n${lines.join("\n")}\n\nSi seguís, el stock queda en negativo hasta que cargues la recepción o el recuento. ¿Guardar ${document} igual?`);
}
