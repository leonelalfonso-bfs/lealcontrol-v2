import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";
import type { CrmReviewItem } from "../../api/types";
import { useCan } from "../../context/PermissionsContext";
import { MergeCustomersModal } from "./MergeCustomersModal";

const KIND: Record<string, string> = {
  "lead-is-customer": "Prospecto que ya era cliente",
  "lead-duplicate": "Prospectos repetidos",
  "opportunity-duplicate": "Oportunidades repetidas",
  "customer-duplicate": "Clientes que parecen duplicados",
  "opportunity-dead": "Sin movimiento",
};

/**
 * Revisión del CRM (cada noche): lo que arregló sola, con "Deshacer", y lo que propone para aprobar.
 * Aprobar, descartar, deshacer y "Revisar ahora" piden nivel Administrar en Ventas.
 */
export function CrmReviewCard({ onChanged }: { onChanged?: () => void }) {
  const canAdmin = useCan("sales", "Admin");
  const [items, setItems] = useState<CrmReviewItem[] | null>(null);
  const [lastRun, setLastRun] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [showApplied, setShowApplied] = useState(false);
  const [merge, setMerge] = useState<[string, string] | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const load = () => api.getCrmReview()
    .then((r) => { setItems(r.items); setLastRun(r.lastRunAtUtc ?? null); })
    .catch(() => setItems([]));
  useEffect(() => { void load(); }, []);

  const act = async (id: string, action: "approve" | "dismiss" | "undo") => {
    setBusy(id);
    setError(null);
    try {
      await api.crmReviewAction(id, action);
      await load();
      onChanged?.();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo completar.");
    } finally {
      setBusy(null);
    }
  };

  const runNow = async () => {
    setBusy("run");
    setError(null);
    try {
      await api.runCrmReview();
      await load();
      onChanged?.();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo revisar.");
    } finally {
      setBusy(null);
    }
  };

  if (!items) return null;
  const proposed = items.filter((i) => i.status === "Proposed");
  const applied = items.filter((i) => i.status === "Applied" || i.status === "Approved");
  if (proposed.length === 0 && applied.length === 0 && !canAdmin) return null;

  const row = (i: CrmReviewItem, actions: ReactNode) => (
    <div key={i.id} className="row" style={{ justifyContent: "space-between", gap: 12, padding: "8px 0", borderTop: "1px solid var(--lc-line)" }}>
      <div style={{ minWidth: 0 }}>
        <div className="t-small muted">{KIND[i.kind] ?? i.kind}</div>
        <div className="t-strong">{i.link ? <Link to={i.link}>{i.title}</Link> : i.title}</div>
        <div className="t-small muted">{i.reason}</div>
      </div>
      {canAdmin && <div className="row" style={{ gap: 6, flexShrink: 0 }}>{actions}</div>}
    </div>
  );

  return (
    <section className="card pad" style={{ marginBottom: 18 }}>
      <div className="section-head">
        <div>
          <h2>Revisión del CRM</h2>
          <p className="muted">
            Cada noche busca prospectos que ya son clientes, repetidos y oportunidades sin movimiento.
            {lastRun && ` Última revisión: ${new Date(lastRun).toLocaleString("es-AR")}.`}
          </p>
        </div>
        {canAdmin && <button className="btn btn-outline" disabled={busy !== null} onClick={() => void runNow()}>{busy === "run" ? "Revisando…" : "Revisar ahora"}</button>}
      </div>
      {error && <div className="alert">{error}</div>}
      {notice && <div className="success-banner">{notice}</div>}
      <MergeCustomersModal ids={merge} onClose={() => setMerge(null)} onDone={(m) => { setNotice(m); void load(); onChanged?.(); }} />

      {proposed.length > 0 && (
        <>
          <h3>Para aprobar ({proposed.length})</h3>
          {proposed.map((i) => row(i, <>
            {i.kind === "customer-duplicate" ? (
              <button className="btn compact" disabled={busy !== null} onClick={() => {
                const ids = (JSON.parse(i.payloadJson ?? "{}") as { customerIds?: string[] }).customerIds;
                if (ids?.length === 2) setMerge([ids[0], ids[1]]);
              }}>Unir…</button>
            ) : (
              <button className="btn compact" disabled={busy !== null} onClick={() => void act(i.id, "approve")}>Aprobar</button>
            )}
            <button className="btn ghost compact" disabled={busy !== null} onClick={() => void act(i.id, "dismiss")}>
              {i.kind === "customer-duplicate" ? "No son el mismo" : "Descartar"}
            </button>
          </>))}
        </>
      )}

      {applied.length > 0 && (
        <>
          <button type="button" className="btn ghost compact" style={{ marginTop: 10 }} onClick={() => setShowApplied((s) => !s)}>
            {showApplied ? "Ocultar" : "Ver"} lo que hizo la revisión ({applied.length})
          </button>
          {showApplied && applied.map((i) => row(i,
            <button className="btn ghost compact" disabled={busy !== null} onClick={() => void act(i.id, "undo")}>Deshacer</button>))}
        </>
      )}

      {proposed.length === 0 && applied.length === 0 && <p className="muted t-small">Nada para revisar por ahora.</p>}
    </section>
  );
}
