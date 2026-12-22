import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { api } from "../api/client";
import type { PlantAccessItem, PlantAccessOrder } from "../api/types";
import { useCan } from "../context/PermissionsContext";
import { rangeText } from "../lib/fleet";
import { MODE_LABEL } from "./HrPlantAccessPage";

/** Documentación de una orden de servicio para el cliente: se revisa y se manda por mail, o se baja para el portal. */

const day = (iso: string) => iso.slice(0, 10).split("-").reverse().join("/");
const key = (i: Pick<PlantAccessItem, "source" | "id">) => `${i.source}:${i.id}`;
const usable = (i: PlantAccessItem) => i.hasFile && i.state !== "Vencido";

export function HrPlantAccessOrderPage() {
  const { orderId = "" } = useParams();
  const canEdit = useCan("hr", "Edit");
  const [order, setOrder] = useState<PlantAccessOrder | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [subject, setSubject] = useState("");
  const [body, setBody] = useState("");
  const [showAll, setShowAll] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const o = await api.plantAccessOrder(orderId);
      setOrder(o);
      setSubject(o.subject);
      setBody(o.body);
      setSelected(new Set(o.items.filter((i) => i.required && usable(i)).map(key)));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar la orden.");
    }
  }, [orderId]);
  useEffect(() => { void load(); }, [load]);

  const chosen = useMemo(() => order?.items.filter((i) => selected.has(key(i))) ?? [], [order, selected]);
  const problems = useMemo(() => !order ? [] : [
    ...order.missing.map((m) => `Falta cargar — ${m}`),
    ...order.items.filter((i) => i.required && !i.hasFile).map((i) => `Sin archivo — ${i.ownerName}: ${i.label}`),
    ...order.items.filter((i) => i.required && i.expiresBefore && i.expirationDate)
      .map((i) => `${i.state === "Vencido" ? "Vencido" : "Vence antes de terminar el trabajo"} — ${i.ownerName}: ${i.label} (${day(i.expirationDate!)})`)
  ], [order]);

  const run = async (action: () => Promise<unknown>, ok: string, reload = true) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try { await action(); setMessage(ok); if (reload) await load(); }
    catch (e) { setError(e instanceof Error ? e.message : "No se pudo completar."); }
    finally { setBusy(false); }
  };

  if (!order) return <div className="workspace-page">{error ? <div className="alert">{error}</div> : <p className="muted">Cargando…</p>}</div>;

  const refs = chosen.map((i) => ({ source: i.source, id: i.id }));
  const visible = order.items.filter((i) => showAll || i.required || selected.has(key(i)));
  const owners = [...new Map(visible.map((i) => [i.ownerId, i])).values()];
  const send = () => {
    if (problems.length > 0 && !window.confirm(`Hay ${problems.length} cosa(s) sin resolver en la documentación. ¿Enviar igual?`)) return;
    void run(() => api.sendPlantAccess(order.id, { subject, body, items: refs }), `Enviado a ${order.contactEmails}.`);
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <span className="eyebrow">INGRESO A PLANTA · {MODE_LABEL[order.mode].toUpperCase()}</span>
          <h1>{order.customerName}</h1>
          <p className="muted">{order.code} · {rangeText(order.start ?? null, order.end ?? null)}{order.notes ? ` · ${order.notes}` : ""}</p>
        </div>
        <div className="toolbar">
          <Link to="/rrhh/ingresos-planta" className="btn btn-outline">← Ingresos</Link>
          <Link to={`/ventas/ordenes-servicio/${order.id}`} className="btn btn-outline">Orden de servicio</Link>
          <Link to="/rrhh/ayuda#ingresos-planta" className="btn btn-outline">Ayuda</Link>
        </div>
      </div>
      {error && <div className="alert">{error}</div>}
      {message && <div className="alert ok">{message}</div>}
      {order.mode === "SinDefinir" && (
        <div className="alert">{order.customerId
          ? <>Todavía no está definido qué pide este cliente. Definilo en <Link to="/rrhh/ingresos-planta">Ingresos a planta</Link> para poder avisarle.</>
          : "La orden no está ligada a un cliente del directorio: elegilo en la orden para poder avisarle."}</div>
      )}
      {problems.length > 0 && order.mode !== "Nada" && (
        <div className="alert"><strong>Antes de mandar</strong><ul style={{ margin: "6px 0 0" }}>{problems.map((p) => <li key={p}>{p}</li>)}</ul></div>
      )}

      <section className="card pad stack" style={{ gap: 8 }}>
        <div className="row" style={{ justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
          <h2 style={{ margin: 0 }}>Documentos ({chosen.length})</h2>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost compact" onClick={() => setShowAll(!showAll)}>{showAll ? "Ver solo lo que piden" : "Agregar otro documento"}</button>
            <button type="button" className="btn btn-outline" disabled={busy || chosen.length === 0}
              onClick={() => void run(() => api.downloadPlantPacket(order.employeeIds, order.vehicleIds, refs), "ZIP descargado.", false)}>Descargar ZIP</button>
          </div>
        </div>
        {owners.length === 0 && <p className="muted">No hay documentos cargados de lo que pide esta planta.</p>}
        {owners.map((o) => (
          <div key={o.ownerId}>
            <strong>{o.ownerType === "Person" ? "👤" : o.ownerType === "Company" ? "🏢" : "🚚"} {o.ownerName}</strong>
            {visible.filter((i) => i.ownerId === o.ownerId).map((i) => (
              <label key={key(i)} className="row" style={{ gap: 8, alignItems: "center" }}>
                <input type="checkbox" style={{ width: "auto" }} disabled={!i.hasFile} checked={selected.has(key(i))}
                  onChange={(e) => setSelected((prev) => { const n = new Set(prev); if (e.target.checked) n.add(key(i)); else n.delete(key(i)); return n; })} />
                <span>{i.label}{i.expirationDate && <span className="muted"> · vence {day(i.expirationDate)}</span>}</span>
                {!i.hasFile ? <span className="badge warn">Sin archivo</span> : i.state === "Vencido" ? <span className="badge off">Vencido</span>
                  : i.expiresBefore ? <span className="badge warn">Vence antes de terminar</span> : null}
              </label>
            ))}
          </div>
        ))}
      </section>

      {order.mode === "Mail" && order.isOpen && (
        <section className="card pad stack" style={{ gap: 12 }}>
          <h2 style={{ margin: 0 }}>Mail</h2>
          <p className="muted" style={{ margin: 0 }}>De <strong>{order.sender ?? "— falta configurar rrhh@ —"}</strong> para <strong>{order.contactName ? `${order.contactName} · ` : ""}{order.contactEmails}</strong></p>
          <label>Asunto<input maxLength={300} value={subject} disabled={!canEdit} onChange={(e) => setSubject(e.target.value)} /></label>
          <label>Mensaje<textarea rows={14} value={body} disabled={!canEdit} onChange={(e) => setBody(e.target.value)} /></label>
          <p className="muted t-small" style={{ margin: 0 }}>Se agrega la firma de la casilla y los documentos tildados en un ZIP (hasta 10 MB).</p>
          {canEdit && <div><button type="button" className="btn" disabled={busy || !order.sender || !subject.trim() || !body.trim()} onClick={send}>{busy ? "Enviando…" : order.pending ? "Enviar" : "Enviar otra vez"}</button></div>}
        </section>
      )}
      {order.mode === "Portal" && order.isOpen && canEdit && order.pending && (
        <section className="card pad row" style={{ gap: 12, alignItems: "center" }}>
          <span>Bajá el ZIP y cargalo en el portal del cliente.</span>
          <button type="button" className="btn" disabled={busy} onClick={() => void run(() => api.markPlantAccessPortal(order.id), "Quedó marcado como cargado en el portal.")}>Ya lo cargué en el portal</button>
        </section>
      )}

      {order.deliveries.length > 0 && (
        <section className="card pad stack" style={{ gap: 8 }}>
          <h2 style={{ margin: 0 }}>Lo que ya se hizo</h2>
          {order.deliveries.map((d) => (
            <div key={d.id}>
              <strong>{new Date(d.doneAtUtc).toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" })}</strong> · {d.doneBy} · {d.mode === "Portal" ? "cargado en el portal" : `enviado a ${d.recipients}`}
              {d.documents.length > 0 && <div className="muted t-small">{d.documents.join(" · ")}</div>}
            </div>
          ))}
        </section>
      )}
    </div>
  );
}
