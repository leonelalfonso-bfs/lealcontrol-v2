import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { ServiceOrder, ServiceOrderClosing, ServiceOrderEvent, ServiceOrderItem, ServiceOrderProduct, ServiceOrderRemitoPreview } from "../../api/types";
import { useCan } from "../../context/PermissionsContext";
import { useDebouncedValue } from "../../lib/useDebouncedValue";
import { num } from "../../lib/fleet";
import { FileAttachment } from "../FileAttachment";
import { Modal } from "../ui/Modal";

type Row = {
  productId: string | null; code: string; description: string; quantity: string; unit: string; serialNumbers: string;
  billable: boolean; unitPrice: string; discountPercent: number; taxRate: number; quoted: boolean; agreedPrice: number | null;
};

const toRow = (i: ServiceOrderItem & Partial<ServiceOrderClosing["items"][number]>): Row => ({
  productId: i.productId ?? null, code: i.code, description: i.description, quantity: i.quantity > 0 ? String(i.quantity) : "", unit: i.unit, serialNumbers: i.serialNumbers ?? "",
  billable: i.billable, unitPrice: i.unitPrice == null ? "" : String(i.unitPrice), discountPercent: i.discountPercent ?? 0, taxRate: i.taxRate ?? 21,
  quoted: i.quoted ?? false, agreedPrice: i.agreedPrice ?? null
});

const netPrice = (r: Row) => Number(r.unitPrice || 0) * (100 - r.discountPercent) / 100;
const when = (iso: string) => new Date(iso).toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" });

/**
 * Orden de servicio, de la salida al cierre: el remito que se lleva para firmar, los repuestos posibles, y el cierre con lo
 * usado y sus precios. Al cerrar, los repuestos se suman al remito, sale su stock y se puede facturar.
 */
export function ServiceOrderClosingSection({ order, onChanged }: { order: ServiceOrder; onChanged: (order: ServiceOrder) => void }) {
  const seesPrices = useCan("sales", "View");
  const canEdit = useCan("sales", "Edit");
  const canApprove = useCan("sales", "Approve");
  const [closing, setClosing] = useState<ServiceOrderClosing | null>(null);
  const [rows, setRows] = useState<Row[]>([]);
  const [events, setEvents] = useState<ServiceOrderEvent[]>([]);
  const [dirty, setDirty] = useState(false);
  const [search, setSearch] = useState("");
  const debounced = useDebouncedValue(search, 300);
  const [products, setProducts] = useState<ServiceOrderProduct[]>([]);
  const [preview, setPreview] = useState<ServiceOrderRemitoPreview | null>(null);
  const [lines, setLines] = useState<Record<string, string>>({});
  const [work, setWork] = useState({ workPerformed: "", observations: "" });
  const [reason, setReason] = useState<{ action: "cancel" | "reopen"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const open = order.status === "Pending" || order.status === "Scheduled" || order.status === "InProgress";
  const linked = Boolean(order.remitoId) && !order.remitoGenerated;
  const locked = !canEdit || !open || !closing?.partsEditable;
  const internal = order.noOrderReason === "Internal";
  const showPrices = seesPrices && !internal;
  // Un servicio de un pedido o una visita se cobra; garantía y cortesía, no.
  const chargesByDefault = Boolean(order.salesOrderId) || order.noOrderReason === "Visit";
  const currency = closing?.currency.startsWith("USD") ? "U$D" : "$";
  const money = (value: number) => `${currency} ${value.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

  const load = useCallback(async () => {
    if (seesPrices) {
      const data = await api.getServiceOrderClosing(order.id);
      setClosing(data);
      setRows(data.items.map(toRow));
    } else {
      setRows((await api.listServiceOrderItems(order.id)).map(toRow));
    }
    setDirty(false);
    setEvents(await api.listServiceOrderEvents(order.id));
  }, [order.id, seesPrices]);

  // Se vuelve a leer cuando cambia el estado, el pedido o el remito de la orden.
  useEffect(() => {
    load().catch((e: Error) => setError(e.message));
  }, [load, order.status, order.salesOrderId, order.remitoId]);

  // Aparte: generar el remito o iniciar la orden no borra lo que se estaba escribiendo.
  useEffect(() => {
    setWork({ workPerformed: order.workPerformed ?? "", observations: order.observations ?? "" });
  }, [order.id, order.workPerformed, order.observations]);

  useEffect(() => {
    if (locked || debounced.trim().length < 2) { setProducts([]); return; }
    api.searchServiceOrderProducts(debounced.trim()).then(setProducts).catch(() => setProducts([]));
  }, [debounced, locked]);

  const run = async (action: () => Promise<string>) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      setMessage(await action());
      return true;
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo completar.");
      return false;
    } finally {
      setBusy(false);
    }
  };

  const update = (index: number, patch: Partial<Row>) => {
    setRows((r) => r.map((row, i) => (i === index ? { ...row, ...patch } : row)));
    setDirty(true);
  };
  const add = (row: Partial<Row>) => {
    setRows((r) => [...r, { productId: null, code: "", description: "", quantity: "1", unit: "UN", serialNumbers: "", billable: chargesByDefault, unitPrice: "", discountPercent: 0, taxRate: 21, quoted: false, agreedPrice: null, ...row }]);
    setDirty(true);
  };

  const payload = () => rows.map((r) => ({
    productId: r.productId, code: r.code, description: r.description, quantity: Number(r.quantity || 0), unit: r.unit, serialNumbers: r.serialNumbers,
    billable: internal ? false : r.billable, unitPrice: r.unitPrice === "" ? null : Number(r.unitPrice), discountPercent: r.discountPercent, taxRate: r.taxRate, quoted: r.quoted
  }));

  const saveList = () => run(async () => {
    await api.saveServiceOrderItems(order.id, payload());
    await load();
    return "Lista de repuestos guardada.";
  });

  const openRemito = () => run(async () => {
    const p = await api.getServiceOrderRemitoPreview(order.id);
    setPreview(p);
    // Por defecto, una unidad de cada línea pendiente del pedido (un servicio, un remito).
    setLines(Object.fromEntries(p.orderLines.map((l) => [l.id, l.pending > 0 ? String(Math.min(1, l.pending)) : "0"])));
    return "";
  });

  const generate = () => run(async () => {
    // Lo que se haya agregado a la lista sale impreso en el remito: se guarda antes.
    if (dirty) await api.saveServiceOrderItems(order.id, payload());
    const result = await api.createServiceOrderRemito(order.id,
      (preview?.orderLines ?? []).map((l) => ({ orderLineId: l.id, quantity: Number(lines[l.id] || 0) })).filter((l) => l.quantity > 0));
    setPreview(null);
    onChanged(await api.getServiceOrder(order.id));
    return `Remito ${result.remitoNumber} listo para imprimir y llevar.`;
  });

  const close = async () => {
    // Sin cantidad es "no se usó": se avisa, porque así no llega al remito ni a la factura.
    const blank = locked ? [] : rows.filter((r) => !(Number(r.quantity) > 0));
    if (blank.length > 0 && !window.confirm(`Quedaron sin cantidad en "Usado":\n\n${blank.map((r) => `• ${r.description || "Material sin descripción"}`).join("\n")}\n\nSe toman como NO usados: no van al remito ni a la factura. ¿Cerrar igual?`)) return;
    await run(async () => {
      onChanged(await api.completeServiceOrder(order.id, { ...work, items: locked ? undefined : payload() }));
      if (internal || !order.remitoId || linked) return "Orden cerrada.";
      if (used.length === 0) return `Orden cerrada sin repuestos: el remito ${order.remitoNumber} lleva solo el servicio.`;
      const free = used.length - charged.length;
      return `Orden cerrada. El remito ${order.remitoNumber} quedó con ${used.length === 1 ? "1 repuesto usado" : `${used.length} repuestos usados`}${free > 0 ? `, ${free} sin cargo (no ${free === 1 ? "va" : "van"} a la factura)` : ""}.`;
    });
  };

  const confirmReason = async () => {
    if (!reason) return;
    const { action, text } = reason;
    const ok = await run(async () => {
      onChanged(await (action === "cancel" ? api.cancelServiceOrder(order.id, text) : api.reopenServiceOrder(order.id, text)));
      return action === "cancel" ? "Orden cancelada." : "Orden reabierta: corregí los repuestos y volvé a cerrarla.";
    });
    if (ok) setReason(null);
  };

  const used = rows.filter((r) => Number(r.quantity) > 0);
  const charged = used.filter((r) => r.billable && !internal);
  const partsNet = charged.reduce((sum, r) => sum + Number(r.quantity) * netPrice(r), 0);
  const missingPrice = showPrices && charged.some((r) => !(Number(r.unitPrice) > 0));
  const running = order.status === "Scheduled" || order.status === "InProgress";
  const needsRemito = running && !order.remitoId && !internal && used.length > 0;

  return (
    <section className="card pad stack" style={{ gap: 14 }}>
      <div className="row" style={{ justifyContent: "space-between", flexWrap: "wrap", gap: 10 }}>
        <h3 style={{ margin: 0 }}>Remito, repuestos y cierre</h3>
        <div className="row" style={{ gap: 8, flexWrap: "wrap" }}>
          {canEdit && order.status === "Scheduled" && (
            <button type="button" className="btn btn-outline compact" disabled={busy} onClick={() => void run(async () => { if (dirty) await api.saveServiceOrderItems(order.id, payload()); onChanged(await api.startServiceOrder(order.id)); return "Orden en curso."; })}>Iniciar</button>
          )}
          {order.remitoId ? (
            <Link className="btn btn-outline compact" to={`/remitos/${order.remitoId}/imprimir`}>📄 Remito {order.remitoNumber}</Link>
          ) : canEdit && running && !internal && (
            <button type="button" className="btn compact" disabled={busy} onClick={() => void openRemito()}>Generar remito para llevar…</button>
          )}
        </div>
      </div>

      {error && <div className="alert" style={{ margin: 0 }}>{error}</div>}
      {message && <div className="alert ok" style={{ margin: 0 }}>{message}</div>}
      {order.status === "Pending" && <p className="muted t-small" style={{ margin: 0 }}>Poné inicio y fin para programarla. Después se genera el remito que lleva el técnico.</p>}
      {linked && <p className="muted t-small" style={{ margin: 0 }}>Los repuestos de esta garantía son los del remito {order.remitoNumber}, que ya los descontó del stock.</p>}

      {preview && (
        <div className="card pad stack" style={{ gap: 10 }}>
          <strong>Remito para llevar{preview.salesOrderNumber ? ` · pedido ${preview.salesOrderNumber}` : ""}</strong>
          {!preview.ready ? <div className="alert" style={{ margin: 0 }}>{preview.problem}</div> : (
            <>
              {preview.orderLines.length > 0 ? (
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Línea del pedido</th><th>Pedido</th><th>Entregado</th><th>Pendiente</th><th style={{ width: 120 }}>En este remito</th></tr></thead>
                    <tbody>
                      {preview.orderLines.map((l) => (
                        <tr key={l.id}>
                          <td>{l.description}</td>
                          <td>{num(l.ordered, 2)}</td>
                          <td>{num(l.delivered, 2)}</td>
                          <td>{num(l.pending, 2)}</td>
                          <td><input type="number" min={0} max={l.pending} step="0.01" disabled={l.pending <= 0} value={lines[l.id] ?? "0"} onChange={(e) => setLines({ ...lines, [l.id]: e.target.value })} /></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              ) : <p className="muted" style={{ margin: 0 }}>La orden no tiene pedido: el remito lleva el servicio.</p>}
              <p className="muted t-small" style={{ margin: 0 }}>
                Los repuestos salen impresos con la cantidad en blanco, para completar y firmar en el lugar. Su stock se descuenta recién al cerrar la orden.
              </p>
              <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
                <button type="button" className="btn btn-outline" onClick={() => setPreview(null)}>Cancelar</button>
                <button type="button" className="btn" disabled={busy} onClick={() => void generate()}>{busy ? "Generando…" : "Generar remito"}</button>
              </div>
            </>
          )}
        </div>
      )}

      <div className="stack" style={{ gap: 8 }}>
        <div>
          <strong>Repuestos y materiales</strong>
          {!locked && <div className="muted t-small">Los cotizados como opcionales aparecen solos. Poné la cantidad de lo que se usó; lo que queda vacío no se usó.</div>}
        </div>
        {rows.length === 0 ? <p className="muted" style={{ margin: 0 }}>Sin repuestos.</p> : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Producto o material</th><th style={{ width: 100 }}>Usado</th><th style={{ width: 150 }}>N° de serie</th>
                  {showPrices && <><th style={{ width: 80 }}>Se cobra</th><th style={{ width: 130 }}>Precio unit.</th><th style={{ width: 90 }}>IVA</th><th className="t-right">Neto</th></>}
                  {!locked && <th></th>}
                </tr>
              </thead>
              <tbody>
                {rows.map((r, i) => {
                  const quantity = Number(r.quantity || 0);
                  return (
                    <tr key={i}>
                      <td>
                        {r.productId ? <><strong>{r.description}</strong> <span className="muted">· {r.code}</span></>
                          : locked || r.quoted ? r.description
                          : <input aria-label="Descripción del material" value={r.description} maxLength={300} placeholder="Material sin código (no mueve stock)" onChange={(e) => update(i, { description: e.target.value })} />}
                        {showPrices && quantity > 0 && r.billable && (
                          r.agreedPrice == null
                            ? <div className="t-warn t-small">No estaba cotizado{locked ? "." : ": revisá el precio."}</div>
                            : Math.abs(netPrice(r) - r.agreedPrice) >= 0.01 && <div className="t-warn t-small">Precio pactado en el pedido: {money(r.agreedPrice)}</div>
                        )}
                      </td>
                      <td>
                        {locked ? (quantity > 0 ? `${num(quantity, 3)} ${r.unit}` : "—") : (
                          <input aria-label={`Cantidad usada de ${r.description}`} type="number" min={0} step="0.001" placeholder="—" value={r.quantity} onChange={(e) => update(i, { quantity: e.target.value })} />
                        )}
                      </td>
                      <td>{locked ? r.serialNumbers || "—" : <input aria-label={`Número de serie de ${r.description}`} value={r.serialNumbers} maxLength={300} onChange={(e) => update(i, { serialNumbers: e.target.value })} />}</td>
                      {showPrices && (
                        <>
                          <td className="t-center"><input aria-label={`Se cobra ${r.description}`} type="checkbox" disabled={locked} checked={r.billable} onChange={(e) => update(i, { billable: e.target.checked })} /></td>
                          <td>
                            {!r.billable ? <span className="muted">sin cargo</span> : locked ? money(Number(r.unitPrice || 0)) : (
                              <input aria-label={`Precio de ${r.description}`} type="number" min={0} step="0.01" value={r.unitPrice} onChange={(e) => update(i, { unitPrice: e.target.value })} />
                            )}
                            {r.billable && r.discountPercent > 0 && <div className="muted t-small">− {num(r.discountPercent, 2)}%</div>}
                          </td>
                          <td>
                            {!r.billable ? "—" : locked ? `${r.taxRate}%` : (
                              <select aria-label={`IVA de ${r.description}`} value={r.taxRate} onChange={(e) => update(i, { taxRate: Number(e.target.value) })}>
                                {[21, 10.5, 27, 0].map((rate) => <option key={rate} value={rate}>{rate}%</option>)}
                              </select>
                            )}
                          </td>
                          <td className="t-right">{r.billable && quantity > 0 ? money(quantity * netPrice(r)) : "—"}</td>
                        </>
                      )}
                      {!locked && (
                        <td className="t-right">
                          <button type="button" className="btn btn-outline compact" onClick={() => { setRows((x) => x.filter((_, k) => k !== i)); setDirty(true); }}>Quitar</button>
                        </td>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        {!locked && (
          <div className="row" style={{ gap: 10, flexWrap: "wrap", alignItems: "flex-start" }}>
            <div style={{ flex: "1 1 320px", position: "relative" }}>
              <input aria-label="Agregar un repuesto" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Agregar un repuesto: buscá por código o nombre…" />
              {products.length > 0 && (
                <div className="card" style={{ position: "absolute", zIndex: 5, left: 0, right: 0, marginTop: 4, padding: 4, maxHeight: 240, overflow: "auto" }}>
                  {products.map((p) => (
                    <button key={p.id} type="button" className="btn btn-outline compact" style={{ display: "block", width: "100%", marginBottom: 2 }}
                      onClick={() => { add({ productId: p.id, code: p.code, description: p.name, unit: p.unit, taxRate: p.taxRate, quantity: order.remitoId ? "1" : "" }); setSearch(""); setProducts([]); }}>
                      {p.name} <span className="muted">· {p.code}{p.trackStock ? ` · stock ${num(p.stock, 2)}` : " · sin control de stock"}</span>
                    </button>
                  ))}
                </div>
              )}
            </div>
            <button type="button" className="btn btn-outline" onClick={() => add({})}>+ Material sin código</button>
            <button type="button" className="btn btn-outline" disabled={busy || !dirty} onClick={() => void saveList()}>Guardar lista</button>
          </div>
        )}

        {showPrices && partsNet > 0 && (
          <div className={open ? "card pad" : "muted"} style={{ margin: 0, background: open ? "var(--lc-warn-bg)" : undefined }}>
            Repuestos que se cobran: <strong>{money(partsNet)}</strong> neto.
            {closing?.orderNet != null && <> El pedido era de {money(closing.orderNet)} neto.</>}
            {open && closing?.customerPurchaseOrder && <> El cliente compró con la orden de compra <strong>{closing.customerPurchaseOrder}</strong>: puede hacer falta que la amplíe antes de facturar.</>}
          </div>
        )}
      </div>

      {(order.remitoId || order.signedFileName) && (canEdit || order.signedFileName) && (
        <div className="row" style={{ gap: 10, flexWrap: "wrap" }}>
          <strong>Remito firmado</strong>
          {canEdit
            ? <FileAttachment path={`/api/v1/sales/service-orders/${order.id}/signed-file`} fileName={order.signedFileName} onChanged={() => void api.getServiceOrder(order.id).then(onChanged)} />
            : <button type="button" className="btn btn-outline compact" onClick={() => void api.openAttachedFile(`/api/v1/sales/service-orders/${order.id}/signed-file`).catch((e: Error) => setError(e.message))}>📎 Ver</button>}
          {running && !order.signedFileName && <span className="muted t-small">Subí la foto o el PDF con la firma del cliente.</span>}
        </div>
      )}

      {order.status === "Completed" && (
        <>
          <div><span className="muted">Trabajo realizado</span><p style={{ margin: "4px 0", whiteSpace: "pre-line" }}>{order.workPerformed}</p></div>
          {order.observations && <div><span className="muted">Observaciones</span><p style={{ margin: "4px 0", whiteSpace: "pre-line" }}>{order.observations}</p></div>}
        </>
      )}

      {canEdit && running && (
        <div className="stack" style={{ gap: 10, borderTop: "1px solid var(--lc-line)", paddingTop: 14 }}>
          <strong>Cierre</strong>
          <label>Trabajo realizado *
            <textarea rows={3} maxLength={4000} value={work.workPerformed} onChange={(e) => setWork({ ...work, workPerformed: e.target.value })} />
          </label>
          <label>Observaciones
            <textarea rows={2} maxLength={2000} value={work.observations} onChange={(e) => setWork({ ...work, observations: e.target.value })} />
          </label>
          {needsRemito && <div className="alert" style={{ margin: 0 }}>Se usaron repuestos: generá primero el remito.</div>}
          {missingPrice && <div className="alert" style={{ margin: 0 }}>Falta el precio de un repuesto que se cobra. Cargalo, o destildá "Se cobra".</div>}
          <div className="row" style={{ justifyContent: "space-between", gap: 8, flexWrap: "wrap" }}>
            <span className="muted t-small" style={{ flex: "1 1 280px" }}>
              Al cerrar confirmás cantidades y precios: {used.length === 0 ? "no se usaron repuestos" : `sale${used.length > 1 ? "n" : ""} del stock ${used.length} repuesto${used.length > 1 ? "s" : ""}`}{internal ? "." : " y se puede facturar."}
            </span>
            <button type="button" className="btn" disabled={busy || !work.workPerformed.trim() || missingPrice || needsRemito} onClick={() => void close()}>{busy ? "Cerrando…" : "Cerrar orden"}</button>
          </div>
        </div>
      )}
      {!canEdit && open && <p className="muted" style={{ margin: 0 }}>Todavía no se terminó. La cierra la oficina, desde Ventas.</p>}

      {canApprove && order.status !== "Cancelled" && (
        <div className="row" style={{ gap: 8, justifyContent: "flex-end" }}>
          {order.status === "Completed"
            ? <button type="button" className="btn btn-outline compact" onClick={() => setReason({ action: "reopen", text: "" })}>Reabrir para corregir…</button>
            : <button type="button" className="btn btn-outline compact" onClick={() => setReason({ action: "cancel", text: "" })}>Cancelar orden…</button>}
        </div>
      )}

      {events.length > 0 && (
        <details>
          <summary>Historial de la orden ({events.length})</summary>
          <ul className="t-small" style={{ margin: "8px 0 0", paddingLeft: 18 }}>
            {events.map((e) => <li key={e.id}><span className="muted">{when(e.at)}{e.by ? ` · ${e.by}` : ""}:</span> {e.text}</li>)}
          </ul>
        </details>
      )}

      <Modal open={reason !== null} onClose={() => setReason(null)} title={reason?.action === "reopen" ? `Reabrir ${order.code}` : `Cancelar ${order.code}`}
        footer={<>
          <button type="button" className="btn btn-outline" onClick={() => setReason(null)}>Volver</button>
          <button type="button" className="btn" disabled={busy || !reason?.text.trim()} onClick={() => void confirmReason()}>{reason?.action === "reopen" ? "Reabrir orden" : "Cancelar orden"}</button>
        </>}>
        <p style={{ marginTop: 0 }}>
          {reason?.action === "reopen"
            ? "Los repuestos vuelven al stock y el remito queda en servicio hasta que la cierres de nuevo. No se puede si ya está facturado."
            : `Libera a las personas y unidades asignadas${order.remitoGenerated ? ` y anula el remito ${order.remitoNumber}` : ""}.`}
        </p>
        {error && <div className="alert">{error}</div>}
        <label>Motivo *
          <textarea rows={2} maxLength={300} value={reason?.text ?? ""} onChange={(e) => setReason((r) => r && { ...r, text: e.target.value })} />
        </label>
      </Modal>
    </section>
  );
}
