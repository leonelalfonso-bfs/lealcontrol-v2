import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { Dossier, DossierDocument, DossierState, HrDocumentType } from "../../api/types";
import { todayAr } from "../../lib/dates";
import { Modal } from "../ui/Modal";
import { askReason } from "../../lib/askReason";

/** Legajo de una persona (plan 71, L1): qué se le pide, en qué estado está cada documento (calculado por fecha) y el historial. */

const STATE_LABEL: Record<DossierState, string> = {
  Falta: "Falta",
  Vencido: "Vencido",
  PorVencer: "Por vencer",
  SinFecha: "Falta el vencimiento",
  SinArchivo: "Falta el archivo",
  Vigente: "Vigente"
};

const STATE_BADGE: Record<DossierState, string> = {
  Falta: "badge off",
  Vencido: "badge off",
  PorVencer: "badge warn",
  SinFecha: "badge warn",
  SinArchivo: "badge warn",
  Vigente: "badge ok"
};

const SOURCE_LABEL: Record<string, string> = {
  Todos: "Se pide a todos",
  Puesto: "Lo pide el puesto",
  Rol: "Lo pide su rol (chofer o autoelevadorista)",
  "Vinculación": "Por la vinculación",
  Agregado: "Agregado a esta persona"
};

function day(value?: string | null) {
  if (!value) return "";
  const [y, m, d] = value.slice(0, 10).split("-");
  return `${d}/${m}/${y}`;
}

function when(doc: { state: DossierState; daysRemaining?: number | null }) {
  const days = doc.daysRemaining;
  if (days == null) return "";
  if (doc.state === "Vencido") return ` · hace ${-days} días`;
  if (doc.state === "PorVencer") return days === 0 ? " · vence hoy" : ` · en ${days} días`;
  return "";
}

const month = (iso: string) => `${iso.slice(5, 7)}/${iso.slice(0, 4)}`;

/** Los archivos cargados: uno, o los del mes (recibo, acreditación y el adicional). */
function filesOf(d: DossierDocument, type?: HrDocumentType) {
  const url = `/api/v1/hr/documents/${d.id}/file`;
  const two = !!type?.secondFileLabel || !!d.secondFileName;
  return [
    d.hasFile && { slot: "", url, name: d.fileName, short: two ? type?.fileLabel ?? "Archivo" : "Ver" },
    d.secondFileName && { slot: "second", url: `${url}?slot=second`, name: d.secondFileName, short: type?.secondFileLabel ?? "Segundo archivo" },
    d.extraFileName && { slot: "extra", url: `${url}?slot=extra`, name: d.extraFileName, short: "Adicional" }
  ].filter((f): f is { slot: string; url: string; name: string; short: string } => !!f);
}

/** `period`: el mes (AAAA-MM) con que se abre un documento mensual. */
type UploadTarget = { code: string; name: string; expires: boolean; validityMonths?: number | null; documentId?: string; period?: string };

export function EmployeeDossier({ employeeId, canEdit }: { employeeId: string; canEdit: boolean }) {
  const [dossier, setDossier] = useState<Dossier | null>(null);
  const [types, setTypes] = useState<HrDocumentType[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [upload, setUpload] = useState<UploadTarget | null>(null);
  const [overrideMode, setOverrideMode] = useState<"Agregar" | "Eximir" | null>(null);

  const load = useCallback(async () => {
    try {
      const [d, t] = await Promise.all([api.getDossier(employeeId), api.listHrDocumentTypes()]);
      setDossier(d);
      setTypes(t);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar el legajo.");
    }
  }, [employeeId]);

  useEffect(() => { void load(); }, [load]);

  const run = async (action: () => Promise<unknown>) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      setBusy(false);
    }
  };

  if (!dossier) return error ? <div className="alert">{error}</div> : <p className="muted">Cargando legajo…</p>;

  const typeOf = (code: string) => types.find((t) => t.code === code);
  // Los mensuales van también en plazo: el mes en curso ya se puede subir aunque falte para el vencimiento.
  const pending = dossier.requirements.filter((r) => r.state !== "Vigente" || (!!r.period && r.period.slice(0, 7) <= todayAr().slice(0, 7)));
  const exempted = dossier.overrides.filter((o) => o.mode === "Eximir");

  return (
    <div className="stack" style={{ gap: 16 }}>
      {error && <div className="alert">{error}</div>}

      <div className="card pad stack" style={{ gap: 10 }}>
        <div className="row" style={{ justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: 10 }}>
          <div>
            <h2 style={{ margin: 0 }}>📂 Legajo</h2>
            <p className="muted t-small" style={{ margin: "4px 0 0" }}>
              {dossier.engagement === "Contratado" ? `Contratado (${dossier.alsoSelfEmployed ? "autónomo" : "monotributo"})` : "En relación de dependencia"}
              {dossier.engagement !== "Contratado" && dossier.alsoSelfEmployed ? " · también aporta como autónomo" : ""}
              {" · "}
              {dossier.positionTitle ? <>Puesto: <strong>{dossier.positionTitle}</strong></> : <>Sin puesto asignado (se piden solo los documentos de todos)</>}
            </p>
          </div>
          <div style={{ textAlign: "right" }}>
            <div style={{ fontSize: "1.6rem", fontWeight: 700 }}>{dossier.completion}%</div>
            <div className="muted t-small">
              {dossier.required === 0 ? "No se le pide ningún documento" : `${dossier.required - dossier.missing - dossier.expired} de ${dossier.required} al día`}
            </div>
          </div>
        </div>
        {dossier.required > 0 && (
          <div style={{ height: 8, borderRadius: 4, background: "var(--lc-border, #e5e7eb)", overflow: "hidden" }}>
            <div style={{ width: `${dossier.completion}%`, height: "100%", background: dossier.completion === 100 ? "var(--lc-success, #16a34a)" : "var(--lc-violet, #7c3aed)" }} />
          </div>
        )}
      </div>

      <div className="card pad stack" style={{ gap: 10 }}>
        <div className="row" style={{ justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: 8 }}>
          <h3 style={{ margin: 0 }}>Qué le falta y qué vence</h3>
          {canEdit && (
            <div className="row" style={{ gap: 6 }}>
              <button type="button" className="btn btn-outline compact" onClick={() => setOverrideMode("Agregar")}>+ Pedirle otro documento</button>
              <button type="button" className="btn btn-outline compact" onClick={() => setOverrideMode("Eximir")}>Eximir de un requisito</button>
            </div>
          )}
        </div>
        {pending.length === 0 ? (
          <div className="alert ok">{dossier.required === 0 ? "No hay requisitos para esta persona." : "Todo al día. 👌"}</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr><th>Documento</th><th>Por qué se pide</th><th>Estado</th><th className="t-right" /></tr>
              </thead>
              <tbody>
                {pending.map((r) => {
                  const type = typeOf(r.code);
                  return (
                    <tr key={r.code}>
                      <td><strong>{r.name}</strong></td>
                      <td className="muted t-small">{SOURCE_LABEL[r.source] ?? r.source}</td>
                      <td>
                        <span className={STATE_BADGE[r.state]}>{r.missingFile ? `Falta: ${r.missingFile}` : r.period && r.state === "Vigente" ? "En plazo" : STATE_LABEL[r.state]}</span>
                        {r.period && <span className="muted t-small"> {month(r.period)}</span>}
                        {r.expiryDate && <span className="muted t-small"> {day(r.expiryDate)}{when(r)}</span>}
                      </td>
                      <td className="t-right">
                        {canEdit && (
                          <button type="button" className="btn btn-primary compact" disabled={busy}
                            onClick={() => setUpload({ code: r.code, name: r.name, expires: type?.expires ?? false, validityMonths: type?.validityMonths,
                              period: r.period?.slice(0, 7),
                              documentId: r.state === "SinFecha" || r.state === "SinArchivo" ? r.documentId ?? undefined : undefined })}>
                            {r.state === "SinFecha" ? "Cargar vencimiento" : r.state === "SinArchivo" ? "📤 Subir archivo" : r.state === "Falta" || r.period ? "📤 Subir" : "📤 Renovar"}
                          </button>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        {dossier.overrides.length > 0 && (
          <div className="stack" style={{ gap: 4 }}>
            {dossier.overrides.map((o) => (
              <div key={o.id} className="row muted t-small" style={{ gap: 6, alignItems: "center" }}>
                <span>{o.mode === "Eximir" ? "🚫 Eximido de" : "➕ Se le pide además"} <strong>{o.name}</strong>{o.reason ? ` — ${o.reason}` : ""}</span>
                {canEdit && <button type="button" className="btn ghost compact" disabled={busy} onClick={() => void run(() => api.removeRequirementOverride(o.id))}>Quitar</button>}
              </div>
            ))}
          </div>
        )}
        {exempted.length === 0 && dossier.requirements.length > 0 && pending.length > 0 && (
          <p className="muted t-small" style={{ margin: 0 }}>
            Si a esta persona no corresponde pedirle algo de la lista, usá “Eximir de un requisito” y escribí el motivo.
          </p>
        )}
      </div>

      <div className="card pad stack" style={{ gap: 10 }}>
        <div className="row" style={{ justifyContent: "space-between", alignItems: "center" }}>
          <h3 style={{ margin: 0 }}>Documentos cargados</h3>
          {canEdit && (
            <button type="button" className="btn btn-outline compact" onClick={() => setUpload({ code: "", name: "", expires: false })}>+ Cargar documento</button>
          )}
        </div>
        {dossier.documents.length === 0 ? (
          <p className="muted" style={{ margin: 0 }}>Todavía no hay documentos.</p>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr><th>Documento</th><th>Archivo</th><th>Vence</th><th>Estado</th><th className="t-right" /></tr>
              </thead>
              <tbody>
                {dossier.documents.map((d) => (
                  <tr key={d.id}>
                    <td>
                      <strong>{d.typeName}</strong>{d.period ? <span className="muted"> · {month(d.period)}</span> : null}{d.detail ? <span className="muted"> · {d.detail}</span> : null}
                      {(d.number || d.issuer) && <div className="muted t-small">{[d.number && `N° ${d.number}`, d.issuer].filter(Boolean).join(" · ")}</div>}
                      {d.notes && <div className="muted t-small">{d.notes}</div>}
                    </td>
                    <td className="t-small">
                      {d.hasFile ? d.fileName || "Archivo" : d.secondFileName ? null : <span className="muted">Sin archivo</span>}
                      {d.secondFileName && <div>{d.secondFileName}</div>}
                      {d.extraFileName && <div>{d.extraFileName}</div>}
                      <div className="muted t-small">Cargado el {new Date(d.uploadedAtUtc).toLocaleDateString("es-AR")}</div>
                    </td>
                    <td className="t-small">{d.effectiveExpiry ? day(d.effectiveExpiry) : <span className="muted">—</span>}</td>
                    <td><span className={STATE_BADGE[d.state]}>{d.missingFile ? `Falta: ${d.missingFile}` : d.period && d.state === "Vigente" ? "Presentado" : STATE_LABEL[d.state]}</span><span className="muted t-small">{when(d)}</span></td>
                    <td className="t-right">
                      <div className="row" style={{ justifyContent: "flex-end", gap: 4 }}>
                        {filesOf(d, typeOf(d.documentType)).map((f) => (
                          <button key={f.slot} type="button" className="btn ghost compact" title={f.name} onClick={() => void api.openAttachedFile(f.url).catch((e: Error) => setError(e.message))}>👁️ {f.short}</button>
                        ))}
                        {canEdit && (
                          <button type="button" className="btn ghost compact" disabled={busy}
                            onClick={() => {
                              const type = typeOf(d.documentType);
                              setUpload({ code: d.documentType, name: d.typeName, expires: type?.expires ?? false, validityMonths: type?.validityMonths, documentId: d.id });
                            }}>✏️</button>
                        )}
                        {canEdit && (
                          <button type="button" className="btn ghost compact" disabled={busy}
                            onClick={() => {
                              const reason = askReason(`¿Borrar "${d.typeName}" del legajo?`);
                              if (!reason) return;
                              void run(() => api.deleteEmployeeDocument(d.id, reason));
                            }}>🗑️</button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <p className="muted t-small" style={{ margin: 0 }}>
          Al renovar un documento se carga uno nuevo: el anterior queda en esta lista como historial. El estado sale de la fecha de vencimiento,
          no se marca a mano. Los tipos de documento y su vigencia se configuran en <Link to="/rrhh/tipos-documento">RRHH → Tipos de documento</Link>.
        </p>
      </div>

      {upload && (
        <UploadDialog
          employeeId={employeeId}
          target={upload}
          types={types.filter((t) => t.isActive)}
          documents={dossier.documents}
          onClose={() => setUpload(null)}
          onSaved={async () => { setUpload(null); await load(); }}
        />
      )}
      {overrideMode && (
        <OverrideDialog
          mode={overrideMode}
          types={overrideMode === "Eximir"
            ? types.filter((t) => dossier.requirements.some((r) => r.code === t.code && r.source !== "Rol"))
            : types.filter((t) => t.isActive && !dossier.requirements.some((r) => r.code === t.code))}
          onClose={() => setOverrideMode(null)}
          onSave={(code, reason) => run(async () => {
            await api.addRequirementOverride(employeeId, { code, mode: overrideMode, reason });
            setOverrideMode(null);
          })}
        />
      )}
    </div>
  );
}

function addMonths(iso: string, months: number) {
  const [y, m, d] = iso.split("-").map(Number);
  const date = new Date(Date.UTC(y, m - 1 + months, d));
  date.setUTCDate(date.getUTCDate() - 1);
  return date.toISOString().slice(0, 10);
}

export function UploadDialog({ employeeId, target, types, documents, onClose, onSaved }: {
  employeeId: string;
  target: UploadTarget;
  types: HrDocumentType[];
  documents: DossierDocument[];
  onClose: () => void;
  onSaved: () => Promise<void>;
}) {
  const existing = target.documentId ? documents.find((d) => d.id === target.documentId) : undefined;
  const [code, setCode] = useState(target.code);
  const [issueDate, setIssueDate] = useState(existing?.issueDate?.slice(0, 10) ?? "");
  const [expiryDate, setExpiryDate] = useState(existing?.expiryDate?.slice(0, 10) ?? "");
  const [notes, setNotes] = useState(existing?.notes ?? "");
  const [detail, setDetail] = useState(existing?.detail ?? "");
  const [number, setNumber] = useState(existing?.number ?? "");
  const [issuer, setIssuer] = useState(existing?.issuer ?? "");
  const [period, setPeriod] = useState(existing?.period?.slice(0, 7) ?? target.period ?? todayAr().slice(0, 7));
  const [warnDays, setWarnDays] = useState(existing?.warnDays?.toString() ?? "");
  const [file, setFile] = useState<File | null>(null);
  const [second, setSecond] = useState<File | null>(null);
  const [extra, setExtra] = useState<File | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const type = types.find((t) => t.code === code);
  const monthly = type?.monthlyDueDay != null;
  const expires = !monthly && (type?.expires ?? target.expires);
  const months = type?.validityMonths ?? target.validityMonths;
  const computed = expires && !expiryDate && issueDate && months ? addMonths(issueDate, months) : null;

  const save = async () => {
    if (!code) { setError("Elegí el tipo de documento."); return; }
    if (!existing && !file && !second && !extra && type?.requiresFile !== false) { setError(type?.secondFileLabel ? "Elegí al menos uno de los archivos." : "Elegí el archivo (PDF o foto)."); return; }
    if (monthly && !period) { setError("Elegí de qué mes es el comprobante."); return; }
    if (expires && !expiryDate && !(issueDate && months)) {
      setError(months ? "Cargá la fecha de emisión o la de vencimiento." : "Cargá la fecha de vencimiento.");
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const body = { issueDate: issueDate || null, expiryDate: expiryDate || null, notes: notes.trim() || null,
        detail: detail.trim() || null, number: number.trim() || null, issuer: issuer.trim() || null,
        warnDays: warnDays === "" ? null : Number(warnDays), period: monthly ? `${period}-01` : null };
      // Si ese mes ya tenía uno de los dos archivos, el sistema devuelve el mismo documento para completarlo.
      const created = existing ? null : await api.createEmployeeDocument(employeeId, { documentType: code, ...body });
      const id = existing?.id ?? created!.id;
      if (existing) await api.updateEmployeeDocument(id, body);
      let uploaded = 0;
      for (const [slot, chosen] of [["", file], ["?slot=second", second], ["?slot=extra", extra]] as const) {
        if (!chosen) continue;
        try {
          await api.uploadAttachedFile(`/api/v1/hr/documents/${id}/file${slot}`, chosen);
          uploaded++;
        } catch (e) {
          // Sin archivo, el documento nuevo no sirve: no se deja a medias.
          if (created && !created.existing && uploaded === 0) await api.deleteEmployeeDocument(id, "No se pudo subir el archivo").catch(() => undefined);
          throw e;
        }
      }
      await onSaved();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
      setSaving(false);
    }
  };

  return (
    <Modal open onClose={saving ? () => undefined : onClose} closeOnOverlay={false}
      title={existing ? `Editar: ${existing.typeName}` : target.name ? `Subir: ${target.name}` : "Cargar documento"}
      footer={<>
        <button type="button" className="btn btn-outline" onClick={onClose} disabled={saving}>Cancelar</button>
        <button type="button" className="btn btn-primary" onClick={() => void save()} disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
      </>}>
      <div className="stack" style={{ gap: 12 }}>
        {error && <div className="alert">{error}</div>}
        {!target.code && (
          <label>
            Tipo de documento
            <select value={code} onChange={(e) => setCode(e.target.value)}>
              <option value="">Elegí…</option>
              {types.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
            </select>
          </label>
        )}
        {type?.description && <p className="muted t-small" style={{ margin: 0 }}>{type.description}</p>}
        <label>
          {type?.secondFileLabel ? `${type.fileLabel ?? "Archivo"}${existing?.hasFile ? " — ya cargado, elegí otro para reemplazarlo" : ""}`
            : existing?.hasFile ? "Reemplazar archivo (opcional)" : "Archivo (PDF, foto o Word)"}
          <input type="file" accept=".pdf,image/*,.doc,.docx" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
        </label>
        {type?.secondFileLabel && (
          <>
            <label>
              {type.secondFileLabel}{existing?.secondFileName ? " — ya cargado, elegí otro para reemplazarlo" : ""}
              <input type="file" accept=".pdf,image/*,.doc,.docx" onChange={(e) => setSecond(e.target.files?.[0] ?? null)} />
            </label>
            <label>
              Otro archivo del mes (opcional, por ejemplo el aguinaldo){existing?.extraFileName ? " — ya cargado" : ""}
              <input type="file" accept=".pdf,image/*,.doc,.docx" onChange={(e) => setExtra(e.target.files?.[0] ?? null)} />
            </label>
            <p className="muted t-small" style={{ margin: 0 }}>Podés subir uno ahora y el otro después: el mes queda incompleto hasta tener los dos.</p>
          </>
        )}
        {existing && filesOf(existing, type).length > 0 && (
          <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
            {filesOf(existing, type).map((f) => (
              <button key={f.slot} type="button" className="btn btn-outline compact" title={f.name} onClick={() => void api.openAttachedFile(f.url).catch((e: Error) => setError(e.message))}>👁️ {f.short}</button>
            ))}
          </div>
        )}
        <div className="row" style={{ gap: 10, flexWrap: "wrap" }}>
          {monthly && (
            <label style={{ flex: 1 }}>
              Mes
              <input type="month" value={period} onChange={(e) => setPeriod(e.target.value)} />
            </label>
          )}
          <label style={{ flex: 1 }}>
            {monthly ? "Fecha de pago (opcional)" : "Fecha de emisión"}
            <input type="date" value={issueDate} onChange={(e) => setIssueDate(e.target.value)} />
          </label>
          {expires && (
            <label style={{ flex: 1 }}>
              Vence
              <input type="date" value={expiryDate} onChange={(e) => setExpiryDate(e.target.value)} />
            </label>
          )}
        </div>
        {computed && <p className="muted t-small" style={{ margin: 0 }}>Sin fecha de vencimiento, se toma la emisión más {months} {months === 1 ? "mes" : "meses"}: vence el {day(computed)}.</p>}
        {expires && (
          <div className="grid-2">
            <label>{code === "LicenciaConducir" ? "Categoría (B1, C, E1…)" : "Detalle"}
              <input value={detail} maxLength={40} onChange={(e) => setDetail(e.target.value)} />
            </label>
            <label>Número
              <input value={number} maxLength={60} onChange={(e) => setNumber(e.target.value)} />
            </label>
            <label>Emisor
              <input value={issuer} maxLength={120} onChange={(e) => setIssuer(e.target.value)} />
            </label>
            <label>Avisar con (días)
              <input type="number" min={0} max={365} value={warnDays} placeholder={String(type?.warnDays ?? 30)} onChange={(e) => setWarnDays(e.target.value)} />
            </label>
          </div>
        )}
        <label>
          Nota (opcional)
          <input value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Ej.: con lentes" />
        </label>
      </div>
    </Modal>
  );
}

function OverrideDialog({ mode, types, onClose, onSave }: {
  mode: "Agregar" | "Eximir";
  types: HrDocumentType[];
  onClose: () => void;
  onSave: (code: string, reason: string) => Promise<void>;
}) {
  const [code, setCode] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const save = () => {
    if (!code) { setError("Elegí el documento."); return; }
    if (mode === "Eximir" && !reason.trim()) { setError("Escribí el motivo."); return; }
    void onSave(code, reason.trim());
  };
  return (
    <Modal open onClose={onClose} title={mode === "Eximir" ? "Eximir de un requisito" : "Pedirle otro documento"}
      footer={<>
        <button type="button" className="btn btn-outline" onClick={onClose}>Cancelar</button>
        <button type="button" className="btn btn-primary" onClick={save}>Guardar</button>
      </>}>
      <div className="stack" style={{ gap: 12 }}>
        <p className="muted t-small" style={{ margin: 0 }}>
          {mode === "Eximir"
            ? "Deja de pedírsele a esta persona aunque lo pida el puesto. Queda anotado el motivo."
            : "Se le pide solo a esta persona, además de lo que pide su puesto."}
        </p>
        {error && <div className="alert">{error}</div>}
        <label>
          Documento
          <select value={code} onChange={(e) => setCode(e.target.value)}>
            <option value="">Elegí…</option>
            {types.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
          </select>
        </label>
        <label>
          Motivo{mode === "Eximir" ? "" : " (opcional)"}
          <input value={reason} onChange={(e) => setReason(e.target.value)} placeholder={mode === "Eximir" ? "Ej.: no maneja vehículos de la empresa" : "Ej.: lo pide la planta X"} />
        </label>
      </div>
    </Modal>
  );
}
