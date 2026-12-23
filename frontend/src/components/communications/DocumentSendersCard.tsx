import { useEffect, useState } from "react";
import { api } from "../../api/client";
import type { DocumentSender, MailAccount } from "../../api/types";

/** De qué casilla sale cada documento, lo mande quien lo mande. */
export function DocumentSendersCard({ accounts }: { accounts: MailAccount[] }) {
  const [rows, setRows] = useState<DocumentSender[]>([]);
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const load = () => api.listDocumentSenders().then(setRows).catch((e: Error) => setError(e.message));
  useEffect(() => { void load(); }, [accounts]);

  const change = async (documentType: string, mailAccountId: string) => {
    setBusy(true); setError(null); setSaved(false);
    try {
      await api.saveDocumentSenders([{ documentType, mailAccountId: mailAccountId || null }]);
      setSaved(true);
    } catch (e) { setError((e as Error).message); }
    await load();
    setBusy(false);
  };

  return (
    <section className="card pad" style={{ marginBottom: 16 }}>
      <div className="section-head"><div>
        <h2>De qué casilla sale cada documento</h2>
        <p className="muted">
          Sale de ahí lo mande quien lo mande, y la respuesta la recibe quien lee esa casilla. En el documento queda anotado quién lo mandó.
          Al enviar se puede cambiar solo por otra casilla que esa persona lea.
        </p>
      </div></div>
      {error && <div className="alert">{error}</div>}
      {saved && <div className="success-banner">Guardado.</div>}
      <div className="table-wrap"><table>
        <thead><tr><th>Documento</th><th>Sale de</th></tr></thead>
        <tbody>
          {rows.map((r) => {
            const chosen = accounts.find((a) => a.id === r.mailAccountId);
            return (
              <tr key={r.documentType}>
                <td><strong>{r.label}</strong></td>
                <td>
                  <select aria-label={`Casilla para ${r.label}`} disabled={busy} value={r.mailAccountId ?? ""} onChange={(e) => void change(r.documentType, e.target.value)}>
                    <option value="">La del área: {r.defaultUse === "Administration" ? "Administración" : "Comercial"}{!r.mailAccountId && r.current ? ` (${r.current})` : ""}</option>
                    {accounts.map((a) => <option key={a.id} value={a.id}>{a.emailAddress}</option>)}
                  </select>
                  {!r.current && <small className="muted" style={{ display: "block" }}>Todavía no hay una casilla conectada para esto: se propone el remitente principal.</small>}
                  {chosen && r.current && r.current !== chosen.emailAddress && <small className="muted" style={{ display: "block" }}>La elegida no está activa o conectada: por ahora sale de {r.current}.</small>}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table></div>
      <p className="muted t-small" style={{ marginBottom: 0 }}>Los papeles para ingresar a planta se configuran aparte, en RRHH → Ingresos a planta, y salen de rrhh@.</p>
    </section>
  );
}
