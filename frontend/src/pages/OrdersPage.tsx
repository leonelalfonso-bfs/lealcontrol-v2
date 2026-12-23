import { orderProgress } from "../lib/orderProgress";
import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import { label, type CustomerSummary, type Order, type OrderStatus } from "../api/types";
import { ExcelToolbar, excelDate, excelNumber } from "../components/ExcelTools";
import { SearchField } from "../components/ui/SearchField";
import { useDebouncedValue } from "../lib/useDebouncedValue";

const statuses: OrderStatus[] = [
  "Draft",
  "Confirmed",
  "InPreparation",
  "Dispatched",
  "Delivered",
  "Invoiced",
  "Cancelled"
];

function getStatusBadge(status: OrderStatus) {
  switch (status) {
    case "Confirmed":
      return <span className="badge ok">🟢 Confirmado</span>;
    case "InPreparation":
      return <span className="badge warn">🟡 En Preparación</span>;
    case "Dispatched":
      return <span className="badge" style={{ backgroundColor: "var(--lc-info)", color: "#fff" }}>🚚 Despachado</span>;
    case "Delivered":
      return <span className="badge" style={{ backgroundColor: "var(--lc-ok)", color: "#fff" }}>✅ Entregado</span>;
    case "Invoiced":
      return <span className="badge" style={{ backgroundColor: "var(--lc-violet)", color: "#fff" }}>📄 Facturado</span>;
    case "Cancelled":
      return <span className="badge off">🔴 Cancelado</span>;
    case "Draft":
    default:
      return <span className="badge muted">📝 Borrador</span>;
  }
}

function pendingLabel(order: Order) {
  if (order.status === "Cancelled") return "—";
  const p = orderProgress(order);
  const missing = [
    p.toDeliver && (p.remitted ? "Entregar el resto" : "Entregar"),
    p.toInvoice && (p.invoiced ? "Facturar el resto" : "Facturar")
  ].filter(Boolean);
  return missing.length ? <span className="t-warn t-small">{missing.join(" · ")}</span> : <span className="t-ok t-small">Completo</span>;
}

export function OrdersPage() {
  const [orders, setOrders] = useState<Order[]>([]);
  const [customers, setCustomers] = useState<CustomerSummary[]>([]);
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebouncedValue(search);
  const [statusFilter, setStatusFilter] = useState("");
  const [pendingFilter, setPendingFilter] = useState<"" | "deliver" | "invoice">("");
  const [loading, setLoading] = useState(true);
  const [customersLoading, setCustomersLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [customerError, setCustomerError] = useState<string | null>(null);

  const loadData = async () => {
    try {
      setLoading(true);
      setError(null);
      const ordData = await api.listOrders(debouncedSearch, statusFilter);
      setOrders(ordData);
    } catch (err) {
      setError(err instanceof Error ? err.message : "Error al cargar los pedidos de venta");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, [debouncedSearch, statusFilter]);

  useEffect(() => {
    let active = true;
    api.listAllCustomers()
      .then((data) => { if (active) setCustomers(data); })
      .catch((err: unknown) => {
        if (active) setCustomerError(err instanceof Error ? err.message : "Error al cargar los nombres de clientes");
      })
      .finally(() => { if (active) setCustomersLoading(false); });
    return () => { active = false; };
  }, []);

  const customerMap = useMemo(() => {
    const map: Record<string, string> = {};
    for (const c of customers) map[c.id] = c.legalName;
    return map;
  }, [customers]);

  const shown = useMemo(() => orders.filter((o) => {
    if (!pendingFilter) return true;
    const p = orderProgress(o);
    return pendingFilter === "deliver" ? p.toDeliver : p.toInvoice;
  }), [orders, pendingFilter]);

  const kpis = useMemo(() => {
    const total = orders.length;
    const pending = orders.filter((o) => orderProgress(o).toDeliver).length;
    const toInvoice = orders.filter((o) => orderProgress(o).toInvoice).length;
    const totalArs = orders
      .filter((o) => o.status !== "Cancelled")
      .reduce((sum, o) => {
        let val = o.total;
        if (o.currency === "USD_BILLETE") val *= o.exchangeRateUsdBillete || 1;
        if (o.currency === "USD_DIVISA") val *= o.exchangeRateUsdDivisa || 1;
        return sum + val;
      }, 0);

    return { total, pending, toInvoice, totalArs };
  }, [orders]);

  return (
    <>
      <div className="page-head">
        <div>
          <h1>Pedidos de Venta</h1>
          <p className="muted">Gestión de órdenes confirmadas, preparación de entrega y remitación</p>
        </div>
        <div className="toolbar"><ExcelToolbar fileName="pedidos-venta" rows={shown} columns={[{ key: "orderNumber", header: "Número" }, { key: "customerId", header: "Cliente", value: row => customerMap[row.customerId] ?? "Cliente registrado" }, { key: "createdAtUtc", header: "Fecha", value: row => excelDate(row.createdAtUtc) }, { key: "status", header: "Estado" }, { key: "currency", header: "Moneda" }, { key: "total", header: "Total", value: row => excelNumber(row.total) }]} /><Link className="btn" to="/pedidos/nuevo">
          + Nuevo Pedido
        </Link></div>
      </div>

      <div className="kpi kpi-4">
        <div className="card">
          <span className="muted">Total Pedidos</span>
          <strong>{kpis.total}</strong>
        </div>
        <div className="card">
          <span className="muted">Falta entregar</span>
          <strong className="t-warn">{kpis.pending}</strong>
        </div>
        <div className="card">
          <span className="muted">Falta facturar</span>
          <strong className="t-warn">{kpis.toInvoice}</strong>
        </div>
        <div className="card">
          <span className="muted">Monto Total Acumulado</span>
          <strong>${kpis.totalArs.toLocaleString("es-AR", { maximumFractionDigits: 2 })}</strong>
        </div>
      </div>

      {(error || customerError) && <div className="alert">{error || customerError}</div>}

      <div className="card pad toolbar" style={{ marginBottom: 20 }}>
        <SearchField
          value={search}
          onChange={setSearch}
          placeholder="Buscar por número de pedido, presupuesto, responsable o nota"
          style={{ flex: "1 1 320px", maxWidth: 520 }}
        />
        <select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} style={{ width: 220 }}>
          <option value="">Todos los estados</option>
          {statuses.map((s) => (
            <option key={s} value={s}>
              {label(s)}
            </option>
          ))}
        </select>
        <select aria-label="Qué falta" value={pendingFilter} onChange={(e) => setPendingFilter(e.target.value as typeof pendingFilter)} style={{ width: 200 }}>
          <option value="">Completos y pendientes</option>
          <option value="deliver">Falta entregar</option>
          <option value="invoice">Falta facturar</option>
        </select>
      </div>

      <section className="card">
        {loading || customersLoading ? (
          <div className="pad muted">Cargando pedidos de venta…</div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Nro. Pedido</th>
                  <th>Cliente</th>
                  <th>Cotización Origen</th>
                  <th>Estado</th>
                  <th>Qué falta</th>
                  <th>Moneda / Total</th>
                  <th>Fecha</th>
                  <th className="t-right">Acciones</th>
                </tr>
              </thead>
              <tbody>
                {shown.map((o) => (
                  <tr key={o.id}>
                    <td>
                      <Link to={`/pedidos/${o.id}`}>
                        <strong>{o.orderNumber}</strong>
                      </Link>
                    </td>
                    <td>{customerMap[o.customerId] ?? "Cliente registrado"}</td>
                    <td>{o.quoteNumber ? <span className="badge muted">📄 {o.quoteNumber}</span> : "—"}</td>
                    <td>{getStatusBadge(o.status)}</td>
                    <td>{pendingLabel(o)}</td>
                    <td>
                      <strong>
                        {o.currency === "ARS" ? "ARS $" : "USD $"}
                        {o.total.toLocaleString("es-AR", { minimumFractionDigits: 2 })}
                      </strong>
                    </td>
                    <td>{new Date(o.createdAtUtc).toLocaleDateString("es-AR")}</td>
                    <td className="t-right">
                      <Link className="btn ghost compact" to={`/pedidos/${o.id}`}>
                        Ver Ficha ➔
                      </Link>
                    </td>
                  </tr>
                ))}
                {shown.length === 0 && (
                  <tr>
                    <td colSpan={8} className="muted t-center">
                      No se encontraron pedidos de venta cargados.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </>
  );
}
