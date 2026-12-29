import type { ProductionBom, ProductionExecutionEntry, ProductionExecutionType, ProductionOrder, ProductionOrderStatus } from "../api/types";

export const ORDER_STATUS: Record<ProductionOrderStatus, string> = {
  Draft: "Borrador", Planned: "Planificada", Released: "Liberada", InProgress: "En proceso", Paused: "Pausada", Completed: "Completada", Cancelled: "Cancelada"
};
export const MOVEMENT: Record<ProductionExecutionType, string> = {
  Consumption: "Consumo", Return: "Devolución", Scrap: "Merma", Output: "Producto terminado"
};

export const isClosed = (o: ProductionOrder) => o.status === "Completed" || o.status === "Cancelled";
export const acceptsMovements = (o: ProductionOrder) => !isClosed(o) && o.status !== "Draft";
/** Lo fabricado que sirve. */
export const goodQuantity = (o: ProductionOrder) => o.producedQuantity - o.scrappedQuantity;
export const qty = (n: number) => n.toLocaleString("es-AR", { maximumFractionDigits: 4 });
export const errorText = (e: unknown, fallback: string) => (e instanceof Error ? e.message : fallback);

export type MaterialNeed = { productId: string; needed: number; used: number; pending: number; optional: boolean };

/** Qué pide la lista de materiales para la cantidad de la orden y qué se cargó hasta ahora (consumo menos devolución). */
export function materialNeeds(order: ProductionOrder, bom: ProductionBom | undefined, entries: ProductionExecutionEntry[]): MaterialNeed[] {
  const needs = new Map<string, MaterialNeed>();
  for (const line of bom?.lines ?? []) {
    // Lo que es de una variante o es opcional se usa o no según el trabajo: no se da por faltante.
    const optional = line.isOptional || !!line.appliesToVariant;
    const quantity = ((line.quantity * (1 + line.scrapPercent / 100)) / (bom!.outputQuantity || 1)) * order.plannedQuantity;
    const prev = needs.get(line.componentProductId);
    needs.set(line.componentProductId, { productId: line.componentProductId, needed: (prev?.needed ?? 0) + quantity, used: 0, pending: 0, optional: (prev?.optional ?? true) && optional });
  }
  return [...needs.values()].map((n) => {
    const used = entries.filter((e) => e.productId === n.productId)
      .reduce((sum, e) => sum + (e.type === "Consumption" ? e.quantity : e.type === "Return" ? -e.quantity : 0), 0);
    const round = (x: number) => Math.round(x * 10000) / 10000;
    return { ...n, needed: round(n.needed), used: round(used), pending: Math.max(0, round(n.needed - used)) };
  });
}
