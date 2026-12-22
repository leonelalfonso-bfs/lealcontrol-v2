import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { ServiceOrder } from "../../api/types";
import { rangeText, serviceOrderStatusBadge, serviceOrderStatusLabel } from "../../lib/fleet";

/** Ficha de la unidad → trabajos a los que está asignada (órdenes de servicio de Ventas). Solo para consultar. */
export function VehicleJobsSection({ vehicleId }: { vehicleId: string }) {
  const [orders, setOrders] = useState<ServiceOrder[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api.listServiceOrders({ vehicleId, status: "open" })
      .then((list) => setOrders([...list].sort((a, b) => (a.start ?? "9").localeCompare(b.start ?? "9"))))
      .catch((e: Error) => setError(e.message));
  }, [vehicleId]);

  return (
    <section className="card pad stack" style={{ gap: 10, marginBottom: 20 }}>
      <h3 style={{ margin: 0 }}>Próximos trabajos</h3>
      {error && <div className="alert" style={{ margin: 0 }}>{error}</div>}
      {orders && orders.length === 0 && <p className="muted" style={{ margin: 0 }}>No está asignada a ningún trabajo. Se asigna en Ventas → Órdenes de servicio.</p>}
      {orders && orders.length > 0 && (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Cuándo</th><th>Orden</th><th>Cliente</th><th>Quiénes van</th><th>Estado</th></tr></thead>
            <tbody>
              {orders.map((o) => (
                <tr key={o.id}>
                  <td>{rangeText(o.start, o.end)}</td>
                  <td><Link to={`/ventas/ordenes-servicio/${o.id}`}>{o.code}</Link></td>
                  <td>{o.customerName}{o.location && <div className="muted t-small">{o.location}</div>}</td>
                  <td>{o.people.map((p) => p.label).join(" · ") || <span className="muted">—</span>}</td>
                  <td><span className={`badge ${serviceOrderStatusBadge[o.status]}`}>{serviceOrderStatusLabel(o.status)}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
