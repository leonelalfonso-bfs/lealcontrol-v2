import type { TenantUser } from "../../api/types";

/** Quién lee la casilla: el área o las personas tildadas. */
export function MailReadersField({ users, byArea, userIds, areaLabel, onChange }: {
  users: TenantUser[];
  byArea: boolean;
  userIds: string[];
  areaLabel: string;
  onChange: (byArea: boolean, userIds: string[]) => void;
}) {
  const active = users.filter((u) => u.isActive).sort((a, b) => a.fullName.localeCompare(b.fullName, "es"));
  return (
    <fieldset style={{ border: "1px solid var(--lc-line)", borderRadius: 10, padding: "10px 14px", margin: 0 }}>
      <legend className="t-small t-strong">Quién la lee</legend>
      <label className="check-label"><input type="radio" name="mail-readers" checked={byArea} onChange={() => onChange(true, userIds)} /> Según el área: {areaLabel}</label>
      <label className="check-label"><input type="radio" name="mail-readers" checked={!byArea} onChange={() => onChange(false, userIds)} /> Solo las personas que elija</label>
      {!byArea && (
        <div style={{ display: "grid", gap: 4, margin: "6px 0 0 22px" }}>
          {active.map((u) => {
            const noInbox = (u.effectiveModules?.communications ?? "None") === "None";
            return (
              <label className="check-label" key={u.id}>
                <input type="checkbox" checked={userIds.includes(u.id)}
                  onChange={(e) => onChange(false, e.target.checked ? [...userIds, u.id] : userIds.filter((x) => x !== u.id))} />
                <span>{u.fullName}{noInbox && <small className="muted"> · le falta el permiso Comunicaciones para abrir la bandeja</small>}</span>
              </label>
            );
          })}
        </div>
      )}
    </fieldset>
  );
}
