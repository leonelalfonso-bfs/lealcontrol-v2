import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { Order, ServiceOrder } from "../../api/types";
import { useCan } from "../../context/PermissionsContext";
import { num, rangeText, serviceOrderStatusBadge, serviceOrderStatusLabel } from "../../lib/fleet";

/** Pedido de venta → sus órdenes de servicio: cuántas hay, cuándo son, en qué estado están y su remito. */
export function OrderServiceOrdersSection({ order, customerName }: { order: Order; customerName: string }) {
  const canEdit = useCan("sales", "Edit");
  const [orders, setOrders] = useState<ServiceOrder[] | null>(null);
  const [services, setServices] = useState(0);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    Promise.all([api.listServiceOrders({ salesOrderId: order.id }), api.getSalesOrderToCoordinate(order.id)])
      .then(([list, info]) => { setOrders([...list].reverse()); setServices(info.services); })
      .catch((e: Error) => setError(e.message));
  }, [order.id]);

  const active = (orders ?? []).filter((o) => o.status !== "Cancelled");
  const done = active.filter((o) => o.status === "Completed").length;
  const undated = active.filter((o) => o.status === "Pending").length;
  const missing = Math.max(0, services - active.length);
  const summary = [
    services > 0 && `${num(services, 2)} servicio${services === 1 ? "" : "s"} en el pedido`,
    `${active.length} orden${active.length === 1 ? "" : "es"}`,
    active.length > 0 && `${done} terminada${done === 1 ? "" : "s"}`,
    undated > 0 && `${undated} sin fecha`,
    missing > 0 && `${num(missing, 2)} sin coordinar`
  ].filter(Boolean).join(" · ");

  return (
    <section className="card pad" style={{ marginBottom: 24 }}>
      <div className="row" style={{ justifyContent: "space-between", flexWrap: "wrap", gap: 10 }}>
        <div>
          <h3 style={{ margin: 0 }}>Órdenes de servicio</h3>
          {orders && <p className="muted" style={{ margin: "4px 0 0" }}>{summary}</p>}
        </div>
        {canEdit && order.status !== "Cancelled" && (
          <Link className="btn" to={`/ventas/ordenes-servicio/nueva?salesOrderId=${order.id}&salesOrderLabel=${encodeURIComponent(`${order.orderNumber} · ${customerName}`)}`}>
            🛠️ Coordinar servicio
          </Link>
        )}
      </div>
      {error && <div className="alert">{error}</div>}
      {orders && orders.length > 0 && (
        <div className="table-wrap" style={{ marginTop: 12 }}>
          <table>
            <thead><tr><th>Orden</th><th>Trabajo</th><th>Cuándo</th><th>Técnicos y unidades</th><th>Estado</th><th>Remito</th></tr></thead>
            <tbody>
              {orders.map((o) => (
                <tr key={o.id}>
                  <td><Link to={`/ventas/ordenes-servicio/${o.id}`}><strong>{o.code}</strong></Link></td>
                  <td>{o.description.length > 70 ? `${o.description.slice(0, 70)}…` : o.description}</td>
                  <td>{rangeText(o.start, o.end)}</td>
                  <td>{[...o.people, ...o.vehicles].map((r) => r.label).join(" · ") || <span className="muted">—</span>}</td>
                  <td>
                    <span className={`badge ${serviceOrderStatusBadge[o.status]}`}>{serviceOrderStatusLabel(o.status)}</span>
                    {o.problems.length > 0 && <div className="t-danger t-small" title={o.problems.join("\n")}>⚠ {o.problems[0]}</div>}
                  </td>
                  <td>{o.remitoId ? <Link to={`/remitos/${o.remitoId}/imprimir`}>{o.remitoNumber}</Link> : <span className="muted">—</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
