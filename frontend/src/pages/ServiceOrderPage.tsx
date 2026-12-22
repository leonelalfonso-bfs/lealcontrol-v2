import { FormEvent, ReactNode, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api } from "../api/client";
import type { NoSalesOrderReason, RemitoOption, ResourceStatus, SalesOrderToCoordinate, ServiceOrder } from "../api/types";
import { ServiceOrderClosingSection } from "../components/sales/ServiceOrderClosingSection";
import { useCan } from "../context/PermissionsContext";
import { useDebouncedValue } from "../lib/useDebouncedValue";
import { NO_ORDER_REASONS, civilDate, fromArLocalInput, rangeText, serviceOrderOrigin, serviceOrderStatusBadge, serviceOrderStatusLabel, toArLocalInput } from "../lib/fleet";

type Form = {
  mode: "sales" | "none";
  reason: NoSalesOrderReason | "";
  remitoId: string;
  remitoLabel: string;
  customerId: string;
  customerName: string;
  salesOrderId: string;
  salesOrderLabel: string;
  location: string;
  description: string;
  start: string;
  end: string;
  employeeIds: string[];
  vehicleIds: string[];
};

const fromOrder = (o: ServiceOrder): Form => ({
  mode: o.salesOrderId ? "sales" : "none",
  reason: o.noOrderReason ?? "",
  remitoId: o.remitoId ?? "",
  remitoLabel: o.remitoId ? `${o.remitoNumber} · ${o.customerName}` : "",
  customerId: o.customerId ?? "",
  customerName: o.customerName,
  salesOrderId: o.salesOrderId ?? "",
  salesOrderLabel: o.salesOrderId ? `${o.salesOrderNumber} · ${o.customerName}` : "",
  location: o.location ?? "",
  description: o.description,
  start: toArLocalInput(o.start),
  end: toArLocalInput(o.end),
  employeeIds: o.people.map((p) => p.id),
  vehicleIds: o.vehicles.map((v) => v.id)
});

/** Orden de servicio: pedido de venta (o el motivo por el que no tiene), horario, técnicos y unidades (con su disponibilidad), y cierre. */
export function ServiceOrderPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const seesSales = useCan("sales", "View");
  const canEdit = useCan("sales", "Edit");
  const [params] = useSearchParams();
  const [order, setOrder] = useState<ServiceOrder | null>(null);
  const [form, setForm] = useState<Form>(() => {
    const day = params.get("day");
    return {
      mode: "sales", reason: "", remitoId: "", remitoLabel: "",
      customerId: "", customerName: "",
      salesOrderId: params.get("salesOrderId") ?? "", salesOrderLabel: params.get("salesOrderLabel") ?? "",
      location: "", description: "",
      start: day ? `${day}T08:00` : "", end: day ? `${day}T17:00` : "",
      employeeIds: [], vehicleIds: []
    };
  });
  const [lookup, setLookup] = useState("");
  const debouncedLookup = useDebouncedValue(lookup, 300);
  const [customers, setCustomers] = useState<{ id: string; name: string }[]>([]);
  const [remitos, setRemitos] = useState<RemitoOption[]>([]);
  const [remitoSearch, setRemitoSearch] = useState("");
  const debouncedRemito = useDebouncedValue(remitoSearch, 300);
  const [salesOrders, setSalesOrders] = useState<SalesOrderToCoordinate[]>([]);
  const [availability, setAvailability] = useState<{ people: ResourceStatus[]; vehicles: ResourceStatus[] } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const editable = canEdit && (!order || order.status === "Pending" || order.status === "Scheduled" || order.status === "InProgress");
  // El remito que se generó desde la orden ya no se cambia; el que se vinculó a una garantía, sí.
  const remitoFixed = Boolean(order?.remitoGenerated);

  useEffect(() => {
    if (!id) return;
    api.getServiceOrder(id).then((o) => { setOrder(o); setForm(fromOrder(o)); }).catch((e: Error) => setError(e.message));
  }, [id]);

  // Buscador de cliente o de pedido de venta.
  useEffect(() => {
    if (!editable) return;
    if (form.mode === "none") {
      if (debouncedLookup.trim().length < 2) { setCustomers([]); return; }
      api.searchServiceOrderCustomers(debouncedLookup.trim()).then(setCustomers).catch(() => setCustomers([]));
    } else {
      api.listSalesOrdersToCoordinate(debouncedLookup.trim()).then(setSalesOrders).catch(() => setSalesOrders([]));
    }
  }, [debouncedLookup, form.mode, editable]);

  // Garantía: el remito que ya se hizo.
  useEffect(() => {
    if (!editable || form.reason !== "Warranty" || form.remitoId || debouncedRemito.trim().length < 2) { setRemitos([]); return; }
    api.searchServiceOrderRemitos(debouncedRemito.trim()).then(setRemitos).catch(() => setRemitos([]));
  }, [debouncedRemito, form.reason, form.remitoId, editable]);

  // Disponibilidad de personas y unidades para el horario elegido.
  const start = fromArLocalInput(form.start);
  const end = fromArLocalInput(form.end);
  useEffect(() => {
    if (!editable || !start || !end || form.end <= form.start) { setAvailability(null); return; }
    api.getServiceOrderAvailability(start, end, id).then(setAvailability).catch(() => setAvailability(null));
  }, [start, end, id, editable, form.start, form.end]);

  const toggle = (key: "employeeIds" | "vehicleIds", value: string) =>
    setForm((f) => ({ ...f, [key]: f[key].includes(value) ? f[key].filter((x) => x !== value) : [...f[key], value] }));

  const run = async (action: () => Promise<ServiceOrder>, ok: string) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      const saved = await action();
      setOrder(saved);
      setForm(fromOrder(saved));
      setMessage(ok);
      return saved;
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
      return null;
    } finally {
      setBusy(false);
    }
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    const body = {
      description: form.description,
      customerId: form.mode === "none" && form.customerId ? form.customerId : null,
      customerName: form.mode === "none" ? form.customerName : undefined,
      noOrderReason: form.mode === "none" && form.reason ? form.reason : null,
      remitoId: form.mode === "none" && form.reason === "Warranty" && form.remitoId ? form.remitoId : null,
      salesOrderId: form.mode === "sales" && form.salesOrderId ? form.salesOrderId : null,
      location: form.location,
      start, end,
      employeeIds: form.employeeIds,
      vehicleIds: form.vehicleIds
    };
    const saved = await run(() => (order ? api.updateServiceOrder(order.id, body) : api.createServiceOrder(body)), "Orden guardada.");
    if (saved && !order) navigate(`/ventas/ordenes-servicio/${saved.id}`, { replace: true });
  };

  const resourceList = (title: string, list: ResourceStatus[] | undefined, key: "employeeIds" | "vehicleIds", empty: ReactNode) => (
    <div className="card pad stack" style={{ gap: 8, flex: "1 1 320px" }}>
      <strong>{title}</strong>
      {!list ? <p className="muted t-small" style={{ margin: 0 }}>Elegí inicio y fin para ver quién está disponible.</p>
        : list.length === 0 ? <p className="muted t-small" style={{ margin: 0 }}>{empty}</p>
        : list.map((r) => {
          const selected = form[key].includes(r.id);
          const blocked = r.blockers.length > 0;
          return (
            <label key={r.id} className="check-label" style={{ flexDirection: "row", alignItems: "flex-start", gap: 8, opacity: blocked && !selected ? 0.6 : 1 }}>
              <input type="checkbox" checked={selected} disabled={!editable || (blocked && !selected)} onChange={() => toggle(key, r.id)} style={{ marginTop: 3 }} />
              <span>
                <strong>{r.label}</strong>{r.detail ? <span className="muted"> · {r.detail}</span> : null}
                {r.blockers.map((b) => <div className="t-small" key={b} style={{ color: "var(--lc-danger, var(--lc-danger))" }}>✕ {b}</div>)}
                {r.warnings.map((w) => <div className="t-small" key={w} style={{ color: "var(--lc-warn, var(--lc-warn))" }}>⚠ {w}</div>)}
              </span>
            </label>
          );
        })}
    </div>
  );

  // Asignados que ya no figuran en la lista (por ejemplo, sin fecha): se muestran igual.
  const extra = (key: "employeeIds" | "vehicleIds") =>
    !availability && order ? (key === "employeeIds" ? order.people : order.vehicles).filter((r) => form[key].includes(r.id)) : [];

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <span className="eyebrow">VENTAS · ORDEN DE SERVICIO</span>
          <h1>{order ? `${order.code} · ${order.customerName}` : "Nueva orden de servicio"}</h1>
          {order && (
            <p className="muted">
              <span className={`badge ${serviceOrderStatusBadge[order.status]}`}>{serviceOrderStatusLabel(order.status)}</span>{" "}
              {rangeText(order.start, order.end)}{` · ${serviceOrderOrigin(order)}`}{order.createdBy ? ` · cargó ${order.createdBy}` : ""}
            </p>
          )}
        </div>
        <div className="toolbar">
          <Link to="/ventas/ordenes-servicio" className="btn btn-outline">← Órdenes</Link>
          <Link to="/ventas/agenda" className="btn btn-outline">Agenda</Link>
          {order?.salesOrderId && seesSales && <Link to={`/pedidos/${order.salesOrderId}`} className="btn btn-outline">Pedido</Link>}
          {order && <Link to={`/ventas/ordenes-servicio/${order.id}/informe`} className="btn btn-outline">📄 Informe</Link>}
          {order && (order.people.length > 0 || order.vehicles.length > 0) && (
            <Link to={`/rrhh/ingresos-planta/${order.id}`} className="btn btn-outline">🏭 Documentación para el cliente</Link>
          )}
        </div>
      </div>

      {error && <div className="alert" style={{ whiteSpace: "pre-line" }}>{error.replace("No se puede asignar: ", "No se puede asignar:\n").replaceAll(" · ", "\n")}</div>}
      {message && <div className="alert ok">{message}</div>}
      {order && order.problems.length > 0 && (
        <div className="alert">
          <strong>Atención: algo cambió desde que se programó.</strong>
          <ul style={{ margin: "6px 0 0" }}>{order.problems.map((p) => <li key={p}>{p}</li>)}</ul>
        </div>
      )}

      <form className="card pad stack" style={{ gap: 14, marginBottom: 20 }} onSubmit={(e) => void save(e)}>
        <div className="row" style={{ gap: 8, flexWrap: "wrap" }}>
          <button type="button" disabled={!editable || remitoFixed} className={`btn compact ${form.mode === "sales" ? "" : "btn-outline"}`} onClick={() => { setForm({ ...form, mode: "sales" }); setLookup(""); }}>De un pedido de venta</button>
          <button type="button" disabled={!editable || remitoFixed} className={`btn compact ${form.mode === "none" ? "" : "btn-outline"}`} onClick={() => { setForm({ ...form, mode: "none" }); setLookup(""); }}>Sin pedido…</button>
        </div>

        {form.mode === "none" ? (
          <div className="grid-3">
            <label>Por qué no tiene pedido *
              <select required disabled={!editable} value={form.reason}
                onChange={(e) => setForm({ ...form, reason: e.target.value as Form["reason"], ...(remitoFixed ? {} : { remitoId: "", remitoLabel: "" }) })}>
                <option value="">Elegí el motivo…</option>
                {NO_ORDER_REASONS.map((r) => <option key={r.value} value={r.value}>{r.label}</option>)}
              </select>
              {form.reason && <span className="muted t-small">{NO_ORDER_REASONS.find((r) => r.value === form.reason)?.hint}</span>}
            </label>
            {form.reason === "Warranty" && (
              <label style={{ gridColumn: "span 2" }}>Remito de la garantía
                {form.remitoId ? (
                  <div className="row" style={{ gap: 8, alignItems: "center" }}>
                    <strong>{form.remitoLabel}</strong>
                    {editable && !remitoFixed && <button type="button" className="btn btn-outline compact" onClick={() => setForm({ ...form, remitoId: "", remitoLabel: "" })}>Cambiar</button>}
                  </div>
                ) : (
                  <>
                    <input disabled={!editable} value={remitoSearch} onChange={(e) => setRemitoSearch(e.target.value)} placeholder="Buscar por número o cliente (o dejalo vacío y generalo desde la orden)" />
                    {remitos.length > 0 && (
                      <div className="card" style={{ marginTop: 4, padding: 4, maxHeight: 220, overflow: "auto" }}>
                        {remitos.map((r) => (
                          <button key={r.id} type="button" className="btn btn-outline compact" style={{ display: "block", width: "100%", marginBottom: 2 }}
                            onClick={() => { setForm({ ...form, remitoId: r.id, remitoLabel: `${r.number} · ${r.customerName}`, customerId: r.customerId, customerName: r.customerName }); setRemitoSearch(""); }}>
                            {r.number} · {r.customerName} <span className="muted">· {civilDate(r.date)}</span>
                          </button>
                        ))}
                      </div>
                    )}
                  </>
                )}
              </label>
            )}
            <label style={{ gridColumn: "span 2" }}>Cliente {form.reason === "Internal" ? "" : "*"}
              <input required={form.reason !== "Internal"} disabled={!editable || (form.reason === "Warranty" && Boolean(form.remitoId))} value={form.customerName}
                onChange={(e) => { setForm({ ...form, customerName: e.target.value, customerId: "" }); setLookup(e.target.value); }}
                placeholder="Escribí para buscar en Clientes (si todavía no es cliente, dejalo como texto)" />
              {customers.length > 0 && !form.customerId && (
                <div className="card" style={{ marginTop: 4, padding: 4 }}>
                  {customers.map((c) => (
                    <button key={c.id} type="button" className="btn btn-outline compact" style={{ display: "block", width: "100%", marginBottom: 2 }}
                      onClick={() => { setForm({ ...form, customerId: c.id, customerName: c.name }); setCustomers([]); }}>{c.name}</button>
                  ))}
                </div>
              )}
              {form.customerId && <span className="muted t-small">✓ cliente de la base</span>}
            </label>
          </div>
        ) : (
          <label>Pedido de venta *
            {form.salesOrderId ? (
              <div className="row" style={{ gap: 8, alignItems: "center" }}>
                <strong>{form.salesOrderLabel || "Pedido elegido"}</strong>
                {editable && !remitoFixed && <button type="button" className="btn btn-outline compact" onClick={() => setForm({ ...form, salesOrderId: "", salesOrderLabel: "" })}>Cambiar</button>}
              </div>
            ) : (
              <>
                <input value={lookup} onChange={(e) => setLookup(e.target.value)} placeholder="Buscar por número o cliente (pedidos confirmados o en preparación)" />
                <div className="card" style={{ marginTop: 4, padding: 4, maxHeight: 220, overflow: "auto" }}>
                  {salesOrders.length === 0 ? <span className="muted t-small">No hay pedidos abiertos que coincidan.</span> : salesOrders.map((s) => (
                    <button key={s.id} type="button" className="btn btn-outline compact" style={{ display: "block", width: "100%", marginBottom: 2 }}
                      onClick={() => setForm({ ...form, salesOrderId: s.id, salesOrderLabel: `${s.orderNumber} · ${s.customerName}` })}>
                      {s.orderNumber} · {s.customerName} {s.serviceOrders > 0 && <span className="muted">({s.serviceOrders} orden{s.serviceOrders > 1 ? "es" : ""} ya creada{s.serviceOrders > 1 ? "s" : ""})</span>}
                    </button>
                  ))}
                </div>
              </>
            )}
          </label>
        )}

        <div className="grid-3">
          <label style={{ gridColumn: "span 2" }}>Qué hay que hacer *
            <textarea required rows={2} maxLength={2000} disabled={!editable} value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
          </label>
          <label>Lugar
            <input maxLength={300} disabled={!editable} value={form.location} onChange={(e) => setForm({ ...form, location: e.target.value })} placeholder="Planta, dirección…" />
          </label>
          <label>Inicio
            <input type="datetime-local" disabled={!editable} value={form.start} onChange={(e) => setForm({ ...form, start: e.target.value, end: form.end || e.target.value })} />
          </label>
          <label>Fin
            <input type="datetime-local" disabled={!editable} min={form.start} value={form.end} onChange={(e) => setForm({ ...form, end: e.target.value })} />
          </label>
          <div className="row" style={{ alignItems: "flex-end" }}>
            {editable && (form.start || form.end) && (
              <button type="button" className="btn btn-outline compact" onClick={() => setForm({ ...form, start: "", end: "" })}>Dejar sin fecha</button>
            )}
          </div>
        </div>
        {!form.start && <p className="muted t-small" style={{ margin: 0 }}>Sin fecha, la orden queda "para coordinar" y no se controla la disponibilidad.</p>}

        <div className="row" style={{ gap: 14, flexWrap: "wrap", alignItems: "stretch" }}>
          {resourceList("Técnicos y choferes", availability?.people ?? (extra("employeeIds").length ? extra("employeeIds").map((r) => ({ ...r, blockers: [], warnings: [] })) : undefined), "employeeIds",
            <>No hay personas en la flota. Sumalas en <Link to="/rrhh/choferes-tecnicos">RRHH → Choferes, técnicos y licencias</Link>.</>)}
          {resourceList("Unidades", availability?.vehicles ?? (extra("vehicleIds").length ? extra("vehicleIds").map((r) => ({ ...r, blockers: [], warnings: [] })) : undefined), "vehicleIds",
            <>No hay unidades cargadas.</>)}
        </div>

        {editable && (
          <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
            <button className="btn" disabled={busy}>{busy ? "Guardando…" : order ? "Guardar cambios" : "Crear orden"}</button>
          </div>
        )}
      </form>

      {order && <ServiceOrderClosingSection order={order} onChanged={(o) => { setOrder(o); setForm(fromOrder(o)); }} />}
    </div>
  );
}
