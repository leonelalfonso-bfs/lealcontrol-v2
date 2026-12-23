import { useEffect, useState } from "react";
import { api } from "../api/client";
import type { EmailDelivery } from "../api/types";

/** Envíos por mail de un documento: quién, cuándo, a quién y desde qué casilla. */
export function EmailDeliveries({ entityType, entityId, refresh, maxWidth }: { entityType: string; entityId: string; refresh?: unknown; maxWidth?: string }) {
  const [items, setItems] = useState<EmailDelivery[]>([]);
  useEffect(() => {
    let current = true;
    api.listEmailDeliveries(entityType, entityId).then((r) => { if (current) setItems(r); }).catch(() => { if (current) setItems([]); });
    return () => { current = false; };
  }, [entityType, entityId, refresh]);
  if (items.length === 0) return null;
  return (
    <section className="card pad no-print" style={{ maxWidth, margin: maxWidth ? "16px auto" : "16px 0" }}>
      <h3 style={{ margin: "0 0 8px" }}>Enviado por mail</h3>
      <ul style={{ margin: 0, paddingLeft: 18, display: "grid", gap: 4 }}>
        {items.map((d) => (
          <li key={d.id} className="t-small">
            <strong>{new Date(d.occurredAtUtc).toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" })}</strong>
            {" · "}a {d.toAddresses.split(",").join(", ")} · desde {d.fromAddress}{d.sentByName ? ` · lo mandó ${d.sentByName}` : ""}
          </li>
        ))}
      </ul>
    </section>
  );
}
