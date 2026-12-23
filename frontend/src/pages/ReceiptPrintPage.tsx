import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { api } from "../api/client";
import type { CompanySettings, CustomerDetail } from "../api/types";
import type { CollectionReceiptDetail } from "../api/types/finance";
import { ReceiptDocument } from "../components/CommercialDocuments";
import { EmailComposer } from "../components/EmailComposer";
import { EmailDeliveries } from "../components/EmailDeliveries";
import { loadHtml2Pdf } from "../utils/loadHtml2Pdf";

/** Recibo de cobro para descargar o mandar por mail. */
export function ReceiptPrintPage() {
  const { id } = useParams<{ id: string }>();
  const [receipt, setReceipt] = useState<CollectionReceiptDetail | null>(null);
  const [customer, setCustomer] = useState<CustomerDetail | null>(null);
  const [company, setCompany] = useState<CompanySettings | null>(null);
  const [showEmail, setShowEmail] = useState(false);
  const [sentCount, setSentCount] = useState(0);
  const [downloading, setDownloading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!id) return;
    void (async () => {
      try {
        const [r, comp] = await Promise.all([api.getCollectionReceipt(id), api.getCompanySettings().catch(() => null)]);
        setCompany(comp);
        if (r.customerId) setCustomer(await api.getCustomer(r.customerId).catch(() => null));
        setReceipt(r);
      } catch (e) {
        setError(e instanceof Error ? e.message : "No se pudo cargar el recibo.");
      }
    })();
  }, [id]);

  if (!receipt) return <div className="page-wide" style={{ padding: 40 }}>{error ? <div className="alert">{error}</div> : <p className="muted">Cargando recibo…</p>}</div>;

  const fileName = `Recibo_${receipt.receiptNumber}.pdf`;
  const voided = receipt.status === "Voided";
  const companyName = company?.tradeName || company?.legalName || "";

  const download = async () => {
    const element = document.getElementById("receipt-pdf-sheet");
    if (!element) return;
    setDownloading(true);
    setError(null);
    try {
      const html2pdf = await loadHtml2Pdf();
      await html2pdf().set({
        margin: [10, 10, 10, 10] as [number, number, number, number],
        filename: fileName,
        image: { type: "jpeg" as const, quality: 0.92 },
        html2canvas: { scale: 2, useCORS: true, logging: false, backgroundColor: "#ffffff", windowWidth: 794 },
        jsPDF: { unit: "mm" as const, format: "a4", orientation: "portrait" as const },
        pagebreak: { mode: ["css", "legacy"] }
      }).from(element).save();
    } catch {
      setError("No se pudo generar el PDF. Probá de nuevo.");
    } finally {
      setDownloading(false);
    }
  };

  return (
    <div className="page-wide">
      <div className="no-print toolbar" style={{ maxWidth: 720, margin: "0 auto 16px", justifyContent: "space-between" }}>
        <Link className="btn btn-outline" to="/finanzas/cobranzas">← Volver a Recibos</Link>
        <div className="toolbar">
          {!voided && <button type="button" className="btn btn-outline" onClick={() => setShowEmail(true)}>✉️ Enviar por Email</button>}
          <button type="button" className="btn primary" disabled={downloading} onClick={() => void download()}>{downloading ? "Generando PDF…" : "📥 Descargar PDF"}</button>
        </div>
      </div>
      {error && <div className="alert no-print" style={{ maxWidth: 720, margin: "0 auto 16px" }}>{error}</div>}
      {showEmail && (
        <EmailComposer
          context={{
            entityType: "Receipt",
            entityId: receipt.id,
            to: customer?.email ?? undefined,
            subject: `Recibo ${receipt.receiptNumber}${companyName ? ` - ${companyName}` : ""}`,
            body: `Estimado/a,\n\nAdjuntamos el recibo ${receipt.receiptNumber} por el pago recibido.\n\nSaludos cordiales.`,
            documentPdf: { elementId: "receipt-pdf-sheet", fileName }
          }}
          onClose={() => setShowEmail(false)}
          onSent={() => setSentCount((n) => n + 1)}
        />
      )}
      <div style={{ width: 720, maxWidth: "100%", margin: "0 auto", boxShadow: "0 16px 45px rgba(22, 38, 64, 0.22)" }}>
        <ReceiptDocument receipt={receipt} customer={customer} company={company} />
      </div>
      <EmailDeliveries entityType="Receipt" entityId={receipt.id} refresh={sentCount} maxWidth="720px" />
    </div>
  );
}
