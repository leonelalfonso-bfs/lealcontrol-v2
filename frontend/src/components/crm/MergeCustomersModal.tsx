import { useEffect, useState } from "react";
import { api } from "../../api/client";
import type { CustomerMergePreview } from "../../api/types";
import { Modal } from "../ui/Modal";

/**
 * Unir dos clientes repetidos: elegís cuál queda (por defecto, el que tiene CUIT), ves qué se pasa y confirmás.
 * Todo lo del repetido (presupuestos, facturas, cobros, contactos, oportunidades, mails…) pasa al que queda y el
 * repetido se da de baja. No se deshace solo: queda registrado.
 */
export function MergeCustomersModal({ ids, onClose, onDone }: { ids: [string, string] | null; onClose: () => void; onDone: (message: string) => void }) {
  const [keepId, setKeepId] = useState<string | null>(null);
  const [preview, setPreview] = useState<CustomerMergePreview | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Al abrir: por defecto queda el que tiene CUIT.
  useEffect(() => {
    if (!ids) return;
    setPreview(null);
    setError(null);
    api.previewCustomerMerge(ids[0], ids[1])
      .then((p) => setKeepId(!p.keep.cuit && p.remove.cuit ? ids[1] : ids[0]))
      .catch((err) => setError(err instanceof Error ? err.message : "No se pudo leer los clientes."));
  }, [ids]);

  useEffect(() => {
    if (!ids || !keepId) return;
    const removeId = keepId === ids[0] ? ids[1] : ids[0];
    api.previewCustomerMerge(keepId, removeId).then(setPreview).catch((err) => setError(err instanceof Error ? err.message : "No se pudo calcular."));
  }, [ids, keepId]);

  if (!ids) return null;

  const confirm = async () => {
    if (!preview) return;
    setBusy(true);
    setError(null);
    try {
      await api.mergeCustomers(preview.keep.id, preview.remove.id);
      onDone(`Clientes unidos: queda «${preview.keep.name}».`);
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo unir.");
    } finally {
      setBusy(false);
    }
  };

  const party = (p: CustomerMergePreview["keep"]) => `${p.name}${p.cuit ? ` · CUIT ${p.cuit}` : " · sin CUIT"}`;

  return (
    <Modal
      open
      onClose={onClose}
      title="Unir clientes repetidos"
      footer={
        <>
          <button type="button" className="btn ghost" onClick={onClose}>Cancelar</button>
          <button type="button" className="btn danger" disabled={!preview || !!preview.error || busy} onClick={() => void confirm()}>
            {busy ? "Uniendo…" : "Unir"}
          </button>
        </>
      }
    >
      {error && <div className="alert">{error}</div>}
      {!preview ? (
        <p className="muted">Calculando…</p>
      ) : (
        <div className="stack" style={{ gap: 10 }}>
          <div>
            <div className="t-strong">¿Cuál queda?</div>
            {[preview.keep, preview.remove].sort((a, b) => a.id.localeCompare(b.id)).map((p) => (
              <label key={p.id} className="check-label">
                <input type="radio" name="keep" checked={keepId === p.id} onChange={() => setKeepId(p.id)} /> {party(p)}
              </label>
            ))}
          </div>
          {preview.error ? (
            <div className="alert">{preview.error}</div>
          ) : (
            <>
              <p style={{ margin: 0 }}>
                Se pasa a <strong>{preview.keep.name}</strong> todo lo de <strong>{preview.remove.name}</strong>
                {preview.moves.length === 0 ? " (no tiene nada cargado)." : ":"}
              </p>
              {preview.moves.length > 0 && (
                <ul style={{ margin: 0, paddingLeft: 18 }}>
                  {preview.moves.map((m) => <li key={m.table}>{m.label}: <strong>{m.count}</strong></li>)}
                </ul>
              )}
              <p className="muted t-small" style={{ margin: 0 }}>
                «{preview.remove.name}» queda dado de baja. Las facturas conservan el nombre y CUIT con que se emitieron.
                No se puede deshacer desde acá: queda registrado quién y cuándo los unió.
              </p>
            </>
          )}
        </div>
      )}
    </Modal>
  );
}
