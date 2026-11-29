import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { MyNotices, NoticeSettings } from "../api/types";
import { SearchField } from "../components/ui/SearchField";

const SEVERITY_BADGE = {
  Critical: { label: "Urgente", tone: "danger" },
  Warning: { label: "Atención", tone: "warn" },
  Info: { label: "Info", tone: "info" }
} as const;

/** Tablero completo de avisos personales: filtra por categoría, severidad o texto, y permite configurar qué recibir. */
export function MyNoticesPage() {
  const [notices, setNotices] = useState<MyNotices | null>(null);
  const [settings, setSettings] = useState<NoticeSettings | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const [section, setSection] = useState<"board" | "config">("board");
  const [groupFilter, setGroupFilter] = useState<string>("all");
  const [severityFilter, setSeverityFilter] = useState<"all" | "Critical" | "Warning" | "Info">("all");
  const [search, setSearch] = useState("");
  const [limit, setLimit] = useState(25);

  const load = async () => {
    const [mine, prefs] = await Promise.all([api.getMyNotices(), api.getNoticeSettings()]);
    setNotices(mine);
    setSettings(prefs);
  };

  useEffect(() => {
    load().catch((e: Error) => setError(e.message));
  }, []);

  const save = async (body: { code?: string; enabled?: boolean; emailDigest?: boolean }) => {
    setBusy(true);
    setError(null);
    try {
      setSettings(await api.saveNoticeSetting(body));
      setNotices(await api.getMyNotices());
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      setBusy(false);
    }
  };

  const sendNow = async () => {
    setBusy(true);
    setMessage(null);
    try {
      setMessage((await api.sendMyNoticeDigestNow()).detail);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo enviar.");
    } finally {
      setBusy(false);
    }
  };

  const flatItems = useMemo(() => {
    if (!notices) return [];
    return notices.groups.flatMap((g) =>
      g.items.map((item, idx) => ({
        key: `${g.code}-${idx}`,
        groupCode: g.code,
        groupLabel: g.label,
        item
      }))
    );
  }, [notices]);

  const severityCounts = useMemo(() => {
    const c = { all: flatItems.length, Critical: 0, Warning: 0, Info: 0 };
    for (const row of flatItems) c[row.item.severity] += 1;
    return c;
  }, [flatItems]);

  const filteredItems = useMemo(() => {
    const q = search.trim().toLowerCase();
    return flatItems.filter((row) => {
      if (groupFilter !== "all" && row.groupCode !== groupFilter) return false;
      if (severityFilter !== "all" && row.item.severity !== severityFilter) return false;
      if (!q) return true;
      return (
        row.item.title.toLowerCase().includes(q) ||
        (row.item.detail || "").toLowerCase().includes(q) ||
        row.groupLabel.toLowerCase().includes(q)
      );
    });
  }, [flatItems, groupFilter, severityFilter, search]);

  return (
    <div className="page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">COMUNICACIONES · CENTRO DE AVISOS</span>
          <h1>Tablero de Avisos</h1>
          <p className="muted">Todos tus avisos del día en pantalla completa, ordenados por categoría y prioridad.</p>
        </div>
        <div className="toolbar">
          <button
            type="button"
            className={section === "board" ? "btn" : "btn btn-outline"}
            onClick={() => setSection("board")}
          >
            Avisos de hoy ({notices?.total ?? 0})
          </button>
          <button
            type="button"
            className={section === "config" ? "btn" : "btn btn-outline"}
            onClick={() => setSection("config")}
          >
            ⚙ Configurar avisos
          </button>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}
      {message && <div className="alert ok">{message}</div>}

      {section === "board" ? (
        <>
          <div className="kpi kpi-4" style={{ marginBottom: 18 }}>
            <div className="card" style={{ cursor: "pointer" }} onClick={() => setSeverityFilter("all")}>
              <span className="muted">Total de avisos</span>
              <strong>{notices ? severityCounts.all : "…"}</strong>
              <span className="ops-kpi-sub">En {notices?.groups.length ?? 0} categoría{(notices?.groups.length ?? 0) === 1 ? "" : "s"}</span>
            </div>
            <div className="card" style={{ cursor: "pointer" }} onClick={() => setSeverityFilter("Critical")}>
              <span className="muted">Urgentes</span>
              <strong>{notices ? severityCounts.Critical : "…"}</strong>
              <span className="ops-kpi-sub">Resolver hoy sin falta</span>
            </div>
            <div className="card" style={{ cursor: "pointer" }} onClick={() => setSeverityFilter("Warning")}>
              <span className="muted">Atención</span>
              <strong>{notices ? severityCounts.Warning : "…"}</strong>
              <span className="ops-kpi-sub">Seguimientos y vencimientos</span>
            </div>
            <div className="card" style={{ cursor: "pointer" }} onClick={() => setSeverityFilter("Info")}>
              <span className="muted">Informativos</span>
              <strong>{notices ? severityCounts.Info : "…"}</strong>
              <span className="ops-kpi-sub">Recordatorios próximos</span>
            </div>
          </div>

          <section className="card pad">
            <div className="section-head">
              <div>
                <h2>Pendientes de hoy</h2>
                <p className="muted">Filtrá por categoría o buscá por cliente, comprobante o detalle.</p>
              </div>
              {severityFilter !== "all" && (
                <button type="button" className="btn ghost compact" onClick={() => setSeverityFilter("all")}>
                  Quitar filtro ({SEVERITY_BADGE[severityFilter].label}) ×
                </button>
              )}
            </div>

            {notices && notices.groups.length > 0 && (
              <div className="ops-panel-controls">
                <div className="ops-filter-pills" role="tablist" aria-label="Filtrar avisos por categoría">
                  <button
                    type="button"
                    className={groupFilter === "all" ? "active" : ""}
                    onClick={() => { setGroupFilter("all"); setLimit(25); }}
                  >
                    Todos <span className="ops-pill-count">{notices.total}</span>
                  </button>
                  {notices.groups.map((g) => (
                    <button
                      type="button"
                      key={g.code}
                      className={groupFilter === g.code ? "active" : ""}
                      onClick={() => { setGroupFilter(g.code); setLimit(25); }}
                    >
                      {g.label} <span className="ops-pill-count">{g.items.length}</span>
                    </button>
                  ))}
                </div>
                <div className="ops-search-box">
                  <SearchField
                    value={search}
                    onChange={(v) => { setSearch(v); setLimit(25); }}
                    placeholder="Buscar en avisos..."
                    style={{ width: "100%" }}
                  />
                </div>
              </div>
            )}

            {!notices ? (
              <p className="muted">Cargando avisos…</p>
            ) : filteredItems.length === 0 ? (
              <p className="muted" style={{ margin: 0 }}>
                {flatItems.length === 0 ? "No tenés avisos pendientes. ¡Todo al día!" : "No hay avisos que coincidan con este filtro."}
              </p>
            ) : (
              <>
                <div className="ops-list">
                  {filteredItems.slice(0, limit).map(({ key, groupCode, groupLabel, item }) => {
                    const sev = SEVERITY_BADGE[item.severity];
                    const isOverdueInvoice =
                      groupCode === "sales.overdue-invoices" && item.link?.startsWith("/finanzas/cuenta-corriente?cuenta=");
                    return (
                      <div className="ops-row" key={key}>
                        <div className="ops-row-main">
                          <div className="ops-row-top">
                            <span className="ops-code">{groupLabel}</span>
                            {item.link ? (
                              <Link className="ops-client" to={item.link} title={item.title}>
                                {item.title}
                              </Link>
                            ) : (
                              <span className="ops-client">{item.title}</span>
                            )}
                            <span className={`badge ${sev.tone}`}>{sev.label}</span>
                          </div>
                          {item.detail && (
                            <div className="ops-row-meta">
                              <span>{item.detail}</span>
                            </div>
                          )}
                        </div>
                        <div className="ops-row-side">
                          <div className="ops-row-actions">
                            {item.link && (
                              <Link className="btn btn-outline compact" to={item.link}>
                                Abrir →
                              </Link>
                            )}
                            {isOverdueInvoice && item.link && (
                              <Link
                                className="btn compact"
                                to={`${item.link}&recordatorio=1`}
                                title="Abrir borrador de recordatorio de cobro (nunca se envía solo)"
                              >
                                ✉ Recordatorio
                              </Link>
                            )}
                          </div>
                        </div>
                      </div>
                    );
                  })}
                </div>
                {filteredItems.length > limit && (
                  <div className="ops-footer-more">
                    <span>Mostrando {Math.min(limit, filteredItems.length)} de {filteredItems.length}</span>
                    <button type="button" className="btn btn-outline compact" onClick={() => setLimit((n) => n + 25)}>
                      Ver más
                    </button>
                  </div>
                )}
              </>
            )}
          </section>
        </>
      ) : (
        settings && (
          <section className="card pad stack" style={{ gap: 12 }}>
            <h3 style={{ margin: 0 }}>Qué avisos recibir</h3>
            {settings.notices.length === 0 && <p className="muted" style={{ margin: 0 }}>Tu perfil no tiene avisos disponibles.</p>}
            {settings.notices.map((n) => (
              <label key={n.code} className="check-label" style={{ flexDirection: "row", alignItems: "flex-start", gap: 10 }}>
                <input type="checkbox" checked={n.enabled} disabled={busy} onChange={(e) => void save({ code: n.code, enabled: e.target.checked })} style={{ marginTop: 3 }} />
                <span><strong>{n.label}</strong><br /><span className="muted t-small">{n.description}</span></span>
              </label>
            ))}

            <div style={{ borderTop: "1px solid var(--lc-line)", paddingTop: 12 }}>
              <label className="check-label" style={{ flexDirection: "row", alignItems: "center", gap: 10 }}>
                <input type="checkbox" checked={settings.emailDigest} disabled={busy} onChange={(e) => void save({ emailDigest: e.target.checked })} />
                Recibir un resumen por correo todos los días a las 7{settings.email ? ` (a ${settings.email})` : ""}
              </label>
              <p className="muted t-small" style={{ margin: "6px 0 0" }}>
                Un solo correo con todos tus avisos, solo los días que hay algo.
                {!settings.systemMailConfigured && " Todavía no está configurada la casilla del sistema: por ahora los avisos se ven acá y en la campanita."}
              </p>
              {settings.systemMailConfigured && (
                <button type="button" className="btn btn-outline compact" style={{ marginTop: 8 }} disabled={busy} onClick={() => void sendNow()}>
                  Enviarme el resumen ahora
                </button>
              )}
            </div>
          </section>
        )
      )}
    </div>
  );
}
