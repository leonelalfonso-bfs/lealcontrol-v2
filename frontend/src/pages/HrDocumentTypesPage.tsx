import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { HrDocumentType } from "../api/types";
import { HrTabs } from "../components/hr/HrTabs";
import { Modal } from "../components/ui/Modal";
import { useCan } from "../context/PermissionsContext";

/** RRHH → Tipos de documento: el catálogo del legajo (qué existe, si vence, a quién se le pide). Plan 71, L1. */

const CATEGORY: Record<HrDocumentType["category"], string> = { Ingreso: "De ingreso", Periodico: "Periódico (vence)", Capacitacion: "Capacitación", Egreso: "De egreso" };
const APPLIES: Record<HrDocumentType["appliesTo"], string> = { Todos: "Todos", Dependencia: "Relación de dependencia", Contratado: "Contratados" };

type Draft = Omit<HrDocumentType, "id" | "code" | "sortOrder">;

const EMPTY: Draft = {
  name: "", description: "", category: "Ingreso", expires: false, validityMonths: null, warnDays: 30, monthlyDueDay: null, monthlyArrears: false, monthlyFrom: null, secondFileLabel: null,
  requiresFile: true, requiredForAll: false, appliesTo: "Todos", isActive: true
};

export function HrDocumentTypesPage() {
  const canEdit = useCan("hr", "Edit");
  const [types, setTypes] = useState<HrDocumentType[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<{ id: string | null; draft: Draft } | null>(null);
  const [saving, setSaving] = useState(false);

  const load = () => api.listHrDocumentTypes().then(setTypes).catch((e: Error) => setError(e.message));
  useEffect(() => { void load(); }, []);

  const save = async () => {
    if (!editing) return;
    setSaving(true);
    setError(null);
    try {
      await api.saveHrDocumentType(editing.id, editing.draft);
      setEditing(null);
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      setSaving(false);
    }
  };

  const set = <K extends keyof Draft>(key: K, value: Draft[K]) =>
    setEditing((e) => e && { ...e, draft: { ...e.draft, [key]: value } });

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Tipos de documento del legajo</h1>
          <p className="muted">Qué documentos existen, si vencen y a quién se le piden. Lo que pide cada puesto se elige en la ficha del puesto.</p>
        </div>
        <div className="row" style={{ gap: 8 }}>
          <Link to="/rrhh/ayuda#legajo" className="btn btn-outline">Ayuda</Link>
          {canEdit && <button type="button" className="btn btn-primary" onClick={() => setEditing({ id: null, draft: EMPTY })}>+ Nuevo tipo</button>}
        </div>
      </div>
      <HrTabs />
      {error && <div className="alert">{error}</div>}

      <div className="card pad">
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr><th>Documento</th><th>Tipo</th><th>Vence</th><th>Se pide a</th><th>A quién</th><th /></tr>
            </thead>
            <tbody>
              {types.map((t) => (
                <tr key={t.id} style={{ opacity: t.isActive ? 1 : 0.5 }}>
                  <td>
                    <strong>{t.name}</strong>
                    {t.description && <div className="muted t-small">{t.description}</div>}
                  </td>
                  <td className="t-small">{CATEGORY[t.category] ?? t.category}</td>
                  <td className="t-small">
                    {t.monthlyDueDay ? `Todos los meses, hasta el ${t.monthlyDueDay} ${t.monthlyArrears ? "del mes siguiente" : "del mismo mes"}` : t.expires ? (t.validityMonths ? `Sí · ${t.validityMonths} ${t.validityMonths === 1 ? "mes" : "meses"}` : "Sí · fecha a mano") : "No"}
                    {t.expires && <div className="muted t-small">avisa {t.warnDays} días antes</div>}
                  </td>
                  <td className="t-small">{t.requiredForAll ? "Todos" : "Según el puesto"}</td>
                  <td className="t-small">{APPLIES[t.appliesTo] ?? t.appliesTo}{!t.isActive && <div className="muted">Desactivado</div>}</td>
                  <td className="t-right">
                    {canEdit && (
                      <button type="button" className="btn ghost compact" onClick={() => {
                        const { id, code: _code, sortOrder: _sort, ...draft } = t;
                        setEditing({ id, draft });
                      }}>✏️</button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {editing && (
        <Modal open onClose={() => setEditing(null)} title={editing.id ? "Editar tipo de documento" : "Nuevo tipo de documento"} closeOnOverlay={false}
          footer={<>
            <button type="button" className="btn btn-outline" onClick={() => setEditing(null)} disabled={saving}>Cancelar</button>
            <button type="button" className="btn btn-primary" onClick={() => void save()} disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
          </>}>
          <div className="stack" style={{ gap: 10 }}>
            <label>Nombre<input value={editing.draft.name} onChange={(e) => set("name", e.target.value)} /></label>
            <label>Descripción (opcional)<input value={editing.draft.description ?? ""} onChange={(e) => set("description", e.target.value)} /></label>
            <label>
              Tipo
              <select value={editing.draft.category} onChange={(e) => {
                const category = e.target.value as Draft["category"];
                set("category", category);
                if (category === "Periodico" || category === "Capacitacion") set("expires", true);
              }}>
                <option value="Ingreso">De ingreso</option>
                <option value="Periodico">Periódico (se renueva)</option>
                <option value="Capacitacion">Capacitación (curso con certificado)</option>
                <option value="Egreso">De egreso (al darse de baja)</option>
              </select>
            </label>
            <label className="row" style={{ gap: 8, alignItems: "center" }}>
              <input type="checkbox" style={{ width: "auto" }} checked={editing.draft.expires} onChange={(e) => { set("expires", e.target.checked); if (!e.target.checked) set("monthlyDueDay", null); }} />
              <span>Vence</span>
            </label>
            {editing.draft.expires && (
              <label className="row" style={{ gap: 8, alignItems: "center" }}>
                <input type="checkbox" style={{ width: "auto" }} checked={editing.draft.monthlyDueDay != null}
                  onChange={(e) => { set("monthlyDueDay", e.target.checked ? 20 : null); if (e.target.checked) { set("validityMonths", null); set("warnDays", 10); } }} />
                <span>Se presenta todos los meses <span className="muted t-small">(se controla en Contratados y autónomos o en Recibos firmados)</span></span>
              </label>
            )}
            {editing.draft.expires && (
              <div className="row" style={{ gap: 10, flexWrap: "wrap" }}>
                {editing.draft.monthlyDueDay != null ? (
                  <label style={{ flex: 1 }}>
                    Hasta qué día
                    <input type="number" min={1} max={28} value={editing.draft.monthlyDueDay || ""}
                      onChange={(e) => set("monthlyDueDay", Number(e.target.value))} />
                    <select value={editing.draft.monthlyArrears ? "next" : "same"} aria-label="De qué mes" onChange={(e) => set("monthlyArrears", e.target.value === "next")}>
                      <option value="same">del mismo mes</option>
                      <option value="next">del mes siguiente (a mes vencido)</option>
                    </select>
                  </label>
                ) : (
                  <label style={{ flex: 1 }}>
                    Vigencia en meses (opcional)
                    <input type="number" min={1} max={120} value={editing.draft.validityMonths ?? ""}
                      onChange={(e) => set("validityMonths", e.target.value ? Number(e.target.value) : null)} />
                    <span className="muted t-small">Si no se carga el vencimiento, se calcula desde la emisión.</span>
                  </label>
                )}
                <label style={{ flex: 1 }}>
                  Avisar con (días)
                  <input type="number" min={0} max={365} value={editing.draft.warnDays} onChange={(e) => set("warnDays", Number(e.target.value) || 0)} />
                </label>
              </div>
            )}
            {editing.draft.monthlyDueDay != null && (
              <label>
                Se pide desde el mes (opcional)
                <input type="month" value={editing.draft.monthlyFrom?.slice(0, 7) ?? ""} onChange={(e) => set("monthlyFrom", e.target.value ? `${e.target.value}-01` : null)} />
                <span className="muted t-small">Los meses anteriores se pueden cargar, pero no figuran como faltantes.</span>
              </label>
            )}
            <label className="row" style={{ gap: 8, alignItems: "center" }}>
              <input type="checkbox" style={{ width: "auto" }} checked={editing.draft.requiredForAll} onChange={(e) => set("requiredForAll", e.target.checked)} />
              <span>Se le pide a todos <span className="muted t-small">(si no, solo a los puestos que lo marquen)</span></span>
            </label>
            <label>
              A quién
              <select value={editing.draft.appliesTo} onChange={(e) => set("appliesTo", e.target.value as Draft["appliesTo"])}>
                <option value="Todos">Todos</option>
                <option value="Dependencia">Solo relación de dependencia</option>
                <option value="Contratado">Solo contratados</option>
              </select>
            </label>
            <label className="row" style={{ gap: 8, alignItems: "center" }}>
              <input type="checkbox" style={{ width: "auto" }} checked={editing.draft.requiresFile} onChange={(e) => set("requiresFile", e.target.checked)} />
              <span>Lleva archivo <span className="muted t-small">(si no, alcanza con cargar la fecha)</span></span>
            </label>
            {editing.draft.requiresFile && (
              <label>
                Segundo archivo (opcional)
                <input value={editing.draft.secondFileLabel ?? ""} maxLength={80} placeholder="Ej.: Comprobante de acreditación" onChange={(e) => set("secondFileLabel", e.target.value || null)} />
                <span className="muted t-small">Si le ponés nombre, el documento lleva dos archivos y queda incompleto hasta tener los dos.</span>
              </label>
            )}
            {editing.id && (
              <label className="row" style={{ gap: 8, alignItems: "center" }}>
                <input type="checkbox" style={{ width: "auto" }} checked={editing.draft.isActive} onChange={(e) => set("isActive", e.target.checked)} />
                <span>Activo <span className="muted t-small">(desactivado deja de pedirse; los cargados se conservan)</span></span>
              </label>
            )}
          </div>
        </Modal>
      )}
    </div>
  );
}
