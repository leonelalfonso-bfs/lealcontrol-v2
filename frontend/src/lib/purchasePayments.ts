import type { PurchaseInvoice } from "../api/types";

/* eslint-disable @typescript-eslint/no-explicit-any */

/**
 * Lo pagado de una factura de compra: lo imputado a esa factura (por id) en órdenes de pago vigentes.
 * Las órdenes viejas sin imputación por id cuentan por número de factura y proveedor.
 */
export function paidOf(inv: PurchaseInvoice, paymentOrders: any[]): number {
  const activeOrders = paymentOrders.filter((po: any) => !["voided", "cancelled", "anulado"].includes(String(po.status || "").toLowerCase()));
  const imputed = activeOrders
    .flatMap((po: any) => po.imputations ?? [])
    .filter((imp: any) => imp.invoiceId === inv.id)
    // Factura en dólares pagada en pesos: cuentan los dólares que canceló.
    .reduce((sum: number, imp: any) => sum + (Number(imp.amountUsd ?? imp.amount) || 0), 0);
  // La nota del proveedor por diferencia de cambio ya quedó cancelada con el pago que la originó.
  if (activeOrders.some((po: any) => (po.imputations ?? []).some((imp: any) => imp.differenceNoteId === inv.id))) return inv.total;
  return imputed + activeOrders
    .filter((po: any) => !po.imputations?.length && po.invoicesSummary && po.invoicesSummary.includes(inv.formattedNumber) && po.supplierId === inv.supplierId)
    .reduce((sum: number, po: any) => {
      if (inv.currency === "USD") {
        if (po.currency === "USD") return sum + Number(po.amount);
        if (po.exchangeRate && po.exchangeRate > 0) return sum + Number(po.amount) / Number(po.exchangeRate);
        if (inv.exchangeRate && inv.exchangeRate > 0) return sum + Number(po.amount) / Number(inv.exchangeRate);
      }
      return sum + (Number(po.amount) || 0);
    }, 0);
}

/** Saldo pendiente de pago (nunca negativo). */
export const pendingOf = (inv: PurchaseInvoice, paymentOrders: any[]) => Math.max(0, Math.round((inv.total - paidOf(inv, paymentOrders)) * 100) / 100);

/** Las órdenes de pago vigentes que pagaron (total o parcialmente) esta factura: imputadas por id, o las viejas por número. */
export function ordersOf(inv: PurchaseInvoice, paymentOrders: any[]): { id: string; orderNumber: string }[] {
  return paymentOrders
    .filter((po: any) => !["voided", "cancelled", "anulado"].includes(String(po.status || "").toLowerCase()))
    .filter((po: any) => (po.imputations ?? []).some((imp: any) => imp.invoiceId === inv.id)
      || (!po.imputations?.length && po.invoicesSummary?.includes(inv.formattedNumber) && po.supplierId === inv.supplierId))
    .map((po: any) => ({ id: po.id, orderNumber: po.orderNumber ?? po.number ?? "OP" }));
}
