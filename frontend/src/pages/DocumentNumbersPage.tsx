import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { DocumentNumber } from "../api/types";

/** Con qué número sigue cada documento, para continuar la numeración del sistema anterior. */
export function DocumentNumbersPage() {
  const [rows, setRows] = useState<DocumentNumber[]>([]);
  const [draft, setDraft] = useState<{ kind: string; pointOfSale: string; next: string } | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    api.documentNumbers().then(setRows).catch((e: unknown) => setError(e instanceof Error ? e.message : "No se pudo cargar la numeración."));
  }, []);

  const save = async () => {
    if (!draft) return;
    setSaving(true);
    setError(null);
    setMessage(null);
    try {
      const saved = await api.updateDocumentNumber(draft.kind, { pointOfSale: draft.pointOfSale || null, nextNumber: Number(draft.next) });
      setRows((list) => list.map((r) => (r.kind === saved.kind ? saved : r)));
      setMessage(`${saved.label}: el próximo va a ser ${saved.example}.`);
      setDraft(null);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="workspace-page">
      <div className="page-head">
        <div>
          <h1>Numeración</h1>
          <p className="muted">Con qué número sigue cada documento. Cambialo para continuar la numeración del sistema anterior.</p>
        </div>
        <Link className="btn btn-outline" to="/configuracion/ayuda#numeracion">💡 Ayuda</Link>
      </div>
      {error && <div className="alert">{error}</div>}
      {message && <div className="alert alert-success" role="status">{message}</div>}
      <div className="card pad" style={{ overflowX: "auto" }}>
        <table className="table">
          <thead><tr><th>Documento</th><th>El próximo va a ser</th><th>Último cambio</th><th /></tr></thead>
          <tbody>
            {rows.map((row) => {
              const editing = draft?.kind === row.kind ? draft : null;
              return (
                <tr key={row.kind}>
                  <td><strong>{row.label}</strong></td>
                  <td>
                    {editing ? (
                      <form id={`number-${row.kind}`} className="row" style={{ gap: 8, flexWrap: "wrap" }} onSubmit={(e) => { e.preventDefault(); void save(); }}>
                        {row.usesPointOfSale && (
                          <label>Punto de venta
                            <input inputMode="numeric" maxLength={5} required style={{ width: 90 }} value={editing.pointOfSale}
                              onChange={(e) => setDraft({ ...editing, pointOfSale: e.target.value.replace(/\D/g, "") })} />
                          </label>
                        )}
                        <label>Próximo número
                          <input inputMode="numeric" maxLength={8} required autoFocus style={{ width: 130 }} value={editing.next}
                            onChange={(e) => setDraft({ ...editing, next: e.target.value.replace(/\D/g, "") })} />
                        </label>
                      </form>
                    ) : row.example}
                  </td>
                  <td className="muted">{row.changedAtUtc ? `${row.changedBy}, ${new Date(row.changedAtUtc).toLocaleDateString("es-AR")}` : "—"}</td>
                  <td style={{ textAlign: "right", whiteSpace: "nowrap" }}>
                    {editing ? (
                      <>
                        <button type="button" className="btn btn-outline btn-sm" disabled={saving} onClick={() => setDraft(null)}>Cancelar</button>{" "}
                        <button type="submit" form={`number-${row.kind}`} className="btn btn-sm" disabled={saving}>{saving ? "Guardando…" : "Guardar"}</button>
                      </>
                    ) : (
                      <button type="button" className="btn btn-outline btn-sm" disabled={saving}
                        onClick={() => { setError(null); setMessage(null); setDraft({ kind: row.kind, pointOfSale: row.pointOfSale ?? "", next: String(row.nextNumber) }); }}>Cambiar</button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="muted" style={{ marginTop: 16 }}>El número de las facturas A, B y C no se cambia acá: lo da ARCA al autorizarlas.</p>
    </div>
  );
}
