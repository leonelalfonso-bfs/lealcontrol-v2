import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { TrainingGrid } from "../api/types";
import { HrTabs } from "../components/hr/HrTabs";
import { Modal } from "../components/ui/Modal";
import { useCan } from "../context/PermissionsContext";
import { todayAr } from "../lib/dates";

/** RRHH → Capacitaciones: quién tiene cada curso al día, y carga de varias personas juntas. Plan 71, L2.2. */

const day = (iso: string) => iso.slice(0, 10).split("-").reverse().join("/");
type Cell = TrainingGrid["rows"][number]["cells"][number];
const STATE: Record<NonNullable<Cell["state"]>, [label: string, badge: string]> = {
  Vigente: ["Al día", "badge ok"], PorVencer: ["Por vencer", "badge warn"], Vencido: ["Vencida", "badge off"], Falta: ["Falta", "badge off"],
  SinFecha: ["Falta el vencimiento", "badge warn"], SinArchivo: ["Falta el archivo", "badge warn"]
};

export function HrTrainingsPage() {
  const canEdit = useCan("hr", "Edit");
  const [grid, setGrid] = useState<TrainingGrid | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);

  const load = useCallback(async () => {
    try { setGrid(await api.hrTrainings()); } catch (e) { setError(e instanceof Error ? e.message : "No se pudieron cargar las capacitaciones."); }
  }, []);
  useEffect(() => { void load(); }, [load]);

  const cell = (c: Cell) => {
    if (!c.state) return <span className="muted" title="No se le pide">—</span>;
    const [label, badge] = STATE[c.state];
    return (
      <div className="stack" style={{ gap: 2, alignItems: "center" }}>
        {c.hasFile && c.documentId
          ? <button type="button" className={badge} style={{ cursor: "pointer", border: 0 }} title="Ver el certificado"
              onClick={() => void api.openAttachedFile(`/api/v1/hr/documents/${c.documentId}/file`).catch((e: Error) => setError(e.message))}>{label}</button>
          : <span className={badge}>{label}</span>}
        {c.expiry && <span className="muted t-small">{day(c.expiry)}</span>}
      </div>
    );
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Capacitaciones</h1>
          <p className="muted">Quién tiene cada curso al día y cuándo vence. El programa anual se planifica en Calidad (PG06).</p>
        </div>
        <div className="row" style={{ gap: 8 }}>
          {canEdit && grid && grid.types.length > 0 && grid.rows.length > 0 && <button type="button" className="btn" onClick={() => setAdding(true)}>+ Registrar capacitación</button>}
          <Link to="/rrhh/ayuda#capacitaciones" className="btn btn-outline">Ayuda</Link>
        </div>
      </div>
      <HrTabs />
      {error && <div className="alert">{error}</div>}
      <div className="card pad">
        {!grid ? <p className="muted">Cargando…</p> : grid.types.length === 0 ? (
          <p className="muted">No hay capacitaciones en el catálogo. Agregalas en <Link to="/rrhh/tipos-documento">Tipos de documento</Link>, con la categoría “Capacitación”.</p>
        ) : grid.rows.length === 0 ? <p className="muted">Todavía no hay personas cargadas.</p> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Persona</th>{grid.types.map((t) => <th key={t.code} className="t-center">{t.name}</th>)}</tr></thead>
              <tbody>
                {grid.rows.map((r) => (
                  <tr key={r.employeeId}>
                    <td>
                      <Link to={`/rrhh/empleados/${r.employeeId}?tab=documents`}><strong>{r.name}</strong></Link>
                      <div className="muted t-small">{r.positionTitle ?? "Sin puesto"}</div>
                    </td>
                    {r.cells.map((c) => <td key={c.code} className="t-center">{cell(c)}</td>)}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {adding && grid && <TrainingDialog grid={grid} onClose={() => setAdding(false)} onSaved={async () => { setAdding(false); await load(); }} />}
    </div>
  );
}

function TrainingDialog({ grid, onClose, onSaved }: { grid: TrainingGrid; onClose: () => void; onSaved: () => Promise<void> }) {
  const [code, setCode] = useState(grid.types[0].code);
  const [date, setDate] = useState(todayAr());
  const [expiryDate, setExpiryDate] = useState("");
  const [issuer, setIssuer] = useState("");
  const [people, setPeople] = useState<string[]>([]);
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const type = grid.types.find((t) => t.code === code);

  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (people.length === 0) { setError("Elegí quiénes asistieron."); return; }
    if (type?.requiresFile && !file) { setError("Subí la planilla firmada o el certificado."); return; }
    setSaving(true);
    setError(null);
    try {
      await api.registerTraining({ code, date, expiryDate, issuer, employeeIds: people.join(",") }, file);
      await onSaved();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo registrar la capacitación.");
      setSaving(false);
    }
  };

  return (
    <Modal open title="Registrar capacitación" onClose={onClose}>
      <form onSubmit={(e) => void save(e)} className="stack" style={{ gap: 12 }}>
        {error && <div className="alert">{error}</div>}
        <label>Capacitación *<select value={code} onChange={(e) => setCode(e.target.value)}>{grid.types.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}</select></label>
        <div className="row" style={{ gap: 12 }}>
          <label style={{ flex: 1 }}>Fecha *<input type="date" required value={date} onChange={(e) => setDate(e.target.value)} /></label>
          <label style={{ flex: 1 }}>
            Vence
            <input type="date" min={date} value={expiryDate} onChange={(e) => setExpiryDate(e.target.value)} />
            {type?.validityMonths && <span className="muted t-small">Vacío: {type.validityMonths} meses desde la fecha.</span>}
          </label>
        </div>
        <label>Quién la dictó<input maxLength={120} value={issuer} onChange={(e) => setIssuer(e.target.value)} placeholder="Instructor o institución" /></label>
        <div>
          <div className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
            <strong>Asistieron * ({people.length})</strong>
            <button type="button" className="btn ghost compact" onClick={() => setPeople(people.length === grid.rows.length ? [] : grid.rows.map((r) => r.employeeId))}>
              {people.length === grid.rows.length ? "Ninguno" : "Todos"}
            </button>
          </div>
          <div className="stack" style={{ gap: 6, maxHeight: 220, overflowY: "auto", marginTop: 6 }}>
            {grid.rows.map((r) => (
              <label key={r.employeeId} className="row" style={{ gap: 8, alignItems: "center" }}>
                <input type="checkbox" style={{ width: "auto" }} checked={people.includes(r.employeeId)}
                  onChange={(e) => setPeople(e.target.checked ? [...people, r.employeeId] : people.filter((x) => x !== r.employeeId))} />
                <span>{r.name}</span>
              </label>
            ))}
          </div>
        </div>
        <label>Planilla firmada o certificado{type?.requiresFile ? " *" : ""}<input type="file" accept="application/pdf,image/jpeg,image/png" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
        <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
          <button type="button" className="btn btn-outline" onClick={onClose}>Cancelar</button>
          <button className="btn" disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
        </div>
      </form>
    </Modal>
  );
}
