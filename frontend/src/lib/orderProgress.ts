import type { Order } from "../api/types";

/** Qué falta entregar y facturar de un pedido, según sus remitos y facturas. */
export function orderProgress(order: Order) {
  const lines = order.status === "Cancelled" ? [] : order.lines.filter((l) => !l.isOptional);
  const remitted = lines.some((l) => l.remittedQuantity > 0);
  const invoiced = lines.some((l) => l.invoicedQuantity > 0);
  // Entregado a mano, sin remito: el pedido ya dice que está entregado.
  const deliveredByHand = order.status === "Delivered" && !remitted;
  return {
    remitted,
    invoiced,
    toDeliver: !deliveredByHand && lines.some((l) => l.remittedQuantity < l.quantity),
    toInvoice: lines.some((l) => l.invoicedQuantity < l.quantity)
  };
}
