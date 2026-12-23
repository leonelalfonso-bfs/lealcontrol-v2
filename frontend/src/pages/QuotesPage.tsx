import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../api/client";
import { ExcelToolbar, excelDate, excelNumber } from "../components/ExcelTools";
import type { CustomerSummary, Quote } from "../api/types";
import { SearchField } from "../components/ui/SearchField";
import { matchesSearch, parseSearch } from "../lib/search";
import { askReason } from "../lib/askReason";

export function QuotesPage() {
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const [quotes, setQuotes] = useState<Quote[]>([]);
  const [customers, setCustomers] = useState<CustomerSummary[]>([]);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [currencyFilter, setCurrencyFilter] = useState("");
  const [loading, setLoading] = useState(true);
  const [customersLoading, setCustomersLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [customerError, setCustomerError] = useState<string | null>(null);
  const [convertQuote, setConvertQuote] = useState<Quote | null>(null);
  const [selectedLineIds, setSelectedLineIds] = useState<string[]>([]);
  const [convertOc, setConvertOc] = useState("");
  const [keepOptional, setKeepOptional] = useState(true);
  const [converting, setConverting] = useState(false);

  const fetchQuotes = async () => {
    try {
      setLoading(true);
      setError(null);
      const quotesData = await api.listQuotes();
      setQuotes(quotesData);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Error al cargar presupuestos");
    } finally {
      setLoading(false);
    }
  };

  // El backend devuelve todos los presupuestos: se cargan una vez y se filtran localmente.
  useEffect(() => {
    fetchQuotes();
  }, []);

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
    for (const c of customers) {
      map[c.id] = c.legalName;
    }
    return map;
  }, [customers]);

  const customerSearchText = useMemo(() => {
    const map: Record<string, string> = {};
    for (const c of customers) {
      map[c.id] = [c.legalName, c.tradeName, c.documentNumber].filter(Boolean).join(" ");
    }
    return map;
  }, [customers]);

  const filteredQuotes = useMemo(() => {
    const tokens = parseSearch(search);
    return quotes.filter((q) => {
      if (statusFilter && q.status !== statusFilter) return false;
      if (currencyFilter && q.currency !== currencyFilter) return false;
      return matchesSearch(tokens, q.quoteNumber, customerSearchText[q.customerId], q.ownerName, q.notes, q.total);
    });
  }, [quotes, statusFilter, currencyFilter, search, customerSearchText]);

  const getStatusBadge = (status: string) => {
    switch (status) {
      case "Draft":
        return { label: "Borrador", badgeClass: "badge off" };
      case "Sent":
        return { label: "Enviado", badgeClass: "badge warn" };
      case "Accepted":
        return { label: "Aceptado", badgeClass: "badge warn" };
      case "Ordered":
        return { label: "Pedido de Venta", badgeClass: "badge ok" };
      case "Rejected":
        return { label: "Rechazado", badgeClass: "badge prio-high" };
      case "Expired":
        return { label: "Vencido", badgeClass: "badge off" };
      case "Cancelled":
        return { label: "Anulado", badgeClass: "badge prio-high" };
      default:
        return { label: status, badgeClass: "badge" };
    }
  };

  const getCurrencyDisplay = (curr: string) => {
    switch (curr) {
      case "USD_BILLETE":
        return { label: "U$D Billete", symbol: "U$D" };
      case "USD_DIVISA":
        return { label: "U$D Divisa", symbol: "U$D" };
      default:
        return { label: "ARS $", symbol: "$" };
    }
  };

  const handleSendQuote = async (e: React.MouseEvent, id: string) => {
    e.stopPropagation();
    try {
      await api.sendQuote(id);
      fetchQuotes();
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al cambiar estado");
    }
  };

  // Si venimos desde la Bandeja ("Revisar y generar pedido"), abrir directamente la selección de ítems pre-marcada.
  useEffect(() => {
    const quoteId = searchParams.get("convertQuoteId");
    if (!quoteId) return;
    const preLines = (searchParams.get("lines") || "").split(",").map((x) => x.trim()).filter(Boolean);
    const preOc = searchParams.get("oc") || "";
    setSearchParams({}, { replace: true });
    void (async () => {
      try {
        setConverting(true);
        const full = await api.getQuote(quoteId);
        const allLines = full.lines || [];
        const validPre = preLines.filter((id) => allLines.some((l) => l.id === id));
        setConvertQuote(full);
        setSelectedLineIds(validPre.length > 0 ? validPre : allLines.filter((l) => !l.isOptional).map((l) => l.id));
        setConvertOc(preOc);
      } catch (err: unknown) {
        setError(err instanceof Error ? err.message : "Error al cargar el presupuesto para convertir");
      } finally {
        setConverting(false);
      }
    })();
  }, [searchParams, setSearchParams]);

  const openConvertModal = async (e: React.MouseEvent, quoteId: string) => {
    e.stopPropagation();
    try {
      setConverting(true);
      const full = await api.getQuote(quoteId);
      const allLines = full.lines || [];
      setConvertQuote(full);
      setSelectedLineIds(allLines.filter((l) => !l.isOptional).map((l) => l.id));
      setConvertOc("");
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al preparar la conversión");
    } finally {
      setConverting(false);
    }
  };

  const confirmConvertToOrder = async () => {
    if (!convertQuote) return;
    if (selectedLineIds.length === 0) {
      alert("Seleccioná al menos un ítem del presupuesto para generar el pedido.");
      return;
    }
    try {
      setConverting(true);
      const order = await api.createOrderFromQuote(convertQuote.id, [], selectedLineIds, convertOc, keepOptional);
      setConvertQuote(null);
      setConvertOc("");
      navigate(`/pedidos/${order.id}`);
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al convertir a pedido");
    } finally {
      setConverting(false);
    }
  };

  const handleCancelQuote = async (e: React.MouseEvent, id: string, quoteNumber: string) => {
    e.stopPropagation();
    if (!confirm(`¿Anular el presupuesto ${quoteNumber}? Queda en el listado como anulado y no se puede aceptar ni pasar a pedido.`)) {
      return;
    }
    try {
      await api.cancelQuote(id);
      fetchQuotes();
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al anular el presupuesto");
    }
  };

  const handleDeleteQuote = async (e: React.MouseEvent, id: string, quoteNumber: string) => {
    e.stopPropagation();
    const reason = askReason(`¿Eliminar el presupuesto ${quoteNumber}? Sale del listado.`);
    if (!reason) return;
    try {
      await api.deleteQuote(id, reason);
      fetchQuotes();
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al eliminar el presupuesto");
    }
  };

  const toggleLine = (lineId: string) => {
    setSelectedLineIds((prev) =>
      prev.includes(lineId) ? prev.filter((id) => id !== lineId) : [...prev, lineId]
    );
  };

  return (
    <>
      <div className="page-head">
        <div>
          <h1>Presupuestos Comerciales</h1>
          <p className="muted">Gestión de cotizaciones multimoneda para clientes</p>
        </div>
        <div className="toolbar"><ExcelToolbar fileName="presupuestos" rows={quotes} columns={[{ key: "quoteNumber", header: "Número" }, { key: "customerId", header: "Cliente", value: row => customerMap[row.customerId] ?? "Cliente registrado" }, { key: "status", header: "Estado" }, { key: "currency", header: "Moneda" }, { key: "total", header: "Total", value: row => excelNumber(row.total) }, { key: "createdAtUtc", header: "Fecha", value: row => excelDate(row.createdAtUtc) }]} /><button type="button" className="btn" onClick={() => navigate("/presupuestos/historicos")}>Historial anterior</button><button
          type="button"
          onClick={() => navigate("/presupuestos/nuevo")}
          className="btn"
        >
          + Nuevo Presupuesto
        </button></div>
      </div>

      {(error || customerError) && <div className="alert">{error || customerError}</div>}

      {/* Toolbar & Filters */}
      <div className="card pad toolbar" style={{ marginBottom: "20px" }}>
        <SearchField
          value={search}
          onChange={setSearch}
          resultCount={filteredQuotes.length}
          placeholder="Buscar por número, cliente, CUIT, responsable o nota"
          style={{ flex: "1 1 320px" }}
        />

        <select
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value)}
          style={{ width: "180px" }}
        >
          <option value="">Todos los Estados</option>
          <option value="Draft">Borrador</option>
          <option value="Sent">Enviado</option>
          <option value="Accepted">Aceptado</option>
          <option value="Ordered">Pedido de Venta</option>
          <option value="Rejected">Rechazado</option>
          <option value="Cancelled">Anulado</option>
        </select>

        <select
          value={currencyFilter}
          onChange={(e) => setCurrencyFilter(e.target.value)}
          style={{ width: "160px" }}
        >
          <option value="">Todas las Monedas</option>
          <option value="ARS">Pesos ($)</option>
          <option value="USD_BILLETE">U$D Billete</option>
          <option value="USD_DIVISA">U$D Divisa</option>
        </select>
      </div>

      {/* Quotes Table */}
      <section className="card">
        {loading || customersLoading ? (
          <div className="pad muted">Cargando presupuestos...</div>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Nro. Cotización</th>
                  <th>Rev.</th>
                  <th>Cliente</th>
                  <th>Estado</th>
                  <th>Moneda</th>
                  <th className="t-right">Subtotal</th>
                  <th className="t-right">Total</th>
                  <th>Responsable</th>
                  <th>Fecha</th>
                  <th className="t-right">Acciones</th>
                </tr>
              </thead>
              <tbody>
                {filteredQuotes.map((q) => {
                  const statusInfo = getStatusBadge(q.status);
                  const curr = getCurrencyDisplay(q.currency);

                  return (
                    <tr
                      key={q.id}
                      onClick={() => navigate(`/presupuestos/${q.id}/imprimir`)}
                      style={{ cursor: "pointer" }}
                    >
                      <td>
                        <strong>{q.quoteNumber}</strong>
                      </td>
                      <td>v{q.revision}</td>
                      <td>
                        <strong>{customerMap[q.customerId] || "Cliente sin registrar"}</strong>
                      </td>
                      <td>
                        <span className={`badge ${statusInfo.badgeClass}`}>
                          {statusInfo.label}
                        </span>
                      </td>
                      <td>
                        <span className={`badge ${q.currency !== "ARS" ? "warn" : ""}`}>
                          {curr.label}
                        </span>
                      </td>
                      <td className="t-right t-mono">
                        {curr.symbol} {q.subtotal.toLocaleString("es-AR", { minimumFractionDigits: 2 })}
                      </td>
                      <td className="t-right t-mono t-strong">
                        {curr.symbol} {q.total.toLocaleString("es-AR", { minimumFractionDigits: 2 })}
                      </td>
                      <td className="muted">{q.ownerName || "—"}</td>
                      <td className="muted">{new Date(q.createdAtUtc).toLocaleDateString("es-AR")}</td>
                      <td className="t-right">
                        <div style={{ display: "flex", gap: "6px", justifyContent: "flex-end" }}>
                          {(q.status === "Draft" || q.status === "Sent" || q.status === "Accepted" || q.status === "Expired") && (
                            <button
                              type="button"
                              onClick={(e) => void openConvertModal(e, q.id)}
                              className="btn compact"
                              disabled={converting}
                            >
                              Convertir a Pedido
                            </button>
                          )}
                          {q.status === "Draft" && (
                            <button
                              type="button"
                              onClick={(e) => handleSendQuote(e, q.id)}
                              className="btn ghost compact"
                            >
                              Marcar Enviado
                            </button>
                          )}
                          {q.status !== "Cancelled" && (
                            <button
                              type="button"
                              onClick={(e) => handleCancelQuote(e, q.id, q.quoteNumber)}
                              className="btn ghost compact"
                            >
                              Anular
                            </button>
                          )}
                          {q.status !== "Cancelled" && (
                            <button
                              type="button"
                              onClick={(e) => handleDeleteQuote(e, q.id, q.quoteNumber)}
                              className="btn ghost compact btn-outline danger"
                            >
                              Eliminar
                            </button>
                          )}
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation();
                              navigate(`/presupuestos/${q.id}/editar`);
                            }}
                            className="btn ghost compact"
                          >
                            Ver / Editar
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
                {filteredQuotes.length === 0 && (
                  <tr>
                    <td colSpan={10} className="muted t-center">
                      No se encontraron presupuestos comerciales.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {convertQuote && (
        <div className="modal-backdrop" onClick={() => !converting && setConvertQuote(null)}>
          <div className="modal-card" style={{ maxWidth: 560 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-head">
              <div>
                <span className="eyebrow">PEDIDO DE VENTA</span>
                <h2>Ítems a incluir de {convertQuote.quoteNumber}</h2>
              </div>
              <button type="button" className="icon-button" onClick={() => setConvertQuote(null)} disabled={converting}>
                ×
              </button>
            </div>
            <p className="muted">
              Elegí los renglones confirmados por el cliente (podés confirmar el presupuesto completo o solo algunos ítems).
            </p>
            <label style={{ display: "block", marginTop: 8 }}>
              <span className="t-small muted">N° de Orden de Compra del cliente (opcional)</span>
              <input
                type="text"
                value={convertOc}
                onChange={(e) => setConvertOc(e.target.value)}
                placeholder="Ej. OC-4521"
                maxLength={100}
                style={{ width: "100%", marginTop: 4 }}
              />
            </label>
            <div className="stack" style={{ gap: 8, marginTop: 12, maxHeight: 320, overflow: "auto" }}>
              {(convertQuote.lines || []).map((l) => {
                const checked = selectedLineIds.includes(l.id);
                return (
                  <label
                    key={l.id}
                    className="card pad"
                    style={{
                      cursor: "pointer",
                      borderColor: checked ? "var(--lc-accent)" : undefined,
                      opacity: checked ? 1 : 0.72
                    }}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => toggleLine(l.id)}
                    />{" "}
                    <strong>{l.description}</strong>
                    <span className="muted" style={{ marginLeft: 8 }}>
                      {l.isOptional ? "(opcional) · " : ""}cant. {l.quantity}
                    </span>
                  </label>
                );
              })}
            </div>
            {(convertQuote.lines || []).some((l) => l.isOptional && !selectedLineIds.includes(l.id)) && (
              <label className="check-label" style={{ flexDirection: "row", alignItems: "flex-start", gap: 8, marginTop: 12 }}>
                <input type="checkbox" checked={keepOptional} onChange={(e) => setKeepOptional(e.target.checked)} style={{ marginTop: 3 }} />
                <span>Dejar los opcionales sin tildar como <strong>repuestos posibles</strong>
                  <span className="muted t-small" style={{ display: "block" }}>Quedan en el pedido con su precio y sin sumar al total. En un servicio, la orden los trae para completar lo que se usó.</span>
                </span>
              </label>
            )}
            <div className="toolbar" style={{ justifyContent: "space-between", alignItems: "center", marginTop: 16 }}>
              <span className="muted t-small">
                {selectedLineIds.length} de {(convertQuote.lines || []).length} ítems seleccionados
              </span>
              <div className="row" style={{ gap: 8 }}>
                <button type="button" className="btn btn-outline" onClick={() => setConvertQuote(null)} disabled={converting}>
                  Cancelar
                </button>
                <button
                  type="button"
                  className="btn"
                  onClick={() => void confirmConvertToOrder()}
                  disabled={converting || selectedLineIds.length === 0}
                >
                  {converting ? "Generando…" : "Confirmar pedido"}
                </button>
              </div>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
