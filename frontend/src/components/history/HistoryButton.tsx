import { useState } from "react";
import { api } from "../../api/client";
import type { ChangeEntry } from "../../api/types";
import { Modal } from "../ui/Modal";
import { ChangeList } from "./ChangeList";

/** "Historial" de un documento o ficha: quién lo cargó, qué se cambió y qué se borró de él. */
export function HistoryButton({ id, title, className = "btn btn-outline" }: { id: string; title: string; className?: string }) {
  const [open, setOpen] = useState(false);
  const [items, setItems] = useState<ChangeEntry[] | null>(null);
  const [next, setNext] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = async (before?: number) => {
    setError(null);
    try {
      const page = await api.changeHistory({ entityId: id, before });
      setItems((current) => (before ? [...(current ?? []), ...page.items] : page.items));
      setNext(page.next ?? null);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar el historial.");
    }
  };

  return (
    <>
      <button type="button" className={className} onClick={() => { setOpen(true); setItems(null); void load(); }}>🕘 Historial</button>
      <Modal open={open} onClose={() => setOpen(false)} title={`Historial · ${title}`} contentStyle={{ maxWidth: 960, width: "95vw" }}>
        {error && <div className="alert">{error}</div>}
        {!items && !error && <p className="muted">Cargando…</p>}
        {items?.length === 0 && <p className="muted">Sin cambios registrados. El historial empezó en diciembre de 2026: lo anterior no figura.</p>}
        {items && items.length > 0 && <ChangeList items={items} />}
        {next && <button type="button" className="btn btn-outline" onClick={() => void load(next)}>Ver más</button>}
      </Modal>
    </>
  );
}
