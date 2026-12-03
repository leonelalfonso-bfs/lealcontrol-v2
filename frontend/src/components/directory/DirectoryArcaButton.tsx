import { useEffect, useRef, useState } from "react";
import { api } from "../../api/client";
import { useCan } from "../../context/PermissionsContext";

type Progress = {
  running: boolean; total: number; done: number; updated: number; unchanged: number;
  notFound: number; inactive: number; failed: number; finishedAtUtc?: string | null; notes: string[];
};

/**
 * "Completar todo con ARCA": hace con cada cliente y proveedor con CUIT lo mismo que el botón ARCA de su ficha (razón
 * social, condición de IVA y domicilio fiscal) y guarda. Corre en segundo plano; acá se ve el avance.
 */
export function DirectoryArcaButton({ onFinished }: { onFinished?: () => void }) {
  const canAdmin = useCan("sales", "Admin");
  const [progress, setProgress] = useState<Progress | null>(null);
  const [error, setError] = useState<string | null>(null);
  const timer = useRef<number | null>(null);

  const poll = () => {
    api.getDirectoryArcaProgress().then((p) => {
      setProgress(p);
      if (p.running) timer.current = window.setTimeout(poll, 3000);
      else if (p.total > 0) onFinished?.();
    }).catch(() => undefined);
  };
  useEffect(() => { poll(); return () => { if (timer.current) window.clearTimeout(timer.current); }; }, []);

  if (!canAdmin) return null;

  const start = async () => {
    if (!window.confirm("Se va a consultar ARCA por cada cliente y proveedor con CUIT y se van a guardar razón social, condición de IVA y domicilio fiscal oficiales (el nombre de fantasía se respeta). Tarda alrededor de medio segundo por cada uno. ¿Arrancamos?")) return;
    setError(null);
    try {
      setProgress(await api.startDirectoryArca());
      timer.current = window.setTimeout(poll, 2000);
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo iniciar.");
    }
  };

  const running = progress?.running;
  return (
    <div className="stack" style={{ gap: 6, alignItems: "flex-end" }}>
      <button type="button" className="btn btn-outline" disabled={!!running} onClick={() => void start()}
        title="Consultar ARCA para todos los clientes y proveedores con CUIT y completar sus datos fiscales">
        {running ? `ARCA: ${progress!.done} de ${progress!.total}…` : "🏛 Completar todo con ARCA"}
      </button>
      {error && <span className="t-small t-danger">{error}</span>}
      {progress && !running && progress.total > 0 && (
        <span className="t-small muted" title={progress.notes.join("\n")}>
          Última actualización: {progress.updated} actualizados, {progress.unchanged} sin cambios
          {progress.inactive > 0 && `, ${progress.inactive} inactivos en ARCA`}
          {progress.notFound > 0 && `, ${progress.notFound} no encontrados`}
          {progress.failed > 0 && `, ${progress.failed} con error`}
          {progress.notes.length > 0 && " (pasá el mouse para ver detalles)"}.
        </span>
      )}
    </div>
  );
}
