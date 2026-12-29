import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { DossierDocument, HrDocumentType, MonthlyControlRow } from "../api/types";
import { UploadDialog } from "../components/hr/EmployeeDossier";
import { HrTabs } from "../components/hr/HrTabs";
import { useCan } from "../context/PermissionsContext";

/**
 * RRHH → Contratados y autónomos: el pago de cada mes y el seguro de cada persona. Plan 71, L2.1.
 * Con `receipts`, RRHH → Recibos firmados: el recibo de sueldo y la acreditación de cada mes.
 */

const monthLabel = (iso: string) => `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
const day = (iso: string) => iso.slice(0, 10).split("-").reverse().join("/");

type Upload = { employeeId: string; code: string; name: string; period: string; documentId?: string; documents: DossierDocument[] };

export function HrContractorsPage({ receipts = false }: { receipts?: boolean }) {
  const canEdit = useCan("hr", "Edit");
  const [months, setMonths] = useState(6);
  const [rows, setRows] = useState<MonthlyControlRow[] | null>(null);
  const [types, setTypes] = useState<HrDocumentType[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [upload, setUpload] = useState<Upload | null>(null);

  const load = useCallback(async () => {
    try {
      const [r, t] = await Promise.all([api.hrMonthlyControl(months, receipts), api.listHrDocumentTypes()]);
      setRows(r);
      setTypes(t);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar el control de los meses.");
    }
  }, [months, receipts]);
  useEffect(() => { void load(); }, [load]);

  const open = (documentId: string) =>
    void api.openAttachedFile(`/api/v1/hr/documents/${documentId}/file`).catch((e: Error) => setError(e.message));

  const complete = async (r: MonthlyControlRow, m: MonthlyControlRow["months"][number]) => {
    setError(null);
    try {
      const documents = m.documentId ? await api.listEmployeeDocuments(r.employeeId) : [];
      setUpload({ employeeId: r.employeeId, code: r.code, name: `${r.typeName} · ${r.name}`, period: m.month.slice(0, 7), documentId: m.documentId ?? undefined, documents });
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir el mes.");
    }
  };

  /** Recibos: cada mes se abre para ver, completar o reemplazar los dos archivos. */
  const receiptCell = (r: MonthlyControlRow, m: MonthlyControlRow["months"][number]) => {
    const text = m.state === "Presentado" ? "✓" : m.missingFile && m.documentId ? `Falta ${m.missingFile}` : m.state;
    const badge = m.state === "Presentado" ? "badge ok" : m.state === "Falta" ? "badge off" : "badge warn";
    if (!canEdit) return <span className={badge}>{text}</span>;
    return (
      <button type="button" className={badge} style={{ cursor: "pointer", border: 0, whiteSpace: "normal" }} title={m.state === "Presentado" ? "Ver o reemplazar los archivos" : "Subir los archivos"}
        onClick={() => void complete(r, m)}>{text}{m.state === "Presentado" ? "" : " 📤"}</button>
    );
  };

  const cell = (r: MonthlyControlRow, m: MonthlyControlRow["months"][number]) => {
    if (m.state === "NoCorresponde") return <span className="muted" title={receipts ? "Antes de su ingreso o de empezar a pedirlo" : "Antes de su ingreso"}>—</span>;
    if (receipts) return receiptCell(r, m);
    if (m.state === "Presentado")
      return m.hasFile && m.documentId
        ? <button type="button" className="btn ghost compact" title="Ver el comprobante" onClick={() => open(m.documentId!)}>✓</button>
        : <span className="badge ok">✓</span>;
    // Ya tiene datos cargados: se completa desde el legajo, donde se ven todos.
    if (m.state === "SinArchivo")
      return <Link to={`/rrhh/empleados/${r.employeeId}?tab=documents`} className="badge warn" title="Está cargado sin el archivo: completalo en el legajo">Sin archivo</Link>;
    const badge = m.state === "Falta" ? "badge off" : "badge warn";
    if (!canEdit) return <span className={badge}>{m.state}</span>;
    return (
      <button type="button" className={badge} style={{ cursor: "pointer", border: 0 }} title="Subir el comprobante" 
        onClick={() => void complete(r, m)}>
        {m.state} 📤
      </button>
    );
  };

  const insurance = (r: MonthlyControlRow) => {
    const i = r.insurance;
    if (!i) return <span className="muted">—</span>;
    const good = i.state === "Vigente" || i.state === "PorVencer";
    return (
      <div className="stack" style={{ gap: 2 }}>
        <span className={i.state === "Vigente" ? "badge ok" : i.state === "Falta" || i.state === "Vencido" ? "badge off" : "badge warn"}>
          {{ Vigente: "Vigente", PorVencer: "Por vencer", Vencido: "Vencido", Falta: "Falta", SinFecha: "Falta el vencimiento", SinArchivo: "Falta el archivo" }[i.state]}
        </span>
        {i.expiryDate && <span className="muted t-small">{good ? "Vence" : "Venció"} {day(i.expiryDate)}</span>}
      </div>
    );
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>{receipts ? "Recibos firmados" : "Contratados y autónomos"}</h1>
          <p className="muted">{receipts ? "El recibo de sueldo firmado y el comprobante de acreditación de cada mes, de cada colaborador." : "El pago de monotributo o autónomos de cada mes y el seguro de accidentes personales."}</p>
        </div>
        <div className="row" style={{ gap: 8 }}>
          <select value={months} onChange={(e) => setMonths(Number(e.target.value))} aria-label="Meses a mostrar" style={{ width: "auto" }}>
            <option value={6}>Últimos 6 meses</option>
            <option value={12}>Último año</option>
          </select>
          <Link to="/rrhh/ayuda#documentos" className="btn btn-outline">Ayuda</Link>
        </div>
      </div>
      <HrTabs />
      {error && <div className="alert">{error}</div>}

      <div className="card pad">
        {!rows ? <p className="muted">Cargando…</p> : rows.length === 0 ? (
          <p className="muted">
            {receipts ? "No hay colaboradores en relación de dependencia a los que pedirles el recibo."
              : "Nadie figura como contratado ni como socio que aporta como autónomo. Se marca en el legajo de cada persona, en “💼 2. Contrato & Convenio” → Vinculación."}
          </p>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th>Persona</th>
                  {rows[0].months.map((m) => <th key={m.month} className="t-center">{monthLabel(m.month)}</th>)}
                  {!receipts && <th>Seguro de accidentes</th>}
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={`${r.employeeId}-${r.code}`}>
                    <td>
                      <Link to={`/rrhh/empleados/${r.employeeId}?tab=documents`}><strong>{r.name}</strong></Link>
                      {!receipts && <div className="muted t-small">{r.engagement === "Contratado" ? "Contratado" : "En relación de dependencia"} · {r.typeName}</div>}
                    </td>
                    {r.months.map((m) => <td key={m.month} className="t-center">{cell(r, m)}</td>)}
                    {!receipts && <td>{insurance(r)}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {upload && (
        <UploadDialog
          employeeId={upload.employeeId}
          target={{ code: upload.code, name: upload.name, expires: true, period: upload.period, documentId: upload.documentId }}
          types={types}
          documents={upload.documents}
          onClose={() => setUpload(null)}
          onSaved={async () => { setUpload(null); await load(); }}
        />
      )}
    </div>
  );
}
