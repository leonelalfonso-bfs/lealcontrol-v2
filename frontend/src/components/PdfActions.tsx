import { useState } from "react";
import { loadHtml2Pdf } from "../utils/loadHtml2Pdf";
import { CleanPrint } from "./CommercialDocumentParts";

/** "Descargar PDF" e "Imprimir" de una hoja. En la pantalla, la hoja va en un <div id={sheetId} className="pdf-sheet">. */
export function PdfActions({ sheetId, fileName }: { sheetId: string; fileName: string }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const download = async () => {
    const element = document.getElementById(sheetId);
    if (!element) return;
    setBusy(true);
    setError(null);
    try {
      const html2pdf = await loadHtml2Pdf();
      await html2pdf().set({
        margin: [10, 10, 10, 10] as [number, number, number, number],
        filename: `${fileName.replace(/[\\/:*?"<>|\s]+/g, "_")}.pdf`,
        image: { type: "jpeg" as const, quality: 0.92 },
        html2canvas: { scale: 2, useCORS: true, logging: false, backgroundColor: "#ffffff", windowWidth: 794 },
        jsPDF: { unit: "mm" as const, format: "a4", orientation: "portrait" as const },
        pagebreak: { mode: ["css", "legacy"], avoid: ["tr", ".quote-document__keep"] }
      }).from(element).save();
    } catch {
      setError("No se pudo generar el PDF. Probá de nuevo.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <CleanPrint />
      {error && <span className="t-danger" role="alert">{error}</span>}
      <button type="button" className="btn primary" disabled={busy} onClick={() => void download()}>{busy ? "Generando PDF…" : "📥 Descargar PDF"}</button>
      <button type="button" className="btn btn-outline" onClick={() => window.print()}>🖨️ Imprimir</button>
    </>
  );
}
