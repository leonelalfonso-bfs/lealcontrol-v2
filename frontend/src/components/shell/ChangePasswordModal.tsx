import { useState, type FormEvent } from "react";
import { api } from "../../api/client";
import { Modal } from "../ui/Modal";

/** Cada persona cambia su propia contraseña. */
export function ChangePasswordModal({ onClose }: { onClose: () => void }) {
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [repeat, setRepeat] = useState("");
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (next !== repeat) { setError("La contraseña nueva y su repetición no coinciden."); return; }
    setBusy(true);
    setError(null);
    try {
      await api.changePassword({ currentPassword: current, newPassword: next });
      setDone(true);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cambiar la contraseña.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal open onClose={onClose} title="Cambiar contraseña" closeOnOverlay={false}>
      {done ? (
        <div className="stack" style={{ gap: 12 }}>
          <p role="status" style={{ margin: 0 }}>Listo: la próxima vez entrás con la contraseña nueva.</p>
          <button type="button" className="btn" onClick={onClose}>Cerrar</button>
        </div>
      ) : (
        <form className="stack" style={{ gap: 12 }} onSubmit={save}>
          {error && <div className="alert error" role="alert">{error}</div>}
          <label>Contraseña actual
            <input type="password" required autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} />
          </label>
          <label>Contraseña nueva
            <input type="password" required minLength={8} autoComplete="new-password" value={next} onChange={(e) => setNext(e.target.value)} />
            <span className="muted t-small">Mínimo 8 caracteres, con letras y números.</span>
          </label>
          <label>Repetir la nueva
            <input type="password" required autoComplete="new-password" value={repeat} onChange={(e) => setRepeat(e.target.value)} />
          </label>
          <button type="submit" className="btn" disabled={busy}>{busy ? "Guardando…" : "Cambiar contraseña"}</button>
        </form>
      )}
    </Modal>
  );
}
