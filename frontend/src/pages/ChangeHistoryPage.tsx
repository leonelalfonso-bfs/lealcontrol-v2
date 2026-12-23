import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { ChangeEntry } from "../api/types";
import { ChangeList } from "../components/history/ChangeList";
import { ENTITIES } from "../components/history/historyLabels";
import { SearchField } from "../components/ui/SearchField";
import { useDebouncedValue } from "../lib/useDebouncedValue";

const OPTIONS = Object.entries(ENTITIES).sort((a, b) => a[1].localeCompare(b[1], "es"));

/** El día elegido es el de Argentina (UTC-3). */
const startOf = (day: string, plus = 0) => {
  if (!day) return undefined;
  return new Date(new Date(`${day}T00:00:00-03:00`).getTime() + plus * 86_400_000).toISOString();
};

/** Historial de cambios de toda la empresa: quién cargó, cambió o borró cada cosa. Nadie lo puede modificar. */
export function ChangeHistoryPage() {
  const [items, setItems] = useState<ChangeEntry[]>([]);
  const [next, setNext] = useState<number | null>(null);
  const [search, setSearch] = useState("");
  const debounced = useDebouncedValue(search);
  const [entity, setEntity] = useState("");
  const [action, setAction] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const fetchPage = (before?: number) =>
    api.changeHistory({ search: debounced, entity, action, from: startOf(from), to: startOf(to, 1), before });

  useEffect(() => {
    let current = true;
    setLoading(true);
    setError(null);
    fetchPage()
      .then((page) => { if (current) { setItems(page.items); setNext(page.next ?? null); } })
      .catch((e: unknown) => { if (current) setError(e instanceof Error ? e.message : "No se pudo cargar el historial."); })
      .finally(() => { if (current) setLoading(false); });
    return () => { current = false; };
  }, [debounced, entity, action, from, to]);

  const more = async () => {
    try {
      const page = await fetchPage(next ?? undefined);
      setItems((list) => [...list, ...page.items]);
      setNext(page.next ?? null);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar el historial.");
    }
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Historial de cambios</h1>
          <p className="muted">Quién cargó, cambió o borró cada cosa, cuándo y qué decía antes. Nadie lo puede modificar ni borrar desde el sistema.</p>
        </div>
        <Link className="btn btn-outline" to="/configuracion/ayuda#historial">💡 Ayuda</Link>
      </div>
      {error && <div className="alert">{error}</div>}
      <div className="card pad row" style={{ gap: 12, flexWrap: "wrap", alignItems: "flex-end", marginBottom: 16 }}>
        <SearchField value={search} onChange={setSearch} placeholder="Número, nombre, usuario o motivo" style={{ flex: "1 1 260px" }} />
        <label>Qué
          <select value={entity} onChange={(e) => setEntity(e.target.value)}>
            <option value="">Todo</option>
            {OPTIONS.map(([key, label]) => <option key={key} value={key}>{label}</option>)}
          </select>
        </label>
        <label>Acción
          <select value={action} onChange={(e) => setAction(e.target.value)}>
            <option value="">Todas</option>
            <option value="D">Borró</option>
            <option value="U">Cambió</option>
            <option value="I">Cargó</option>
          </select>
        </label>
        <label>Desde<input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
        <label>Hasta<input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label>
      </div>
      <div className="card pad">
        {loading ? <p className="muted">Cargando…</p> : items.length === 0 && !next ? <p className="muted">No hay cambios con esos filtros.</p> : <ChangeList items={items} />}
        {!loading && next && <button type="button" className="btn btn-outline" onClick={() => void more()}>Ver más</button>}
      </div>
    </div>
  );
}
