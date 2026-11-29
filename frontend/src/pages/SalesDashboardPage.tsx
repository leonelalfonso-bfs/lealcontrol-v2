import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { CustomerSummary, Invoice, Order, Quote } from "../api/types";
import { SearchField } from "../components/ui/SearchField";

const ORDER_STATUS_LABEL: Record<string, string> = {
  Draft: "Borrador",
  Confirmed: "Confirmado",
  InPreparation: "En preparación",
  Dispatched: "Despachado",
  Delivered: "Entregado",
  Invoiced: "Facturado",
  Cancelled: "Cancelado"
};

const ORDER_STATUS_TONE: Record<string, string> = {
  Draft: "info",
  Confirmed: "ok",
  InPreparation: "warn",
  Dispatched: "info",
  Delivered: "warn"
};

const INVOICE_STATUS_LABEL: Record<string, string> = {
  Draft: "Borrador",
  PendingArca: "Pendiente ARCA",
  Rejected: "Rechazada ARCA",
  Authorized: "Autorizada",
  Voided: "Anulada",
  Cancelled: "Cancelada"
};

type QuoteBucket = "all" | "expired" | "expiring" | "draft" | "unanswered";
type RightTab = "orders" | "invoices";

function currencyLabel(currency?: string | null) {
  if (!currency || currency === "ARS") return "$";
  if (currency.startsWith("USD")) return "USD";
  return currency;
}

function formatAmount(amount?: number | null, currency?: string | null) {
  if (typeof amount !== "number" || Number.isNaN(amount) || amount <= 0) return null;
  return `${currencyLabel(currency)} ${amount.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

function shortDate(iso?: string | null) {
  if (!iso) return null;
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return null;
  return d.toLocaleDateString("es-AR", { day: "2-digit", month: "2-digit", year: "2-digit" });
}

function daysBetween(fromIso: string, nowMs: number) {
  const ms = Date.parse(fromIso);
  if (Number.isNaN(ms)) return 0;
  return Math.floor((nowMs - ms) / 86_400_000);
}

function quoteExpiryDays(q: Quote, nowMs: number) {
  const base = q.revisionDateUtc || q.updatedAtUtc || q.createdAtUtc;
  const baseMs = Date.parse(base);
  if (Number.isNaN(baseMs)) return null;
  const expiryMs = baseMs + (q.validDays || 15) * 86_400_000;
  return Math.ceil((expiryMs - nowMs) / 86_400_000);
}

type AttentionQuote = {
  quote: Quote;
  bucket: Exclude<QuoteBucket, "all">;
  priority: number;
  badge: string;
  tone: string;
  reason: string;
};

export function SalesDashboardPage() {
  const [quotes, setQuotes] = useState<Quote[]>([]);
  const [orders, setOrders] = useState<Order[]>([]);
  const [invoices, setInvoices] = useState<Invoice[]>([]);
  const [customers, setCustomers] = useState<Map<string, string>>(new Map());
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [quoteFilter, setQuoteFilter] = useState<QuoteBucket>("all");
  const [quoteSearch, setQuoteSearch] = useState("");
  const [quoteLimit, setQuoteLimit] = useState(12);
  const [closingQuoteId, setClosingQuoteId] = useState<string | null>(null);
  const [rightTab, setRightTab] = useState<RightTab>("orders");
  const [orderLimit, setOrderLimit] = useState(10);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    Promise.all([
      api.listQuotes(),
      api.listOrders(),
      api.listInvoices(),
      api.listAllCustomers("").catch(() => [] as CustomerSummary[])
    ])
      .then(([q, o, inv, custs]) => {
        if (cancelled) return;
        setQuotes(q || []);
        setOrders(o || []);
        setInvoices(inv || []);
        setCustomers(new Map((custs || []).map((c) => [c.id, c.tradeName || c.legalName])));
      })
      .catch((e) => {
        if (!cancelled) setError(e instanceof Error ? e.message : "No se pudo cargar el tablero de Ventas.");
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const nowMs = Date.now();
  const customerName = (customerId: string) => customers.get(customerId) || "Cliente";

  const handleCloseQuote = async (q: Quote) => {
    const isSent = q.status === "Sent";
    const prompt = isSent
      ? `¿Cerrar el presupuesto ${q.quoteNumber} (Rev. ${q.revision}) como rechazado?`
      : `¿Cerrar/anular el presupuesto ${q.quoteNumber} (Rev. ${q.revision})?`;
    if (!window.confirm(prompt)) return;
    setClosingQuoteId(q.id);
    setError(null);
    try {
      const updated = isSent ? await api.rejectQuote(q.id) : await api.cancelQuote(q.id);
      setQuotes((prev) => prev.map((item) => (item.id === q.id ? updated : item)));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cerrar el presupuesto.");
    } finally {
      setClosingQuoteId(null);
    }
  };

  // 1. Presupuestos aceptados listos para generar pedido de venta
  const readyToOrderQuotes = useMemo(
    () =>
      quotes
        .filter((q) => q.status === "Accepted")
        .sort((a, b) => Date.parse(a.updatedAtUtc) - Date.parse(b.updatedAtUtc)),
    [quotes]
  );

  // 2. Presupuestos que requieren atención
  const quotesNeedingAttention = useMemo(() => {
    const list: AttentionQuote[] = [];
    for (const q of quotes) {
      if (q.status === "Draft") {
        const age = Math.max(0, daysBetween(q.updatedAtUtc || q.createdAtUtc, nowMs));
        list.push({
          quote: q,
          bucket: "draft",
          priority: 2,
          badge: "Borrador",
          tone: "info",
          reason: age === 0 ? "Armado hoy, sin enviar" : `Sin enviar hace ${age} día${age === 1 ? "" : "s"}`
        });
        continue;
      }
      if (q.status === "Sent") {
        const daysLeft = quoteExpiryDays(q, nowMs);
        if (daysLeft !== null && daysLeft < 0) {
          list.push({
            quote: q,
            bucket: "expired",
            priority: 0,
            badge: "Vencido",
            tone: "danger",
            reason: `Venció hace ${Math.abs(daysLeft)} día${Math.abs(daysLeft) === 1 ? "" : "s"}`
          });
        } else if (daysLeft !== null && daysLeft <= 3) {
          list.push({
            quote: q,
            bucket: "expiring",
            priority: 1,
            badge: daysLeft === 0 ? "Vence hoy" : `Vence en ${daysLeft}d`,
            tone: "warn",
            reason: "Próximo a vencer — conviene hacer seguimiento"
          });
        } else {
          const sentDays = daysBetween(q.revisionDateUtc || q.updatedAtUtc || q.createdAtUtc, nowMs);
          if (sentDays >= 5) {
            list.push({
              quote: q,
              bucket: "unanswered",
              priority: 3,
              badge: `Sin respuesta (${sentDays}d)`,
              tone: "warn",
              reason: `Enviado hace ${sentDays} días sin confirmación`
            });
          }
        }
      }
    }
    return list.sort((a, b) => a.priority - b.priority || Date.parse(b.quote.updatedAtUtc) - Date.parse(a.quote.updatedAtUtc));
  }, [quotes, nowMs]);

  const quoteCounts = useMemo(() => {
    const counts = { all: quotesNeedingAttention.length, expired: 0, expiring: 0, draft: 0, unanswered: 0 };
    for (const item of quotesNeedingAttention) counts[item.bucket] += 1;
    return counts;
  }, [quotesNeedingAttention]);

  const filteredQuotes = useMemo(() => {
    const q = quoteSearch.trim().toLowerCase();
    return quotesNeedingAttention.filter((item) => {
      if (quoteFilter !== "all" && item.bucket !== quoteFilter) return false;
      if (!q) return true;
      const client = customerName(item.quote.customerId).toLowerCase();
      return (
        item.quote.quoteNumber.toLowerCase().includes(q) ||
        client.includes(q) ||
        (item.quote.ownerName || "").toLowerCase().includes(q)
      );
    });
  }, [quotesNeedingAttention, quoteFilter, quoteSearch, customers]);

  // 3. Pedidos en curso (no facturados ni cancelados)
  const activeOrders = useMemo(
    () =>
      orders
        .filter((o) => o.status !== "Invoiced" && o.status !== "Cancelled")
        .sort((a, b) => Date.parse(a.createdAtUtc) - Date.parse(b.createdAtUtc)),
    [orders]
  );

  // 4. Facturas sin autorizar en ARCA
  const pendingInvoices = useMemo(
    () =>
      invoices
        .filter((i) => i.status !== "Authorized" && i.status !== "Voided" && i.status !== "Cancelled")
        .sort((a, b) => Date.parse(b.createdAtUtc) - Date.parse(a.createdAtUtc)),
    [invoices]
  );

  useEffect(() => {
    if (pendingInvoices.length > 0 && activeOrders.length === 0) {
      setRightTab("invoices");
    }
  }, [pendingInvoices.length, activeOrders.length]);

  return (
    <div className="page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">VENTAS · CENTRO DE CONTROL</span>
          <h1>Ventas</h1>
          <p className="muted">Confirmaciones listas para pedir, presupuestos en seguimiento, pedidos en curso y facturación pendiente.</p>
        </div>
        <div className="toolbar">
          <Link className="btn btn-outline" to="/presupuestos/nuevo">+ Presupuesto</Link>
          <Link className="btn btn-outline" to="/pedidos/nuevo">+ Pedido</Link>
          <Link className="btn" to="/facturas/nueva">+ Factura</Link>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}

      <div className="kpi kpi-4" style={{ marginBottom: 18 }}>
        <Link className="card" to="/presupuestos" style={{ textDecoration: "none", color: "inherit" }}>
          <span className="muted">Confirmados para pedir</span>
          <strong>{loading ? "…" : readyToOrderQuotes.length}</strong>
          <span className="ops-kpi-sub">Aceptados sin pedido generado</span>
        </Link>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setQuoteFilter(quoteCounts.expired > 0 ? "expired" : "all")}>
          <span className="muted">Presupuestos a seguir</span>
          <strong>{loading ? "…" : quoteCounts.all}</strong>
          <span className="ops-kpi-sub">
            {quoteCounts.expired} vencido{quoteCounts.expired === 1 ? "" : "s"} · {quoteCounts.draft} borrador{quoteCounts.draft === 1 ? "" : "es"}
          </span>
        </div>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setRightTab("orders")}>
          <span className="muted">Pedidos en curso</span>
          <strong>{loading ? "…" : activeOrders.length}</strong>
          <span className="ops-kpi-sub">Pendientes de entrega o factura</span>
        </div>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setRightTab("invoices")}>
          <span className="muted">Facturas sin autorizar</span>
          <strong>{loading ? "…" : pendingInvoices.length}</strong>
          <span className="ops-kpi-sub">Borrador o pendientes ARCA</span>
        </div>
      </div>

      {readyToOrderQuotes.length > 0 && (
        <section className="card pad" style={{ marginBottom: 18 }}>
          <div className="section-head">
            <div>
              <h2>Listos para generar pedido de venta ({readyToOrderQuotes.length})</h2>
              <p className="muted">Presupuestos aceptados por el cliente que todavía no tienen pedido generado.</p>
            </div>
            <Link className="btn btn-outline compact" to="/presupuestos">Ver presupuestos →</Link>
          </div>
          <div className="ops-list">
            {readyToOrderQuotes.slice(0, 8).map((q) => {
              const amount = formatAmount(q.total, q.currency);
              const client = customerName(q.customerId);
              return (
                <div className="ops-row" key={q.id}>
                  <div className="ops-row-main">
                    <div className="ops-row-top">
                      <span className="ops-code">{q.quoteNumber} · Rev. {q.revision}</span>
                      <Link className="ops-client" to={`/presupuestos/${q.id}/imprimir`} title={client}>
                        {client}
                      </Link>
                      <span className="badge ok">Aceptado</span>
                    </div>
                    <div className="ops-row-meta">
                      <span>Actualizado {shortDate(q.updatedAtUtc) || "—"}</span>
                      {q.ownerName && <span>· {q.ownerName}</span>}
                    </div>
                  </div>
                  <div className="ops-row-side">
                    {amount && <span className="ops-amount">{amount}</span>}
                    <div className="ops-row-actions">
                      <Link className="btn btn-outline compact" to={`/presupuestos/${q.id}/imprimir`}>
                        Ver
                      </Link>
                      <Link className="btn compact" to={`/presupuestos?convertQuoteId=${q.id}`}>
                        → Pedido
                      </Link>
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        </section>
      )}

      <div className="ops-dashboard-grid">
        <section className="card pad">
          <div className="section-head">
            <div>
              <h2>Presupuestos que requieren atención</h2>
              <p className="muted">Filtrá por estado o buscá por cliente/número para ir directo al presupuesto.</p>
            </div>
            <Link className="btn btn-outline compact" to="/presupuestos">Todos →</Link>
          </div>

          <div className="ops-panel-controls">
            <div className="ops-filter-pills" role="tablist" aria-label="Filtrar presupuestos">
              <button
                type="button"
                className={quoteFilter === "all" ? "active" : ""}
                onClick={() => { setQuoteFilter("all"); setQuoteLimit(12); }}
              >
                Todos <span className="ops-pill-count">{quoteCounts.all}</span>
              </button>
              <button
                type="button"
                className={quoteFilter === "expired" ? "active" : ""}
                onClick={() => { setQuoteFilter("expired"); setQuoteLimit(12); }}
              >
                Vencidos <span className="ops-pill-count">{quoteCounts.expired}</span>
              </button>
              <button
                type="button"
                className={quoteFilter === "expiring" ? "active" : ""}
                onClick={() => { setQuoteFilter("expiring"); setQuoteLimit(12); }}
              >
                Por vencer <span className="ops-pill-count">{quoteCounts.expiring}</span>
              </button>
              <button
                type="button"
                className={quoteFilter === "draft" ? "active" : ""}
                onClick={() => { setQuoteFilter("draft"); setQuoteLimit(12); }}
              >
                Borradores <span className="ops-pill-count">{quoteCounts.draft}</span>
              </button>
              <button
                type="button"
                className={quoteFilter === "unanswered" ? "active" : ""}
                onClick={() => { setQuoteFilter("unanswered"); setQuoteLimit(12); }}
              >
                Sin respuesta <span className="ops-pill-count">{quoteCounts.unanswered}</span>
              </button>
            </div>
            <div className="ops-search-box">
              <SearchField
                value={quoteSearch}
                onChange={(v) => { setQuoteSearch(v); setQuoteLimit(12); }}
                placeholder="Buscar cliente o P-2026..."
                style={{ width: "100%" }}
              />
            </div>
          </div>

          {loading ? (
            <p className="muted">Cargando presupuestos…</p>
          ) : filteredQuotes.length === 0 ? (
            <p className="muted">No hay presupuestos en este filtro.</p>
          ) : (
            <>
              <div className="ops-list">
                {filteredQuotes.slice(0, quoteLimit).map(({ quote: q, badge, tone, reason }) => {
                  const amount = formatAmount(q.total, q.currency);
                  const client = customerName(q.customerId);
                  return (
                    <div className="ops-row" key={q.id}>
                      <div className="ops-row-main">
                        <div className="ops-row-top">
                          <span className="ops-code">{q.quoteNumber} · R{q.revision}</span>
                          <Link className="ops-client" to={`/presupuestos/${q.id}/imprimir`} title={client}>
                            {client}
                          </Link>
                          <span className={`badge ${tone}`}>{badge}</span>
                        </div>
                        <div className="ops-row-meta">
                          <span>{reason}</span>
                          {q.ownerName && <span>· {q.ownerName}</span>}
                          {shortDate(q.revisionDateUtc || q.updatedAtUtc) && (
                            <span>· {shortDate(q.revisionDateUtc || q.updatedAtUtc)}</span>
                          )}
                        </div>
                      </div>
                      <div className="ops-row-side">
                        {amount && <span className="ops-amount">{amount}</span>}
                        <div className="ops-row-actions">
                          <Link className="btn btn-outline compact" to={`/presupuestos/${q.id}/imprimir`}>
                            Ver
                          </Link>
                          <Link className="btn btn-outline compact" to={`/presupuestos?convertQuoteId=${q.id}`} title="Generar pedido de venta desde este presupuesto">
                            → Pedido
                          </Link>
                          <button
                            type="button"
                            className="btn ghost compact"
                            disabled={closingQuoteId === q.id}
                            onClick={() => void handleCloseQuote(q)}
                            title={q.status === "Sent" ? "Cerrar como rechazado" : "Cerrar / anular presupuesto"}
                          >
                            {closingQuoteId === q.id ? "Cerrando…" : "Cerrar"}
                          </button>
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
              {filteredQuotes.length > quoteLimit && (
                <div className="ops-footer-more">
                  <span>Mostrando {Math.min(quoteLimit, filteredQuotes.length)} de {filteredQuotes.length}</span>
                  <button
                    type="button"
                    className="btn btn-outline compact"
                    onClick={() => setQuoteLimit((n) => n + 15)}
                  >
                    Ver más
                  </button>
                </div>
              )}
            </>
          )}
        </section>

        <section className="card pad">
          <div className="section-head">
            <div>
              <h2>Pedidos y facturación</h2>
              <p className="muted">Seguimiento de pedidos activos y comprobantes sin autorizar en ARCA.</p>
            </div>
            <div style={{ display: "flex", gap: 6 }}>
              <Link className="btn btn-outline compact" to="/pedidos">Pedidos →</Link>
              <Link className="btn btn-outline compact" to="/facturas">Facturas →</Link>
            </div>
          </div>

          <div className="ops-panel-controls">
            <div className="ops-filter-pills" role="tablist" aria-label="Pedidos y facturación">
              <button
                type="button"
                className={rightTab === "orders" ? "active" : ""}
                onClick={() => setRightTab("orders")}
              >
                Pedidos en curso <span className="ops-pill-count">{activeOrders.length}</span>
              </button>
              <button
                type="button"
                className={rightTab === "invoices" ? "active" : ""}
                onClick={() => setRightTab("invoices")}
              >
                Sin autorizar ARCA <span className="ops-pill-count">{pendingInvoices.length}</span>
              </button>
            </div>
          </div>

          {loading ? (
            <p className="muted">Cargando…</p>
          ) : rightTab === "orders" ? (
            activeOrders.length === 0 ? (
              <p className="muted">No hay pedidos pendientes de entrega o facturación.</p>
            ) : (
              <>
                <div className="ops-list">
                  {activeOrders.slice(0, orderLimit).map((o) => {
                    const amount = formatAmount(o.total, o.currency);
                    const client = customerName(o.customerId);
                    const age = Math.max(0, daysBetween(o.createdAtUtc, nowMs));
                    return (
                      <div className="ops-row" key={o.id}>
                        <div className="ops-row-main">
                          <div className="ops-row-top">
                            <span className="ops-code">{o.orderNumber}</span>
                            <Link className="ops-client" to={`/pedidos/${o.id}`} title={client}>
                              {client}
                            </Link>
                            <span className={`badge ${ORDER_STATUS_TONE[o.status] || ""}`}>
                              {ORDER_STATUS_LABEL[o.status] || o.status}
                            </span>
                          </div>
                          <div className="ops-row-meta">
                            {o.quoteNumber && <span>Desde {o.quoteNumber}</span>}
                            <span>{age === 0 ? "Creado hoy" : `Hace ${age} día${age === 1 ? "" : "s"}`}</span>
                            {o.ownerName && <span>· {o.ownerName}</span>}
                          </div>
                        </div>
                        <div className="ops-row-side">
                          {amount && <span className="ops-amount">{amount}</span>}
                          <div className="ops-row-actions">
                            <Link className="btn btn-outline compact" to={`/pedidos/${o.id}`}>
                              Abrir
                            </Link>
                          </div>
                        </div>
                      </div>
                    );
                  })}
                </div>
                {activeOrders.length > orderLimit && (
                  <div className="ops-footer-more">
                    <span>Mostrando {Math.min(orderLimit, activeOrders.length)} de {activeOrders.length}</span>
                    <button
                      type="button"
                      className="btn btn-outline compact"
                      onClick={() => setOrderLimit((n) => n + 10)}
                    >
                      Ver más
                    </button>
                  </div>
                )}
              </>
            )
          ) : pendingInvoices.length === 0 ? (
            <p className="muted">No hay facturas en borrador ni rechazadas por ARCA. ¡Al día!</p>
          ) : (
            <div className="ops-list">
              {pendingInvoices.slice(0, 12).map((inv) => {
                const amount = formatAmount(inv.total, inv.currency);
                return (
                  <div className="ops-row" key={inv.id}>
                    <div className="ops-row-main">
                      <div className="ops-row-top">
                        <span className="ops-code">{inv.formattedNumber || `FC ${inv.invoiceType}`}</span>
                        <Link className="ops-client" to={`/facturas/${inv.id}/imprimir`} title={inv.customerName}>
                          {inv.customerName}
                        </Link>
                        <span className={`badge ${inv.status === "Rejected" ? "danger" : "warn"}`}>
                          {INVOICE_STATUS_LABEL[inv.status] || inv.status}
                        </span>
                      </div>
                      <div className="ops-row-meta">
                        <span>Emisión {shortDate(inv.issueDate) || "—"}</span>
                      </div>
                    </div>
                    <div className="ops-row-side">
                      {amount && <span className="ops-amount">{amount}</span>}
                      <div className="ops-row-actions">
                        <Link className="btn btn-outline compact" to={`/facturas/${inv.id}/imprimir`}>
                          Abrir
                        </Link>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </section>
      </div>
    </div>
  );
}
