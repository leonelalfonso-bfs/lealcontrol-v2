import { useEffect, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { api } from "../api/client";
import type { PeopleSuggestion, Person } from "../api/types";
import { HrTabs } from "../components/hr/HrTabs";
import { SearchField } from "../components/ui/SearchField";
import { useCan } from "../context/PermissionsContext";
import { useDebouncedValue } from "../lib/useDebouncedValue";

const STATUS: Record<string, string> = { Active: "Vigente", Leave: "Licencia", Terminated: "Baja" };

function fileOf(p: Person) {
  if (p.employee) return { text: `Legajo ${p.employee.fileNumber} · ${STATUS[p.employee.status] ?? p.employee.status}`, id: p.employee.id };
  const last = p.pastEmployments[0];
  return last ? { text: `Ex colaborador (legajo ${last.fileNumber})`, id: last.id } : null;
}

function PersonLine({ person }: { person: Person }) {
  const file = fileOf(person);
  return (
    <div>
      <strong>{person.displayName || "(sin nombre)"}</strong>
      <div className="muted t-small">
        {[person.cuil && `CUIL ${person.cuil}`, person.email, person.user ? `usuario ${person.user.username || person.user.email}` : "sin usuario", file?.text ?? "sin legajo"]
          .filter(Boolean).join(" · ")}
      </div>
    </div>
  );
}

/**
 * Personas: la ficha central. Cada persona puede tener usuario (acceso al sistema), legajo (RRHH), las dos cosas o
 * ninguna, y es la misma en todos los módulos. "Ordenar personas" junta las que quedaron repetidas.
 */
export function PeoplePage() {
  const { pathname } = useLocation();
  const inHr = pathname.startsWith("/rrhh");
  const canMerge = useCan("administration", "Admin");
  const canCreateFile = useCan("hr", "Edit");
  const canGiveAccess = useCan("administration", "Admin");
  const [people, setPeople] = useState<Person[]>([]);
  const [suggestions, setSuggestions] = useState<PeopleSuggestion[]>([]);
  const [search, setSearch] = useState("");
  const debounced = useDebouncedValue(search);
  const [selected, setSelected] = useState<Person | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    try {
      const [list, pairs] = await Promise.all([api.listPeople(debounced), api.peopleSuggestions()]);
      setPeople(list);
      setSuggestions(pairs);
      setSelected((current) => (current ? list.find((p) => p.id === current.id) ?? null : null));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron cargar las personas.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => { void load(); }, [debounced]);

  const merge = async (pair: PeopleSuggestion) => {
    const keep = pair.a;
    const remove = pair.b;
    if (!window.confirm(
      `¿${keep.displayName} y ${remove.displayName} son la misma persona?\n\n` +
      `Quedan en una sola ficha, con los datos de ${keep.displayName}` +
      `${remove.user ? `, y el usuario ${remove.user.username || remove.user.email} pasa a ser suyo` : ""}` +
      `${fileOf(remove) ? `, y el ${fileOf(remove)!.text.toLowerCase()} pasa a ser suyo` : ""}.\n\nNo se deshace fácilmente.`)) return;
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await api.mergePeople(keep.id, remove.id);
      setMessage(`Listo: ${keep.displayName} quedó como una sola persona.`);
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron unir.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Personas</h1>
          <p className="muted">
            Cada persona es una sola en todo el sistema: puede tener usuario para entrar, legajo en RRHH, las dos cosas o ninguna.
          </p>
        </div>
        <Link className="btn btn-outline" to={inHr ? "/rrhh/ayuda#legajo" : "/configuracion/ayuda#usuarios"}>💡 Ayuda</Link>
      </div>
      {inHr && <HrTabs />}

      {error && <div className="alert">{error}</div>}
      {message && <div className="alert ok">{message}</div>}

      {suggestions.length > 0 && (
        <div className="card pad stack" style={{ gap: 10, marginBottom: 16 }}>
          <div>
            <h3 style={{ margin: 0 }}>Ordenar personas ({suggestions.length})</h3>
            <p className="muted t-small" style={{ margin: "4px 0 0" }}>
              Parecen la misma persona cargada dos veces. Si lo son, unilas: queda una sola ficha con su usuario y su legajo.
              {!canMerge && " Unirlas lo hace quien administra los usuarios."}
            </p>
          </div>
          {suggestions.map((pair) => (
            <div key={`${pair.a.id}-${pair.b.id}`} className="row" style={{ gap: 12, alignItems: "center", flexWrap: "wrap", borderTop: "1px solid var(--lc-line)", paddingTop: 10 }}>
              <div style={{ flex: "1 1 260px" }}><PersonLine person={pair.a} /></div>
              <span className="badge">{pair.reason}</span>
              <div style={{ flex: "1 1 260px" }}><PersonLine person={pair.b} /></div>
              {canMerge && (
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void merge(pair)}>Son la misma persona</button>
              )}
            </div>
          ))}
        </div>
      )}

      <div className="card pad" style={{ marginBottom: 16 }}>
        <SearchField value={search} onChange={setSearch} placeholder="Buscar por nombre, mail, DNI o CUIL" style={{ maxWidth: 520 }} />
      </div>

      <div style={{ display: "grid", gridTemplateColumns: selected ? "minmax(0, 1.4fr) minmax(300px, 1fr)" : "1fr", gap: 16, alignItems: "start" }}>
        <div className="card table-wrap">
          <table>
            <thead><tr><th>Persona</th><th>Acceso al sistema</th><th>Legajo</th></tr></thead>
            <tbody>
              {loading ? (
                <tr><td colSpan={3} className="muted">Cargando…</td></tr>
              ) : people.length === 0 ? (
                <tr><td colSpan={3} className="muted">No hay personas con ese dato.</td></tr>
              ) : people.map((p) => {
                const file = fileOf(p);
                return (
                  <tr key={p.id} onClick={() => setSelected(p)} style={{ cursor: "pointer", background: selected?.id === p.id ? "var(--lc-line)" : undefined }}>
                    <td><strong>{p.displayName || "(sin nombre)"}</strong>{p.cuil && <div className="muted t-small">CUIL {p.cuil}</div>}</td>
                    <td>
                      {p.user
                        ? <><span className={`badge ${p.user.isActive ? "ok" : "off"}`}>{p.user.isActive ? "Activo" : "Inactivo"}</span> <span className="t-small">{p.user.username || p.user.email}</span></>
                        : <span className="muted t-small">Sin acceso</span>}
                    </td>
                    <td>{file ? <span className="t-small">{file.text}</span> : <span className="muted t-small">Sin legajo</span>}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        {selected && (
          <div className="card pad stack" style={{ gap: 14 }}>
            <div className="row" style={{ justifyContent: "space-between", alignItems: "baseline" }}>
              <h3 style={{ margin: 0 }}>{selected.displayName || "(sin nombre)"}</h3>
              <button type="button" className="btn btn-outline compact" onClick={() => setSelected(null)}>Cerrar</button>
            </div>
            <div className="t-small stack" style={{ gap: 4 }}>
              <div><span className="muted">DNI:</span> {selected.documentNumber || "—"} · <span className="muted">CUIL:</span> {selected.cuil || "—"}</div>
              <div><span className="muted">Mail:</span> {selected.email || "—"} · <span className="muted">Teléfono:</span> {selected.phone || "—"}</div>
              <div className="muted">
                {selected.employee || selected.pastEmployments.length > 0
                  ? "Los datos personales se corrigen en su legajo de RRHH."
                  : "No tiene legajo: el nombre se corrige desde su usuario."}
              </div>
            </div>

            <div className="stack" style={{ gap: 6 }}>
              <strong>Acceso al sistema</strong>
              {selected.user ? (
                <div className="t-small">
                  {selected.user.username || selected.user.email} · {selected.user.isActive ? "activo" : "inactivo"}
                  {selected.user.lastLoginUtc && <> · último ingreso {new Date(selected.user.lastLoginUtc).toLocaleString("es-AR")}</>}
                  {canGiveAccess && <> · <Link to={`/configuracion/usuarios?usuario=${selected.user.id}`}>Ver permisos</Link></>}
                </div>
              ) : (
                <div className="row" style={{ gap: 10, alignItems: "center" }}>
                  <span className="muted t-small">No entra al sistema.</span>
                  {canGiveAccess && <Link className="btn btn-outline compact" to={`/configuracion/usuarios?persona=${selected.id}`}>Darle acceso</Link>}
                </div>
              )}
            </div>

            <div className="stack" style={{ gap: 6 }}>
              <strong>Legajo</strong>
              {selected.employee ? (
                <div className="t-small">
                  <Link to={`/rrhh/empleados/${selected.employee.id}`}>Legajo {selected.employee.fileNumber}</Link>
                  {" · "}{selected.employee.jobTitle || "puesto sin definir"} · {STATUS[selected.employee.status] ?? selected.employee.status}
                  {" · "}ingreso {new Date(selected.employee.hireDate).toLocaleDateString("es-AR")}
                </div>
              ) : (
                <div className="row" style={{ gap: 10, alignItems: "center" }}>
                  <span className="muted t-small">No tiene legajo vigente.</span>
                  {canCreateFile && <Link className="btn btn-outline compact" to={`/rrhh/empleados/nuevo?personId=${selected.id}`}>Cargar legajo</Link>}
                </div>
              )}
              {selected.pastEmployments.map((job) => (
                <div key={job.id} className="t-small muted">
                  <Link to={`/rrhh/empleados/${job.id}`}>Legajo {job.fileNumber}</Link>
                  {" · "}{new Date(job.hireDate).toLocaleDateString("es-AR")}
                  {job.terminationDate && <> al {new Date(job.terminationDate).toLocaleDateString("es-AR")}</>} (baja)
                </div>
              ))}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
