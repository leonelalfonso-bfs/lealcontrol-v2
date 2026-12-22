import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../api/client";
import type { FleetMember } from "../api/types";
import { EmployeeDossier } from "../components/hr/EmployeeDossier";
import { useCan } from "../context/PermissionsContext";
import { rolesText } from "../lib/fleet";

/** Ficha de un chofer o técnico: sus roles y su legajo (las licencias se cargan ahí; Flota las lee). */
export function FleetPersonPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const canEdit = useCan("hr", "Edit");
  const [person, setPerson] = useState<FleetMember | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const load = async () => {
    if (id) setPerson(await api.getFleetPerson(id));
  };

  useEffect(() => {
    load().catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id]);

  const run = async (action: () => Promise<void>, ok: string) => {
    setBusy(true);
    setError(null);
    setMessage(null);
    try {
      await action();
      await load();
      setMessage(ok);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      setBusy(false);
    }
  };

  if (!person) return <div className="workspace-page">{error ? <div className="alert">{error}</div> : <p className="muted">Cargando…</p>}</div>;

  const setRole = (key: "isDriver" | "isCargoDriver" | "isForkliftOperator" | "isTechnician", value: boolean) =>
    void run(() => api.updateFleetPerson(person.id, {
      employeeId: person.employeeId, isDriver: person.isDriver, isCargoDriver: person.isCargoDriver,
      isForkliftOperator: person.isForkliftOperator, isTechnician: person.isTechnician, notes: person.notes ?? undefined, [key]: value
    }), "Roles actualizados.");

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <span className="eyebrow">RRHH · CHOFERES Y TÉCNICOS</span>
          <h1>{person.fullName}</h1>
          <p className="muted">{[person.jobTitle, person.fileNumber && `legajo ${person.fileNumber}`, person.documentNumber && `DNI ${person.documentNumber}`, rolesText(person)].filter(Boolean).join(" · ")}</p>
        </div>
        <div className="toolbar">
          <Link to="/rrhh/choferes-tecnicos" className="btn btn-outline">← Choferes y técnicos</Link>
        </div>
      </div>

      {!person.employeeActive && <div className="alert">Este empleado no está activo en RRHH: no se controlan sus vencimientos.</div>}
      {error && <div className="alert">{error}</div>}
      {message && <div className="alert ok">{message}</div>}

      <section className="card pad" style={{ marginBottom: 20 }}>
        <h3>Roles</h3>
        <div className="row" style={{ gap: 16, flexWrap: "wrap" }}>
          {([
            ["isDriver", "Chofer"],
            ["isCargoDriver", "Chofer de cargas (licencia profesional)"],
            ["isForkliftOperator", "Autoelevadorista"],
            ["isTechnician", "Técnico"]
          ] as const).map(([key, label]) => (
            <label key={key} className="check-label" style={{ flexDirection: "row", alignItems: "center", gap: 6 }}>
              <input type="checkbox" checked={person[key]} disabled={busy || !canEdit} onChange={(e) => setRole(key, e.target.checked)} /> {label}
            </label>
          ))}
        </div>
        <div className="row" style={{ justifyContent: "flex-end", marginTop: 12 }}>
          <button type="button" className="btn btn-outline compact" disabled={busy || !canEdit} onClick={() => {
            if (!window.confirm(`¿Sacar a ${person.fullName} de la flota? Sus licencias siguen en su legajo.`)) return;
            void api.removeFleetPerson(person.id).then(() => navigate("/rrhh/choferes-tecnicos")).catch((e: Error) => setError(e.message));
          }}>Sacar de la flota</button>
        </div>
      </section>

      {/* La clave cambia con los roles: el legajo se vuelve a calcular con lo que pide cada uno. */}
      <EmployeeDossier key={`${person.employeeId}-${rolesText(person)}`} employeeId={person.employeeId} canEdit={canEdit} />
    </div>
  );
}
