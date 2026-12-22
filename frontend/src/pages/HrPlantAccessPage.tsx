import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { PlantAccessConfig, PlantAccessMode, PlantAccessOrderRow } from "../api/types";
import { HrTabs } from "../components/hr/HrTabs";
import { CustomerPicker } from "../components/pickers";
import { Modal } from "../components/ui/Modal";
import { useCan } from "../context/PermissionsContext";

/** RRHH → Ingresos a planta: qué órdenes faltan avisar, qué pide cada planta y lo que se manda siempre. Plan 71, L2.3. */

const day = (iso: string) => new Date(iso).toLocaleDateString("es-AR", { timeZone: "America/Argentina/Buenos_Aires" });
export const MODE_LABEL: Record<PlantAccessMode | "SinDefinir", string> = {
  Nada: "No pide nada", Mail: "Se avisa por mail", Portal: "Portal propio", SinDefinir: "Sin definir"
};
type RuleDraft = { customerId: string; customerName?: string; mode: PlantAccessMode; contactName: string; contactEmails: string; extras: string[]; notes: string };
const text = (e: unknown, fallback: string) => (e instanceof Error ? e.message : fallback);

function Options({ options, value, disabled, locked = [], onChange }: {
  options: PlantAccessConfig["options"]; value: string[]; disabled?: boolean; locked?: string[]; onChange: (v: string[]) => void;
}) {
  return (
    <div className="row" style={{ gap: 20, flexWrap: "wrap", alignItems: "flex-start" }}>
      {[...new Set(options.map((o) => o.group))].map((group) => (
        <div key={group} className="stack" style={{ gap: 4, flex: "1 1 200px" }}>
          <strong>{group}</strong>
          {options.filter((o) => o.group === group).map((o) => (
            <label key={o.key} className="row" style={{ gap: 6, alignItems: "center" }}>
              <input type="checkbox" style={{ width: "auto" }} disabled={disabled || locked.includes(o.key)} checked={value.includes(o.key) || locked.includes(o.key)}
                onChange={(e) => onChange(e.target.checked ? [...value, o.key] : value.filter((k) => k !== o.key))} />
              <span>{o.label}{locked.includes(o.key) && <span className="muted t-small"> · va siempre</span>}</span>
            </label>
          ))}
        </div>
      ))}
    </div>
  );
}

export function HrPlantAccessPage() {
  const canEdit = useCan("hr", "Edit");
  const [orders, setOrders] = useState<PlantAccessOrderRow[] | null>(null);
  const [config, setConfig] = useState<PlantAccessConfig | null>(null);
  const [basics, setBasics] = useState<string[]>([]);
  const [sender, setSender] = useState("");
  const [draft, setDraft] = useState<RuleDraft | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const load = useCallback(async () => {
    try {
      const [o, c] = await Promise.all([api.plantAccessOrders(), api.plantAccessConfig()]);
      setOrders(o);
      setConfig(c);
      setBasics(c.basics);
      setSender(c.sender ?? "");
    } catch (e) {
      setError(text(e, "No se pudieron cargar los ingresos a planta."));
    }
  }, []);
  useEffect(() => { void load(); }, [load]);

  const define = (customerId: string, customerName?: string) => {
    const r = config?.rules.find((x) => x.customerId === customerId);
    setDraft({ customerId, customerName: r?.customerName ?? customerName, mode: r?.mode ?? "Mail", contactName: r?.contactName ?? "", contactEmails: r?.contactEmails ?? "", extras: r?.extras ?? [], notes: r?.notes ?? "" });
  };
  const labels = (keys: string[]) => keys.map((k) => config?.options.find((o) => o.key === k)?.label ?? k).join(", ");

  const saveBasics = async () => {
    setError(null);
    setSaved(false);
    try { await api.savePlantAccessSettings({ basics, senderAddress: sender || null }); await load(); setSaved(true); }
    catch (e) { setError(text(e, "No se pudo guardar.")); }
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Ingresos a planta</h1>
          <p className="muted">La documentación que se le manda a cada cliente cuando va gente o vehículos. Nada se envía solo.</p>
        </div>
        <div className="row" style={{ gap: 8 }}>
          {canEdit && config && <button type="button" className="btn" onClick={() => define("")}>+ Definir una planta</button>}
          <Link to="/rrhh/ayuda#ingresos-planta" className="btn btn-outline">Ayuda</Link>
        </div>
      </div>
      <HrTabs />
      {error && <div className="alert">{error}</div>}
      {config && !config.sender && (
        <div className="alert">Falta la casilla rrhh@: los avisos salen desde ahí. Agregala en Comunicaciones → Configuración de correo, o elegí otra más abajo.</div>
      )}

      <section className="card pad stack" style={{ gap: 10 }}>
        <h2 style={{ margin: 0 }}>Trabajos con gente o vehículos asignados</h2>
        {!orders ? <p className="muted">Cargando…</p> : orders.length === 0 ? <p className="muted">No hay órdenes de servicio abiertas con personas o unidades asignadas.</p> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Orden</th><th>Ingresan</th><th>Van</th><th>Ingreso</th><th>Estado</th><th /></tr></thead>
              <tbody>
                {orders.map((o) => (
                  <tr key={o.id}>
                    <td><strong>{o.customerName}</strong><div className="muted t-small">{o.code}</div></td>
                    <td>{o.start ? day(o.start) : <span className="muted">Sin fecha</span>}</td>
                    <td>{[o.people && `${o.people} persona${o.people > 1 ? "s" : ""}`, o.vehicles && `${o.vehicles} unidad${o.vehicles > 1 ? "es" : ""}`].filter(Boolean).join(" y ")}</td>
                    <td>{MODE_LABEL[o.mode]}</td>
                    <td>
                      {o.pending ? <span className="badge warn">{o.lastDoneAtUtc ? "Se sumó alguien" : o.mode === "Portal" ? "Falta cargar" : "Falta mandar"}</span>
                        : o.lastDoneAtUtc ? <span className="badge ok">Hecho el {day(o.lastDoneAtUtc)}</span> : <span className="muted">—</span>}
                    </td>
                    <td>
                      <div className="row" style={{ gap: 6, justifyContent: "flex-end" }}>
                        {canEdit && o.mode === "SinDefinir" && o.customerId && <button type="button" className="btn ghost compact" onClick={() => define(o.customerId!, o.customerName)}>Definir qué pide</button>}
                        <Link to={`/rrhh/ingresos-planta/${o.id}`} className="btn ghost compact">{o.pending ? "Preparar" : "Ver"}</Link>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {config && (
        <section className="card pad stack" style={{ gap: 10 }}>
          <h2 style={{ margin: 0 }}>Qué pide cada planta</h2>
          {config.rules.length === 0 ? <p className="muted">Todavía no definiste ninguna. Empezá por los clientes a los que más van.</p> : (
            <div className="table-wrap">
              <table className="table">
                <thead><tr><th>Cliente</th><th>Ingreso</th><th>Contacto de ingresos</th><th>Además de lo básico</th><th /></tr></thead>
                <tbody>
                  {config.rules.map((r) => (
                    <tr key={r.customerId}>
                      <td><strong>{r.customerName}</strong>{r.notes && <div className="muted t-small">{r.notes}</div>}</td>
                      <td>{MODE_LABEL[r.mode]}</td>
                      <td>{r.contactName}{r.contactEmails && <div className="muted t-small">{r.contactEmails}</div>}</td>
                      <td>{labels(r.extras) || <span className="muted">—</span>}</td>
                      <td>{canEdit && <button type="button" className="btn ghost compact" onClick={() => define(r.customerId)}>Editar</button>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {config && (
        <section className="card pad stack" style={{ gap: 12 }}>
          <h2 style={{ margin: 0 }}>Lo que se manda siempre</h2>
          <Options options={config.options} value={basics} disabled={!canEdit} onChange={(v) => { setBasics(v); setSaved(false); }} />
          <label style={{ maxWidth: 360 }}>
            Sale desde
            <select value={sender} disabled={!canEdit} onChange={(e) => { setSender(e.target.value); setSaved(false); }}>
              {!config.sender && <option value="">Sin casilla</option>}
              {config.senders.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </label>
          {canEdit && (
            <div className="row" style={{ gap: 10, alignItems: "center" }}>
              <button type="button" className="btn" onClick={() => void saveBasics()}>Guardar</button>
              {saved && <span className="muted">Guardado.</span>}
            </div>
          )}
        </section>
      )}

      {draft && config && <RuleDialog draft={draft} config={config} onClose={() => setDraft(null)} onSaved={async () => { setDraft(null); await load(); }} onPick={define} />}
    </div>
  );
}

function RuleDialog({ draft, config, onClose, onSaved, onPick }: {
  draft: RuleDraft; config: PlantAccessConfig; onClose: () => void; onSaved: () => Promise<void>; onPick: (id: string) => void;
}) {
  const [form, setForm] = useState(draft);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  // Al elegir un cliente que ya estaba definido, se abre lo que tenía.
  useEffect(() => { setForm(draft); }, [draft]);

  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (!form.customerId) { setError("Elegí el cliente."); return; }
    setSaving(true);
    setError(null);
    try {
      await api.savePlantAccessRule(form.customerId, { mode: form.mode, contactName: form.contactName, contactEmails: form.contactEmails, extras: form.extras.filter((k) => !config.basics.includes(k)), notes: form.notes });
      await onSaved();
    } catch (err) {
      setError(text(err, "No se pudo guardar."));
      setSaving(false);
    }
  };

  return (
    <Modal open title={form.customerName ? `Ingreso a ${form.customerName}` : "Definir una planta"} onClose={onClose} contentStyle={{ maxWidth: 820, width: "95vw" }}>
      <form onSubmit={(e) => void save(e)} className="stack" style={{ gap: 12 }}>
        {error && <div className="alert">{error}</div>}
        {!draft.customerName && <label>Cliente *<CustomerPicker value={form.customerId} onChange={(id) => (config.rules.some((r) => r.customerId === id) ? onPick(id) : setForm({ ...form, customerId: id }))} required /></label>}
        <label>
          Cómo es el ingreso *
          <select value={form.mode} onChange={(e) => setForm({ ...form, mode: e.target.value as PlantAccessMode })}>
            {(["Mail", "Portal", "Nada"] as const).map((m) => <option key={m} value={m}>{MODE_LABEL[m]}</option>)}
          </select>
        </label>
        {form.mode === "Mail" && (
          <div className="row" style={{ gap: 12, flexWrap: "wrap" }}>
            <label style={{ flex: "1 1 200px" }}>Contacto de ingresos<input maxLength={120} value={form.contactName} onChange={(e) => setForm({ ...form, contactName: e.target.value })} placeholder="Seguridad e higiene" /></label>
            <label style={{ flex: "2 1 300px" }}>
              Mail *
              <input required value={form.contactEmails} onChange={(e) => setForm({ ...form, contactEmails: e.target.value })} placeholder="ingresos@cliente.com" />
              <span className="muted t-small">Es el único que recibe la documentación del personal. Si son varios, separalos con coma.</span>
            </label>
          </div>
        )}
        {form.mode !== "Nada" && (
          <div className="stack" style={{ gap: 6 }}>
            <strong>Además pide</strong>
            <Options options={config.options} value={form.extras} locked={config.basics} onChange={(extras) => setForm({ ...form, extras })} />
          </div>
        )}
        <label>Notas<input maxLength={1000} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} placeholder={form.mode === "Portal" ? "Qué portal es y quién tiene el usuario (sin la contraseña)" : "Ej: avisar 48 h antes"} /></label>
        <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
          <button type="button" className="btn btn-outline" onClick={onClose}>Cancelar</button>
          <button className="btn" disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
        </div>
      </form>
    </Modal>
  );
}
