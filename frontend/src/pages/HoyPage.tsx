import { FormEvent, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import { label, type Activity, type CustomerSummary, type Lead, type Opportunity } from "../api/types";
import { SearchField } from "../components/ui/SearchField";
import { CrmReviewCard } from "../components/crm/CrmReviewCard";

function startOfLocalDay(d = new Date()) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate());
}

function endOfLocalDay(d = new Date()) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate(), 23, 59, 59, 999);
}

function todayInputValue() {
  const now = new Date();
  const offset = now.getTimezoneOffset();
  return new Date(now.getTime() - offset * 60_000).toISOString().slice(0, 16);
}

function formatWhen(iso?: string | null) {
  if (!iso) return "—";
  return new Date(iso).toLocaleString("es-AR", {
    day: "2-digit",
    month: "short",
    hour: "2-digit",
    minute: "2-digit"
  });
}

function money(amount?: number | null, currency?: string | null) {
  if (amount == null || amount <= 0) return null;
  const curr = !currency || currency === "ARS" ? "$" : currency.startsWith("USD") ? "USD" : currency;
  return `${curr} ${amount.toLocaleString("es-AR", { maximumFractionDigits: 0 })}`;
}

type AttentionTab = "overdue" | "noAction" | "rotting" | "pastClose";
type RightCrmTab = "agenda" | "review" | "leads";

export function HoyPage() {
  const [customers, setCustomers] = useState<CustomerSummary[]>([]);
  const [leads, setLeads] = useState<Lead[]>([]);
  const [opportunities, setOpportunities] = useState<Opportunity[]>([]);
  const [followUps, setFollowUps] = useState<Activity[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [scheduleFor, setScheduleFor] = useState<Opportunity | null>(null);
  const [activityType, setActivityType] = useState("Call");
  const [activityDescription, setActivityDescription] = useState("");
  const [dueAt, setDueAt] = useState(todayInputValue);
  const [saving, setSaving] = useState(false);

  const [attentionTab, setAttentionTab] = useState<AttentionTab>("overdue");
  const [rightTab, setRightTab] = useState<RightCrmTab>("agenda");
  const [toQuoteSearch, setToQuoteSearch] = useState("");
  const [toQuoteLimit, setToQuoteLimit] = useState(8);

  const load = () => {
    Promise.all([api.listAllCustomers(""), api.listLeads(), api.listOpportunities(), api.listFollowUps()])
      .then(([allCustomers, openLeads, openOpportunities, activities]) => {
        setCustomers(allCustomers || []);
        setLeads(openLeads || []);
        setOpportunities(openOpportunities || []);
        setFollowUps(activities || []);
      })
      .catch((e: Error) => setError(e.message));
  };

  useEffect(() => { load(); }, []);

  const buckets = useMemo(() => {
    const todayStart = startOfLocalDay().getTime();
    const todayEnd = endOfLocalDay().getTime();
    const overdue: Activity[] = [];
    const today: Activity[] = [];
    const upcoming: Activity[] = [];

    for (const activity of followUps) {
      if (!activity.nextFollowUpOn) continue;
      const at = new Date(activity.nextFollowUpOn).getTime();
      if (at < todayStart) overdue.push(activity);
      else if (at <= todayEnd) today.push(activity);
      else upcoming.push(activity);
    }

    const activeOpportunities = opportunities.filter((opportunity) => !["Won", "Lost"].includes(opportunity.stage));
    const toQuote = activeOpportunities.filter((opportunity) => opportunity.stage === "Lead" || opportunity.stage === "Qualified");
    const withoutNextAction = activeOpportunities.filter((opportunity) => opportunity.activityBadgeStatus === "Gray");
    const rotting = activeOpportunities.filter((opportunity) => opportunity.isRotting);
    const pastCloseDate = activeOpportunities.filter((opportunity) =>
      opportunity.expectedCloseDate && new Date(opportunity.expectedCloseDate).getTime() < todayStart
    );
    const autoAddedCustomers = customers.filter((c) => c.addedAutomatically);

    return { overdue, today, upcoming, toQuote, withoutNextAction, rotting, pastCloseDate, autoAddedCustomers };
  }, [followUps, opportunities, customers]);

  useEffect(() => {
    if (buckets.overdue.length === 0) {
      if (buckets.withoutNextAction.length > 0) setAttentionTab("noAction");
      else if (buckets.rotting.length > 0) setAttentionTab("rotting");
      else if (buckets.pastCloseDate.length > 0) setAttentionTab("pastClose");
    }
  }, [buckets.overdue.length, buckets.withoutNextAction.length, buckets.rotting.length, buckets.pastCloseDate.length]);

  const linkFor = (activity: Activity) => {
    if (activity.opportunityId) return `/oportunidades/${activity.opportunityId}`;
    if (activity.customerId) return `/clientes/${activity.customerId}?returnUrl=/crm`;
    if (activity.leadId) return "/prospectos";
    return null;
  };

  const openSchedule = (opportunity: Opportunity) => {
    setScheduleFor(opportunity);
    setActivityType("Call");
    setActivityDescription(`Seguimiento: ${opportunity.title}`);
    setDueAt(todayInputValue());
  };

  const scheduleFollowUp = async (event: FormEvent) => {
    event.preventDefault();
    if (!scheduleFor) return;
    setSaving(true);
    setError(null);
    try {
      await api.logActivity({
        type: activityType,
        description: activityDescription.trim(),
        opportunityId: scheduleFor.id,
        customerId: scheduleFor.customerId ?? null,
        nextFollowUpOn: new Date(dueAt).toISOString(),
        dueDate: new Date(dueAt).toISOString()
      });
      setScheduleFor(null);
      load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo programar el seguimiento.");
    } finally {
      setSaving(false);
    }
  };

  const filteredToQuote = useMemo(() => {
    const q = toQuoteSearch.trim().toLowerCase();
    if (!q) return buckets.toQuote;
    return buckets.toQuote.filter(
      (opp) =>
        opp.title.toLowerCase().includes(q) ||
        (opp.customerName || "").toLowerCase().includes(q) ||
        (opp.ownerName || "").toLowerCase().includes(q)
    );
  }, [buckets.toQuote, toQuoteSearch]);

  return (
    <div className="page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">CRM · CENTRO DE CONTROL</span>
          <h1>Tablero de CRM</h1>
          <p className="muted">Para cotizar, seguimientos vencidos, oportunidades sin próximo paso y clientes a revisar.</p>
        </div>
        <div className="toolbar">
          <Link className="btn btn-outline" to="/prospectos">+ Prospecto</Link>
          <Link className="btn btn-outline" to="/oportunidades">Oportunidades</Link>
          <Link className="btn" to="/clientes/nuevo?returnUrl=/crm">+ Empresa</Link>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}

      <div className="kpi kpi-4" style={{ marginBottom: 18 }}>
        <Link className="card" to="/oportunidades" style={{ textDecoration: "none", color: "inherit" }}>
          <span className="muted">Para cotizar</span>
          <strong>{buckets.toQuote.length}</strong>
          <span className="ops-kpi-sub">Oportunidades en etapa inicial</span>
        </Link>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setAttentionTab("overdue")}>
          <span className="muted">Seguimientos vencidos</span>
          <strong>{buckets.overdue.length}</strong>
          <span className="ops-kpi-sub">{buckets.today.length} para hoy</span>
        </div>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setAttentionTab("noAction")}>
          <span className="muted">Sin próxima acción</span>
          <strong>{buckets.withoutNextAction.length}</strong>
          <span className="ops-kpi-sub">{buckets.rotting.length} fría{buckets.rotting.length === 1 ? "" : "s"}</span>
        </div>
        <div className="card" style={{ cursor: "pointer" }} onClick={() => setRightTab(buckets.autoAddedCustomers.length > 0 ? "review" : "leads")}>
          <span className="muted">Clientes a revisar</span>
          <strong>{buckets.autoAddedCustomers.length}</strong>
          <span className="ops-kpi-sub">{leads.length} prospecto{leads.length === 1 ? "" : "s"} abierto{leads.length === 1 ? "" : "s"}</span>
        </div>
      </div>

      {scheduleFor && (
        <form className="card pad" style={{ marginBottom: 18 }} onSubmit={scheduleFollowUp}>
          <div className="page-head" style={{ marginBottom: 14 }}>
            <div>
              <h3 style={{ margin: 0 }}>Programar próximo paso</h3>
              <div className="muted">{scheduleFor.title} · {scheduleFor.customerName ?? "Sin empresa asociada"}</div>
            </div>
            <button type="button" className="btn ghost" onClick={() => setScheduleFor(null)}>Cancelar</button>
          </div>
          <div className="grid-3">
            <label>Tipo<select value={activityType} onChange={(event) => setActivityType(event.target.value)}><option value="Call">Llamada</option><option value="Meeting">Reunión</option><option value="Visit">Visita</option><option value="WhatsApp">WhatsApp</option></select></label>
            <label>Fecha y hora<input type="datetime-local" value={dueAt} onChange={(event) => setDueAt(event.target.value)} required /></label>
            <label>Acción a realizar<input value={activityDescription} onChange={(event) => setActivityDescription(event.target.value)} required /></label>
          </div>
          <div className="row" style={{ justifyContent: "flex-end", marginTop: 14 }}>
            <button className="btn" disabled={saving}>{saving ? "Programando…" : "Programar seguimiento"}</button>
          </div>
        </form>
      )}

      <CrmReviewCard onChanged={() => void load()} />

      {buckets.toQuote.length > 0 && (
        <section className="card pad" style={{ marginBottom: 18 }}>
          <div className="section-head">
            <div>
              <h2>Para cotizar ({buckets.toQuote.length})</h2>
              <p className="muted">Oportunidades listas para armar presupuesto o agendar seguimiento.</p>
            </div>
            <Link className="btn btn-outline compact" to="/oportunidades">Ver embudo →</Link>
          </div>
          <div className="ops-panel-controls">
            <div className="ops-search-box" style={{ flex: "0 1 320px" }}>
              <SearchField
                value={toQuoteSearch}
                onChange={(v) => { setToQuoteSearch(v); setToQuoteLimit(8); }}
                placeholder="Buscar oportunidad o cliente..."
                style={{ width: "100%" }}
              />
            </div>
          </div>
          <div className="ops-list">
            {filteredToQuote.slice(0, toQuoteLimit).map((opp) => {
              const amount = money(opp.amount, opp.currency);
              return (
                <div className="ops-row" key={opp.id}>
                  <div className="ops-row-main">
                    <div className="ops-row-top">
                      <Link className="ops-client" to={`/oportunidades/${opp.id}`} title={opp.title}>
                        {opp.title}
                      </Link>
                      <span className="badge info">{label(opp.stage)}</span>
                    </div>
                    <div className="ops-row-meta">
                      <span>{opp.customerName ?? "Sin empresa vinculada"}</span>
                      {opp.ownerName && <span>· {opp.ownerName}</span>}
                    </div>
                  </div>
                  <div className="ops-row-side">
                    {amount && <span className="ops-amount">{amount}</span>}
                    <div className="ops-row-actions">
                      <Link className="btn btn-outline compact" to={`/oportunidades/${opp.id}`}>Ver</Link>
                      {opp.customerId && (
                        <Link className="btn compact" to={`/presupuestos/nuevo?opportunityId=${opp.id}`}>
                          Cotizar →
                        </Link>
                      )}
                      <button type="button" className="btn ghost compact" onClick={() => openSchedule(opp)}>
                        + Seguimiento
                      </button>
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
          {filteredToQuote.length > toQuoteLimit && (
            <div className="ops-footer-more">
              <span>Mostrando {Math.min(toQuoteLimit, filteredToQuote.length)} de {filteredToQuote.length}</span>
              <button type="button" className="btn btn-outline compact" onClick={() => setToQuoteLimit((n) => n + 10)}>
                Ver más
              </button>
            </div>
          )}
        </section>
      )}

      <div className="ops-dashboard-grid">
        <section className="card pad">
          <div className="section-head">
            <div>
              <h2>Requiere atención</h2>
              <p className="muted">Seguimientos vencidos y oportunidades que necesitan próximo paso.</p>
            </div>
            <Link className="btn btn-outline compact" to="/oportunidades">Embudo →</Link>
          </div>

          <div className="ops-panel-controls">
            <div className="ops-filter-pills" role="tablist" aria-label="Filtrar pendientes CRM">
              <button type="button" className={attentionTab === "overdue" ? "active" : ""} onClick={() => setAttentionTab("overdue")}>
                Vencidos <span className="ops-pill-count">{buckets.overdue.length}</span>
              </button>
              <button type="button" className={attentionTab === "noAction" ? "active" : ""} onClick={() => setAttentionTab("noAction")}>
                Sin acción <span className="ops-pill-count">{buckets.withoutNextAction.length}</span>
              </button>
              <button type="button" className={attentionTab === "rotting" ? "active" : ""} onClick={() => setAttentionTab("rotting")}>
                Frías <span className="ops-pill-count">{buckets.rotting.length}</span>
              </button>
              <button type="button" className={attentionTab === "pastClose" ? "active" : ""} onClick={() => setAttentionTab("pastClose")}>
                Cierre vencido <span className="ops-pill-count">{buckets.pastCloseDate.length}</span>
              </button>
            </div>
          </div>

          {attentionTab === "overdue" ? (
            buckets.overdue.length === 0 ? (
              <p className="muted">No hay seguimientos vencidos. ¡Al día!</p>
            ) : (
              <div className="ops-list">
                {buckets.overdue.slice(0, 12).map((act) => {
                  const href = linkFor(act);
                  return (
                    <div className="ops-row" key={act.id}>
                      <div className="ops-row-main">
                        <div className="ops-row-top">
                          <span className="ops-code">{label(act.type)}</span>
                          {href ? (
                            <Link className="ops-client" to={href} title={act.description}>{act.description}</Link>
                          ) : (
                            <span className="ops-client">{act.description}</span>
                          )}
                          <span className="badge danger">Vencido</span>
                        </div>
                        <div className="ops-row-meta">
                          <span>Programado: {formatWhen(act.nextFollowUpOn)}</span>
                        </div>
                      </div>
                      {href && (
                        <div className="ops-row-side">
                          <div className="ops-row-actions">
                            <Link className="btn btn-outline compact" to={href}>Abrir</Link>
                          </div>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            )
          ) : (
            (() => {
              const items =
                attentionTab === "noAction" ? buckets.withoutNextAction
                : attentionTab === "rotting" ? buckets.rotting
                : buckets.pastCloseDate;
              const badgeLabel =
                attentionTab === "noAction" ? "Sin acción"
                : attentionTab === "rotting" ? "Fría"
                : "Cierre vencido";
              const tone = attentionTab === "noAction" ? "info" : "warn";
              if (items.length === 0) return <p className="muted">No hay oportunidades en esta categoría.</p>;
              return (
                <div className="ops-list">
                  {items.slice(0, 12).map((opp) => {
                    const amount = money(opp.amount, opp.currency);
                    return (
                      <div className="ops-row" key={opp.id}>
                        <div className="ops-row-main">
                          <div className="ops-row-top">
                            <Link className="ops-client" to={`/oportunidades/${opp.id}`} title={opp.title}>
                              {opp.title}
                            </Link>
                            <span className={`badge ${tone}`}>{badgeLabel}</span>
                          </div>
                          <div className="ops-row-meta">
                            <span>{opp.customerName ?? "Sin empresa"}</span>
                            <span>· {label(opp.stage)}</span>
                          </div>
                        </div>
                        <div className="ops-row-side">
                          {amount && <span className="ops-amount">{amount}</span>}
                          <div className="ops-row-actions">
                            <Link className="btn btn-outline compact" to={`/oportunidades/${opp.id}`}>Ver</Link>
                            <button type="button" className="btn ghost compact" onClick={() => openSchedule(opp)}>
                              + Paso
                            </button>
                          </div>
                        </div>
                      </div>
                    );
                  })}
                </div>
              );
            })()
          )}
        </section>

        <section className="card pad">
          <div className="section-head">
            <div>
              <h2>Agenda y cartera</h2>
              <p className="muted">Actividades del día, clientes cargados automáticamente y prospectos abiertos.</p>
            </div>
            <Link className="btn btn-outline compact" to="/directorio">Directorio →</Link>
          </div>

          <div className="ops-panel-controls">
            <div className="ops-filter-pills" role="tablist" aria-label="Agenda y cartera">
              <button type="button" className={rightTab === "agenda" ? "active" : ""} onClick={() => setRightTab("agenda")}>
                Agenda <span className="ops-pill-count">{buckets.today.length + buckets.upcoming.length}</span>
              </button>
              <button type="button" className={rightTab === "review" ? "active" : ""} onClick={() => setRightTab("review")}>
                A revisar <span className="ops-pill-count">{buckets.autoAddedCustomers.length}</span>
              </button>
              <button type="button" className={rightTab === "leads" ? "active" : ""} onClick={() => setRightTab("leads")}>
                Prospectos <span className="ops-pill-count">{leads.length}</span>
              </button>
            </div>
          </div>

          {rightTab === "agenda" && (
            buckets.today.length === 0 && buckets.upcoming.length === 0 ? (
              <p className="muted">No hay actividades planificadas para hoy ni próximos días.</p>
            ) : (
              <div className="ops-list">
                {buckets.today.map((act) => {
                  const href = linkFor(act);
                  return (
                    <div className="ops-row" key={act.id}>
                      <div className="ops-row-main">
                        <div className="ops-row-top">
                          <span className="ops-code">{label(act.type)}</span>
                          {href ? <Link className="ops-client" to={href}>{act.description}</Link> : <span className="ops-client">{act.description}</span>}
                          <span className="badge ok">Hoy</span>
                        </div>
                        <div className="ops-row-meta"><span>{formatWhen(act.nextFollowUpOn)}</span></div>
                      </div>
                      {href && <div className="ops-row-side"><Link className="btn btn-outline compact" to={href}>Abrir</Link></div>}
                    </div>
                  );
                })}
                {buckets.upcoming.slice(0, 8).map((act) => {
                  const href = linkFor(act);
                  return (
                    <div className="ops-row" key={act.id}>
                      <div className="ops-row-main">
                        <div className="ops-row-top">
                          <span className="ops-code">{label(act.type)}</span>
                          {href ? <Link className="ops-client" to={href}>{act.description}</Link> : <span className="ops-client">{act.description}</span>}
                        </div>
                        <div className="ops-row-meta"><span>{formatWhen(act.nextFollowUpOn)}</span></div>
                      </div>
                      {href && <div className="ops-row-side"><Link className="btn ghost compact" to={href}>Abrir</Link></div>}
                    </div>
                  );
                })}
              </div>
            )
          )}

          {rightTab === "review" && (
            buckets.autoAddedCustomers.length === 0 ? (
              <p className="muted">No hay clientes pendientes de revisión fiscal. ¡Todo al día!</p>
            ) : (
              <div className="ops-list">
                {buckets.autoAddedCustomers.slice(0, 12).map((c) => (
                  <div className="ops-row" key={c.id}>
                    <div className="ops-row-main">
                      <div className="ops-row-top">
                        <Link className="ops-client" to={`/clientes/${c.id}?returnUrl=/crm`} title={c.tradeName || c.legalName}>
                          {c.tradeName || c.legalName}
                        </Link>
                        <span className="badge warn">A revisar</span>
                      </div>
                      <div className="ops-row-meta">
                        <span>CUIT {c.documentNumber}</span>
                        <span>· {label(c.taxCondition)}</span>
                      </div>
                    </div>
                    <div className="ops-row-side">
                      <Link className="btn btn-outline compact" to={`/clientes/${c.id}?returnUrl=/crm`}>Revisar</Link>
                    </div>
                  </div>
                ))}
              </div>
            )
          )}

          {rightTab === "leads" && (
            leads.length === 0 ? (
              <p className="muted">No hay prospectos abiertos.</p>
            ) : (
              <div className="ops-list">
                {leads.slice(0, 12).map((lead) => (
                  <div className="ops-row" key={lead.id}>
                    <div className="ops-row-main">
                      <div className="ops-row-top">
                        <Link className="ops-client" to="/prospectos" title={lead.name || lead.companyName}>
                          {lead.name || lead.companyName}
                        </Link>
                        <span className="badge info">{label(lead.source)}</span>
                      </div>
                      <div className="ops-row-meta">
                        <span>{lead.contactName || "Sin contacto"}</span>
                        {lead.email && <span>· {lead.email}</span>}
                      </div>
                    </div>
                    <div className="ops-row-side">
                      <Link className="btn btn-outline compact" to="/prospectos">Calificar</Link>
                    </div>
                  </div>
                ))}
              </div>
            )
          )}
        </section>
      </div>
    </div>
  );
}
