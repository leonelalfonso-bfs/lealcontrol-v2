import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import type { HrDueItem } from "../../api/types";
import { civilDate, daysText } from "../../lib/fleet";

const STATE: Record<HrDueItem["state"], { label: string; badge: string }> = {
  Vencido: { label: "Vencido", badge: "prio-high" },
  Falta: { label: "Sin cargar", badge: "prio-high" },
  SinFecha: { label: "Falta la fecha", badge: "warn" },
  SinArchivo: { label: "Falta el archivo", badge: "warn" },
  PorVencer: { label: "Por vencer", badge: "warn" }
};

/** Vencimientos de los legajos, con el mismo cuadro que Flota: de quién, qué documento, cuándo y en qué estado. */
export function HrDuePanel({ items }: { items: HrDueItem[] }) {
  const navigate = useNavigate();
  const [all, setAll] = useState(false);
  // Los que no vencen (CV, DNI…) y faltan se cuentan aparte, para que no tapen a los vencimientos.
  const dated = items.filter((i) => i.expires || i.state === "Vencido" || i.state === "PorVencer");
  const others = items.length - dated.length;
  const rows = all ? items : dated;
  const count = (...states: HrDueItem["state"][]) => dated.filter((i) => states.includes(i.state)).length;
  const expired = count("Vencido"), missing = count("Falta", "SinFecha", "SinArchivo"), dueSoon = count("PorVencer");

  return (
    <section className="card pad">
      <div className="row" style={{ justifyContent: "space-between", flexWrap: "wrap", gap: 12 }}>
        <h2 style={{ margin: 0 }}>Vencimientos</h2>
        <div className="row" style={{ gap: 8, flexWrap: "wrap" }}>
          <span className={`badge ${expired ? "prio-high" : "off"}`}>{expired} {expired === 1 ? "vencido" : "vencidos"}</span>
          <span className={`badge ${missing ? "prio-high" : "off"}`}>{missing} sin cargar</span>
          <span className={`badge ${dueSoon ? "warn" : "off"}`}>{dueSoon} por vencer</span>
        </div>
      </div>
      {rows.length === 0 ? (
        <p className="muted" style={{ margin: "10px 0 0" }}>Todo al día. No hay nada vencido, por vencer ni sin cargar.</p>
      ) : (
        <div className="table-wrap" style={{ marginTop: 12 }}>
          <table>
            <thead><tr><th>Colaborador</th><th>Documento</th><th>Fecha</th><th>Estado</th></tr></thead>
            <tbody>
              {rows.map((i) => {
                const link = `/rrhh/empleados/${i.employeeId}?tab=documents`;
                return (
                  <tr key={`${i.employeeId}-${i.name}`} style={{ cursor: "pointer" }} onClick={() => navigate(link)}>
                    <td><Link to={link} onClick={(e) => e.stopPropagation()} style={{ color: "inherit" }}><strong>{i.employeeName}</strong></Link></td>
                    <td>{i.name}</td>
                    <td>{i.expiryDate ? <>{civilDate(i.expiryDate)} <span className="muted">({daysText(i.daysRemaining)})</span></> : "—"}</td>
                    <td><span className={`badge ${STATE[i.state].badge}`}>{STATE[i.state].label}</span></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {others > 0 && (
        <button type="button" className="btn ghost compact" style={{ marginTop: 12, whiteSpace: "normal", height: "auto" }} onClick={() => setAll(!all)}>
          {all ? "Ver solo los que vencen" : `Ver también ${others === 1 ? "1 documento que falta y no vence" : `${others} documentos que faltan y no vencen`} (DNI, CV…)`}
        </button>
      )}
    </section>
  );
}
