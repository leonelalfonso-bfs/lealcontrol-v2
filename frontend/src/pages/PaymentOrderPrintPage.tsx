import { useEffect, useState } from "react";
import { businessDate } from "../lib/dates";
import { Link, useParams } from "react-router-dom";
import { api } from "../api/client";
import type { CompanySettings, PaymentOrder } from "../api/types";
import { CommercialDocument } from "../components/CommercialDocumentParts";
import { PdfActions } from "../components/PdfActions";
import { EmailComposer } from "../components/EmailComposer";
import { EmailDeliveries } from "../components/EmailDeliveries";
import { WithholdingCertificate } from "./FinanceWithholdingCertificatePage";
import type { Withholding } from "../api/types/finance";
import { HistoryButton } from "../components/history/HistoryButton";

const money = (n: number, c = "ARS") =>
  new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);

const methodNames: Record<string, string> = {
  Cash: "💵 Efectivo (Caja)",
  BankTransfer: "🏦 Transferencia Bancaria",
  ChequeOwn: "✍️ Cheque Propio",
  ChequeThirdParty: "📜 Cheque de Terceros",
  Retention: "🏛️ Retención Practicada"
};

export function PaymentOrderPrintPage() {
  const { id } = useParams<{ id: string }>();
  const [order, setOrder] = useState<PaymentOrder | null>(null);
  const [company, setCompany] = useState<CompanySettings | null>(null);
  const [supplierEmail, setSupplierEmail] = useState<string | null>(null);
  const [withholding, setWithholding] = useState<Withholding | null>(null);
  const [showEmail, setShowEmail] = useState(false);
  const [sentCount, setSentCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!id) return;
    Promise.all([api.getPaymentOrder(id), api.getCompanySettings().catch(() => null)])
      .then(([o, c]) => {
        setCompany(c);
        setOrder(o);
        if (o.supplierId) void api.getCustomer(o.supplierId).then((s) => setSupplierEmail(s.email ?? null)).catch(() => undefined);
        // Si llevó retención de Ganancias, el certificado va con la orden.
        if (o.lines?.some((l) => l.retentionType === "GAN")) {
          const day = o.paymentDateUtc.slice(0, 10);
          void api.listWithholdings(day, day).then((all) => setWithholding(all.find((w) => w.paymentOrderId === o.id && w.status === "Active" && !!w.certificateNumber) ?? null))
            .catch(() => undefined);
        }
      })
      .catch((e) => setError(e instanceof Error ? e.message : "Error al cargar la orden de pago."))
      .finally(() => setLoading(false));
  }, [id]);

  if (loading) {
    return (
      <div className="page-wide" style={{ textAlign: "center", padding: 60 }}>
        <h2>Cargando orden de pago...</h2>
      </div>
    );
  }

  if (error || !order) {
    return (
      <div className="page-wide" style={{ padding: 40 }}>
        <div className="alert">{error || "Orden de pago no encontrada."}</div>
        <Link className="btn btn-outline" to="/finanzas/pagos">
          ← Volver a Órdenes de Pago
        </Link>
      </div>
    );
  }

  const companyName = company?.tradeName || company?.legalName || "";
  const imputed = (order.imputations ?? []).reduce((s, i) => s + i.amountImputed, 0);

  return (
    <div className="page-wide" style={{ maxWidth: 900, margin: "0 auto", paddingBottom: 60 }}>
      {/* Top Bar for Print / Navigation */}
      <div className="no-print toolbar" style={{ justifyContent: "space-between", marginBottom: 20 }}>
        <Link className="btn btn-outline" to="/finanzas/pagos">
          ← Volver al Listado
        </Link>
        <div className="toolbar" style={{ gap: 10 }}>
          {order.status !== "Voided" && <button type="button" className="btn btn-outline" onClick={() => setShowEmail(true)}>✉️ Enviar por Email</button>}
          <PdfActions sheetId="payment-order-sheet" fileName={`OrdenPago_${order.orderNumber}`} />
          {id && <HistoryButton id={id} title="Orden de pago" />}
        </div>
      </div>

      {showEmail && (
        <EmailComposer
          context={{
            entityType: "PaymentOrder",
            entityId: order.id,
            to: supplierEmail ?? undefined,
            subject: `Orden de pago ${order.orderNumber}${companyName ? ` - ${companyName}` : ""}`,
            body: `Estimados,\n\nLes informamos el pago de ${money(order.amount, order.currency)}, orden de pago ${order.orderNumber} del ${businessDate(order.paymentDateUtc)}.${
              order.imputations?.length ? `\n\nComprobantes: ${order.imputations.map((i) => i.invoiceNumber).join(", ")}.` : ""}${
              withholding ? "\n\nAdjuntamos también el certificado de retención de Ganancias." : ""}\n\nSaludos cordiales.`,
            documentPdf: { elementId: "payment-order-sheet", fileName: `OrdenPago_${order.orderNumber}.pdf` },
            extraPdfs: withholding ? [{ elementId: "withholding-sheet", fileName: `Certificado_retencion_${withholding.certificateNumber}.pdf` }] : undefined
          }}
          onClose={() => setShowEmail(false)}
          onSent={() => setSentCount((n) => n + 1)}
        />
      )}
      {withholding && (
        <div className="no-print" style={{ position: "absolute", left: -10000, top: 0, width: 760 }} aria-hidden="true">
          <WithholdingCertificate withholding={withholding} company={company} />
        </div>
      )}
      {/* Printable Sheet */}
      <div style={{ width: 720, maxWidth: "100%", margin: "0 auto" }}>
      <CommercialDocument
        id="payment-order-sheet"
        company={company}
        title="Orden de pago"
        eyebrow="COMPROBANTE DE PAGO A PROVEEDOR"
        number={order.orderNumber}
        badge={order.status === "Voided" ? "ANULADA" : undefined}
      >
        <div style={{ display: "flex", justifyContent: "flex-end", flexWrap: "wrap", gap: "4px 20px", marginTop: 14, fontSize: "0.95rem" }}>
          {order.status === "Voided" && order.voidReason && (
            <span style={{ marginRight: "auto", fontWeight: 700, color: "#b91c1c" }}>Anulada: {order.voidReason}</span>
          )}
          {!!order.paymentExchangeRate && (
            <span><strong>Cotización:</strong> $ {order.paymentExchangeRate.toLocaleString("es-AR")}</span>
          )}
          <span><strong>Fecha:</strong> {businessDate(order.paymentDateUtc)}</span>
        </div>

        {/* Supplier & Payee Info */}
        <div
          style={{
            marginTop: 16,
            padding: 14,
            border: "1px solid #cbd5e1",
            borderRadius: 6,
            background: "#f8fafc",
            display: "grid",
            gridTemplateColumns: "2fr 1fr",
            gap: 12
          }}
        >
          <div>
            <span style={{ fontSize: "0.75rem", textTransform: "uppercase", color: "#64748b", fontWeight: 700 }}>
              Proveedor / Beneficiario:
            </span>
            <div style={{ fontSize: "1.1rem", fontWeight: 800 }}>{order.supplierName}</div>
          </div>
          <div>
            <span style={{ fontSize: "0.75rem", textTransform: "uppercase", color: "#64748b", fontWeight: 700 }}>
              CUIT / Identificación:
            </span>
            <div style={{ fontSize: "1.05rem", fontWeight: 700 }}>
              {order.supplierTaxId || "No informado"}
            </div>
          </div>
          {order.notes && (
            <div style={{ gridColumn: "span 2", marginTop: 4 }}>
              <span style={{ fontSize: "0.75rem", textTransform: "uppercase", color: "#64748b", fontWeight: 700 }}>
                Concepto / Observaciones:
              </span>
              <div style={{ fontSize: "0.9rem" }}>{order.notes}</div>
            </div>
          )}
        </div>

        {/* Section 1: Invoices Cancelled */}
        <div style={{ marginTop: 24, overflowX: "auto" }}>
          <h3 style={{ margin: "0 0 8px 0", fontSize: "1rem", borderBottom: "1px solid #cbd5e1", paddingBottom: 4 }}>
            1. FACTURAS Y COMPROBANTES CANCELADOS
          </h3>
          {!order.imputations || order.imputations.length === 0 ? (
            <p style={{ fontSize: "0.88rem", color: "#64748b", fontStyle: "italic" }}>
              Pago a cuenta / Anticipo comercial (sin imputación directa a facturas específicas).
            </p>
          ) : (
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.9rem" }}>
              <thead>
                <tr style={{ background: "#f1f5f9", textAlign: "left" }}>
                  <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>Comprobante</th>
                  <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right" }}>Total Factura</th>
                  <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right" }}>Monto Cancelado</th>
                </tr>
              </thead>
              <tbody>
                {order.imputations.map((imp) => (
                  <tr key={imp.id}>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>
                      <strong>Factura {imp.invoiceNumber}</strong>
                    </td>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                      {money(imp.invoiceTotal, imp.invoiceExchangeRate ? "USD" : "ARS")}
                    </td>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right", fontWeight: 700 }}>
                      {money(imp.amountImputed, order.currency)}
                      {!!imp.amountUsd && (
                        <div style={{ fontWeight: 400, fontSize: "0.8rem" }}>Cancela {money(imp.amountUsd, "USD")}</div>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr style={{ background: "#f8fafc", fontWeight: 800 }}>
                  <td colSpan={2} style={{ padding: "8px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                    TOTAL IMPUTADO:
                  </td>
                  <td style={{ padding: "8px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                    {money(imputed, order.currency)}
                  </td>
                </tr>
                {order.amount - imputed > 0.01 && (
                  <tr style={{ background: "#f8fafc", fontWeight: 800 }}>
                    <td colSpan={2} style={{ padding: "8px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                      QUEDA A CUENTA:
                    </td>
                    <td style={{ padding: "8px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                      {money(order.amount - imputed, order.currency)}
                    </td>
                  </tr>
                )}
              </tfoot>
            </table>
          )}
        </div>

        {/* Section 2: Payment Breakdown */}
        <div style={{ marginTop: 24, overflowX: "auto" }}>
          <h3 style={{ margin: "0 0 8px 0", fontSize: "1rem", borderBottom: "1px solid #cbd5e1", paddingBottom: 4 }}>
            2. DETALLE DE VALORES Y MEDIOS DE PAGO ENTREGADOS
          </h3>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: "0.9rem" }}>
            <thead>
              <tr style={{ background: "#f1f5f9", textAlign: "left" }}>
                <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>Medio de Pago</th>
                <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>Detalle / Certificado / Banco</th>
                <th style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right" }}>Importe</th>
              </tr>
            </thead>
            <tbody>
              {order.lines && order.lines.length > 0 ? (
                order.lines.map((line) => (
                  <tr key={line.id}>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>
                      <strong>{methodNames[line.method] || line.method}</strong>
                      {line.retentionType && (
                        <span style={{ display: "block", fontSize: "0.78rem", color: "#64748b" }}>
                          Retención: {line.retentionType}
                        </span>
                      )}
                    </td>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1" }}>
                      {line.retentionCertificate && (
                        <div>
                          <strong>Certificado N°:</strong> {line.retentionCertificate}
                        </div>
                      )}
                      {line.notes && <div>{line.notes}</div>}
                      {!line.retentionCertificate && !line.notes && "—"}
                    </td>
                    <td style={{ padding: "6px 8px", border: "1px solid #cbd5e1", textAlign: "right", fontWeight: 700 }}>
                      {money(line.amount, line.currency || order.currency)}
                    </td>
                  </tr>
                ))
              ) : (
                <tr>
                  <td colSpan={3} style={{ padding: 12, border: "1px solid #cbd5e1", textAlign: "center" }}>
                    Pago registrado global por {money(order.amount, order.currency)}
                  </td>
                </tr>
              )}
            </tbody>
            <tfoot>
              <tr style={{ background: "#f8fafc", fontWeight: 800, fontSize: "1.05rem" }}>
                <td colSpan={2} style={{ padding: "10px", border: "1px solid #cbd5e1", textAlign: "right" }}>
                  IMPORTE TOTAL ORDEN DE PAGO:
                </td>
                <td style={{ padding: "10px", border: "1px solid #cbd5e1", textAlign: "right", color: "#059669" }}>
                  {money(order.amount, order.currency)}
                </td>
              </tr>
            </tfoot>
          </table>
        </div>

        {/* Section 3: Signatures Block */}
        <div className="quote-document__keep"
          style={{
            marginTop: 48,
            display: "grid",
            gridTemplateColumns: "1fr 1fr",
            gap: 40,
            marginBottom: 20,
            paddingTop: 20
          }}
        >
          <div style={{ textAlign: "center", borderTop: "1px dashed #64748b", paddingTop: 8 }}>
            <p style={{ margin: 0, fontWeight: 700 }}>EMITIDO POR / TESORERÍA</p>
            <small style={{ color: "#64748b" }}>{company?.legalName || company?.tradeName || "Firma y aclaración"}</small>
          </div>
          <div style={{ textAlign: "center", borderTop: "1px dashed #64748b", paddingTop: 8 }}>
            <p style={{ margin: 0, fontWeight: 700 }}>RECIBÍ CONFORME (PROVEEDOR)</p>
            <small style={{ color: "#64748b" }}>Firma, Aclaración y DNI/CUIT</small>
          </div>
        </div>
      </CommercialDocument>
      </div>
      <EmailDeliveries entityType="PaymentOrder" entityId={order.id} refresh={sentCount} maxWidth="720px" />
    </div>
  );
}
