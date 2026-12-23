import { useCallback, useEffect, useState, type FormEvent } from "react";
import { api } from "../../api/client";
import type { EppDelivery } from "../../api/types";
import { useCan } from "../../context/PermissionsContext";
import { todayAr } from "../../lib/dates";
import { Modal } from "../ui/Modal";
import { askReason } from "../../lib/askReason";

/** Legajo → Entrega de EPP: elemento, reposición y constancia firmada. Plan 71, L2.2. */

const day = (iso: string) => iso.slice(0, 10).split("-").reverse().join("/");
const STATE: Record<EppDelivery["state"], [label: string, badge: string]> = {
  Entregado: ["Entregado", "badge"], Vigente: ["Vigente", "badge ok"], PorVencer: ["Por reponer", "badge warn"],
  Vencido: ["Reponer ya", "badge off"], Reemplazado: ["Reemplazado", "badge"]
};
const message = (e: unknown, fallback: string) => (e instanceof Error ? e.message : fallback);

/** Suma meses sin pasarse de fin de mes (31/08 + 6 = 28/02). */
function addMonths(iso: string, months: number) {
  const [y, m, d] = iso.split("-").map(Number);
  const last = new Date(Date.UTC(y, m + months, 0)).getUTCDate();
  return new Date(Date.UTC(y, m - 1 + months, Math.min(d, last))).toISOString().slice(0, 10);
}

export function EmployeeEpp({ employeeId }: { employeeId: string }) {
  const canEdit = useCan("hr", "Edit");
  const [items, setItems] = useState<EppDelivery[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<EppDelivery | "new" | null>(null);

  const load = useCallback(async () => {
    try { setItems(await api.listEpp(employeeId)); } catch (e) { setError(message(e, "No se pudieron cargar las entregas.")); }
  }, [employeeId]);
  useEffect(() => { void load(); }, [load]);

  const remove = async (d: EppDelivery) => {
    const reason = askReason(`¿Borrar la entrega de ${d.itemName} del ${day(d.deliveryDate)}?`);
    if (!reason) return;
    try { await api.deleteEpp(d.id, reason); await load(); } catch (e) { setError(message(e, "No se pudo borrar.")); }
  };

  return (
    <div className="card pad stack" style={{ gap: 16 }}>
      <div className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
        <div>
          <h2 style={{ margin: 0 }}>🛡️ Elementos de protección y ropa de trabajo</h2>
          <p className="muted t-small" style={{ margin: "4px 0 0" }}>Lo entregado, cuándo hay que reponerlo y la constancia firmada.</p>
        </div>
        {canEdit && <button type="button" className="btn" onClick={() => setEditing("new")}>+ Registrar entrega</button>}
      </div>
      {error && <div className="alert">{error}</div>}
      {!items ? <p className="muted">Cargando…</p> : items.length === 0 ? <p className="muted">Todavía no hay entregas registradas.</p> : (
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th>Elemento</th><th className="t-center">Cantidad</th><th>Entrega</th><th>Reposición</th><th>Constancia</th><th /></tr></thead>
            <tbody>
              {items.map((d) => (
                <tr key={d.id}>
                  <td>
                    <strong>{d.itemName}</strong>
                    <div className="muted t-small">{[d.brandModel, d.certificateNumber, d.notes].filter(Boolean).join(" · ")}</div>
                  </td>
                  <td className="t-center">{d.quantity}</td>
                  <td>{day(d.deliveryDate)}</td>
                  <td><span className={STATE[d.state][1]}>{STATE[d.state][0]}</span>{d.replaceBy && <div className="muted t-small">{day(d.replaceBy)}</div>}</td>
                  <td>
                    {d.fileName
                      ? <button type="button" className="btn ghost compact" title={d.fileName}
                          onClick={() => void api.openAttachedFile(`/api/v1/hr/epp/${d.id}/file`).catch((e) => setError(message(e, "No se pudo abrir.")))}>Ver</button>
                      : <span className="badge warn">Sin constancia</span>}
                  </td>
                  <td>
                    {canEdit && (
                      <div className="row" style={{ gap: 6, justifyContent: "flex-end" }}>
                        <button type="button" className="btn ghost compact" onClick={() => setEditing(d)}>{d.fileName ? "Editar" : "Editar / subir constancia"}</button>
                        <button type="button" className="btn ghost compact" onClick={() => void remove(d)}>Borrar</button>
                      </div>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {editing && (
        <EppDialog employeeId={employeeId} delivery={editing === "new" ? null : editing} onClose={() => setEditing(null)}
          onSaved={async () => { setEditing(null); await load(); }} onPartial={load} />
      )}
    </div>
  );
}

function EppDialog({ employeeId, delivery, onClose, onSaved, onPartial }: {
  employeeId: string; delivery: EppDelivery | null; onClose: () => void; onSaved: () => Promise<void>; onPartial: () => Promise<void>;
}) {
  const [known, setKnown] = useState<Awaited<ReturnType<typeof api.listEppItems>>>([]);
  // Si la entrega se guardó pero falló el archivo, reintentar no la duplica.
  const [savedId, setSavedId] = useState(delivery?.id ?? null);
  const [form, setForm] = useState({
    itemName: delivery?.itemName ?? "", brandModel: delivery?.brandModel ?? "", certificateNumber: delivery?.certificateNumber ?? "",
    quantity: delivery?.quantity ?? 1, deliveryDate: delivery?.deliveryDate ?? todayAr(), replaceBy: delivery?.replaceBy ?? "", notes: delivery?.notes ?? ""
  });
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  useEffect(() => { if (!delivery) api.listEppItems().then(setKnown).catch(() => setKnown([])); }, [delivery]);

  const pickItem = (itemName: string) => {
    const k = known.find((x) => x.itemName === itemName);
    setForm((f) => ({
      ...f, itemName,
      ...(k && {
        brandModel: f.brandModel || k.brandModel || "", certificateNumber: f.certificateNumber || k.certificateNumber || "",
        replaceBy: f.replaceBy || (k.months ? addMonths(f.deliveryDate || todayAr(), k.months) : "")
      })
    }));
  };

  const save = async (e: FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setError(null);
    let id = savedId;
    try {
      const body = { ...form, replaceBy: form.replaceBy || null };
      if (id) await api.updateEpp(id, body);
      else { id = (await api.createEpp(employeeId, body)).id; setSavedId(id); }
      if (file) await api.uploadAttachedFile(`/api/v1/hr/epp/${id}/file`, file);
      await onSaved();
    } catch (err) {
      setError(message(err, "No se pudo guardar la entrega."));
      if (id && !delivery) void onPartial();
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal open title={delivery ? "Editar entrega" : "Registrar entrega"} onClose={onClose}>
      <form onSubmit={(e) => void save(e)} className="stack" style={{ gap: 12 }}>
        {error && <div className="alert">{error}</div>}
        <label>
          Elemento *
          <input required maxLength={200} list="epp-items" value={form.itemName} onChange={(e) => pickItem(e.target.value)} placeholder="Ej: Calzado de seguridad" />
          <datalist id="epp-items">{known.map((k) => <option key={k.itemName} value={k.itemName} />)}</datalist>
        </label>
        <div className="row" style={{ gap: 12 }}>
          <label style={{ flex: 1 }}>Marca / modelo<input maxLength={120} value={form.brandModel} onChange={(e) => setForm({ ...form, brandModel: e.target.value })} /></label>
          <label style={{ flex: 1 }}>Certificación<input maxLength={60} value={form.certificateNumber} onChange={(e) => setForm({ ...form, certificateNumber: e.target.value })} placeholder="Ej: IRAM 3610" /></label>
        </div>
        <div className="row" style={{ gap: 12 }}>
          <label style={{ flex: 1 }}>Cantidad *<input type="number" min={1} max={1000} required value={form.quantity || ""} onChange={(e) => setForm({ ...form, quantity: Number(e.target.value) })} /></label>
          <label style={{ flex: 1 }}>Fecha de entrega *<input type="date" required value={form.deliveryDate} onChange={(e) => setForm({ ...form, deliveryDate: e.target.value })} /></label>
          <label style={{ flex: 1 }}>Reponer el<input type="date" min={form.deliveryDate} value={form.replaceBy} onChange={(e) => setForm({ ...form, replaceBy: e.target.value })} /></label>
        </div>
        <label>Notas<input maxLength={250} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} placeholder="Talle, color…" /></label>
        <label>
          Constancia firmada {delivery?.fileName && <span className="muted t-small">(reemplaza la actual)</span>}
          <input type="file" accept="application/pdf,image/jpeg,image/png" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
        </label>
        <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
          <button type="button" className="btn btn-outline" onClick={onClose}>Cancelar</button>
          <button className="btn" disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
        </div>
      </form>
    </Modal>
  );
}
