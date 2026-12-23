import type { ChangeEntry } from "../../api/types";
import { actionLabel, entityLabel, fieldLabel, isTechnical, originLabel, valueText } from "./historyLabels";

const when = (iso: string) =>
  new Date(iso).toLocaleString("es-AR", { timeZone: "America/Argentina/Buenos_Aires", dateStyle: "short", timeStyle: "short" });

/** Cambios de un documento o del sistema, del más nuevo al más viejo. */
export function ChangeList({ items }: { items: ChangeEntry[] }) {
  return (
    <div className="table-wrap">
      <table>
        <thead><tr><th>Cuándo</th><th>Quién</th><th>Qué hizo</th><th>Detalle</th></tr></thead>
        <tbody>
          {items.map((item) => {
            const changes = item.changes.filter((c) => !isTechnical(c));
            return (
              <tr key={item.id} style={{ verticalAlign: "top" }}>
                <td style={{ whiteSpace: "nowrap" }}>{when(item.atUtc)}</td>
                <td>
                  {item.userName ?? "Sistema"}
                  <div className="muted t-small">{originLabel(item.origin)}</div>
                </td>
                <td>
                  <span className={item.action === "D" ? "badge danger" : "badge"}>{actionLabel(item.action)}</span>
                  <div>{entityLabel(item.entity)}</div>
                  {item.label && <strong>{item.label}</strong>}
                </td>
                <td>
                  {item.reason && <div><strong>Motivo:</strong> {item.reason}</div>}
                  {changes.length === 0 ? (
                    !item.reason && <span className="muted">—</span>
                  ) : item.action === "D" ? (
                    <details>
                      <summary>Ver lo que decía</summary>
                      {changes.map((c) => <div key={c.field} className="t-small"><span className="muted">{fieldLabel(c.field)}:</span> {valueText(c.before)}</div>)}
                    </details>
                  ) : (
                    changes.map((c) => (
                      <div key={c.field} className="t-small">
                        <span className="muted">{fieldLabel(c.field)}:</span> <s>{valueText(c.before)}</s> → <strong>{valueText(c.after)}</strong>
                      </div>
                    ))
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
