import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api/client";
import type { Product, ProductionBom } from "../api/types";
import { SearchField } from "../components/ui/SearchField";
import { matchesSearch } from "../lib/search";
import { ProductPicker } from "../components/pickers";
import { errorText } from "../lib/production";

type Line = { componentProductId: string; quantity: number; unit: string; scrapPercent: number; appliesToVariant: string; isOptional: boolean; sortOrder: number };

const emptyLine = (sortOrder: number): Line => ({ componentProductId: "", quantity: 1, unit: "UN", scrapPercent: 0, appliesToVariant: "", isOptional: false, sortOrder });

export function ProductionPage() {
  const [products, setProducts] = useState<Product[]>([]);
  const [selected, setSelected] = useState<Product | null>(null);
  const [search, setSearch] = useState("");
  const [boms, setBoms] = useState<ProductionBom[]>([]);
  const [bomId, setBomId] = useState("");
  const [version, setVersion] = useState("1.0");
  const [name, setName] = useState("Estructura base");
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [lines, setLines] = useState<Line[]>([]);

  useEffect(() => { api.listProducts("", "Product", "", true).then(setProducts).catch((e) => setError(errorText(e, "No se pudo cargar el catálogo."))); }, []);

  const open = (bom: ProductionBom | undefined) => {
    setBomId(bom?.id ?? "");
    setVersion(bom?.version ?? "1.0");
    setName(bom?.name ?? "Estructura base");
    setLines((bom?.lines ?? []).map((l) => ({ componentProductId: l.componentProductId, quantity: l.quantity, unit: l.unit, scrapPercent: l.scrapPercent, appliesToVariant: l.appliesToVariant ?? "", isOptional: l.isOptional, sortOrder: l.sortOrder })));
  };

  useEffect(() => {
    // Lo del producto anterior no puede quedar a la vista mientras llega lo del nuevo.
    setBoms([]);
    open(undefined);
    setSaved(null);
    setError(null);
    if (!selected) return;
    let current = true;
    api.listProductionBoms(selected.id)
      .then((items) => { if (current) { setBoms(items); open(items[0]); } })
      .catch((e) => current && setError(errorText(e, "No se pudieron leer las listas de materiales.")));
    return () => { current = false; };
  }, [selected]);

  // Misma lista con otra versión: la anterior queda como está para las órdenes que la usan.
  const newVersion = () => {
    const last = Math.max(0, ...boms.map((b) => Math.floor(Number(b.version)) || 0));
    setBomId("");
    setVersion(`${last + 1}.0`);
    setSaved(null);
  };

  const saveBom = async () => {
    if (!selected) return;
    setSaving(true);
    setSaved(null);
    setError(null);
    try {
      const current = boms.find((b) => b.id === bomId);
      const body = {
        productId: selected.id, version, name, description: current?.description ?? null, outputQuantity: current?.outputQuantity ?? 1, outputUnit: selected.baseUnit, isActive: true,
        validFromUtc: current?.validFromUtc ?? null, validToUtc: current?.validToUtc ?? null, lines: lines.map((l, i) => ({ ...l, sortOrder: i }))
      };
      const { id } = bomId ? await api.updateProductionBom(bomId, body) : await api.createProductionBom(body);
      const items = await api.listProductionBoms(selected.id);
      setBoms(items);
      open(items.find((b) => b.id === id));
      setSaved("Lista de materiales guardada.");
    } catch (e) {
      setError(errorText(e, "No se pudo guardar la lista de materiales."));
    } finally {
      setSaving(false);
    }
  };

  const addLine = () => setLines((current) => [...current, emptyLine(current.length)]);
  const incomplete = !version.trim() || !name.trim() || !lines.length || lines.some((l) => !l.componentProductId || !(l.quantity > 0));
  const filtered = products.filter(p => matchesSearch(search, p.code, p.name, p.description));
  return <div className="production-page page-wide"><div className="page-head"><div><span className="eyebrow">PRODUCCIÓN</span><h1>Maestro de fabricación</h1><p className="muted">Definí cómo se fabrica cada producto sin duplicar el catálogo ni el stock.</p></div><div className="toolbar"><button className="btn" disabled={!selected || saving || incomplete} onClick={()=>void saveBom()}>{saving ? "Guardando…" : "Guardar lista de materiales"}</button></div></div>
    {error && <div className="alert">{error}</div>}
    <div className="production-tabs"><button className="active">Listas de materiales</button><Link className="production-tab-link" to="/produccion/variantes">Variantes</Link><Link className="production-tab-link" to="/produccion/rutas">Rutas y operaciones</Link><Link className="production-tab-link" to="/produccion/centros">Centros de trabajo</Link></div>
    <div className="production-layout"><section className="card pad production-products"><div className="section-head"><div><h2>Productos fabricables</h2><p className="muted">Seleccioná un producto del catálogo existente.</p></div><span className="badge">{products.length} productos</span></div><SearchField value={search} onChange={setSearch} resultCount={filtered.length} placeholder="Buscar por código o nombre" />{filtered.map(product => <button key={product.id} className={`production-product ${selected?.id === product.id ? "active" : ""}`} onClick={() => setSelected(product)}><span className="production-product-icon">▦</span><span><strong>{product.name}</strong><small>{product.code} · {product.baseUnit} · Stock {product.stock}</small></span><span className="badge">{product.trackLot ? "Lote" : product.hasSerialNumber ? "Serie" : "Sin trazabilidad"}</span></button>)}{!filtered.length && <div className="empty-state">No hay productos fabricables disponibles.</div>}</section>
      <section className="card pad production-detail">{selected ? <><div className="section-head"><div><span className="eyebrow">PRODUCTO FABRICABLE</span><h2>{selected.name}</h2><p className="muted">{selected.code} · Unidad base: {selected.baseUnit}</p></div><span className="badge ok">{boms.length === 1 ? "1 versión" : boms.length ? `${boms.length} versiones` : "Sin lista"}</span></div>{boms.length > 0 && <div className="toolbar"><label>Versión guardada<select value={bomId} onChange={e=>open(boms.find(b=>b.id===e.target.value))}>{!bomId && <option value="">Nueva versión (sin guardar)</option>}{boms.map(b=><option key={b.id} value={b.id}>{b.version} · {b.name}</option>)}</select></label>{bomId && <button type="button" className="btn btn-outline compact" onClick={newVersion}>+ Nueva versión a partir de esta</button>}</div>}<div className="production-form grid-2"><label>Versión<input value={version} onChange={e=>setVersion(e.target.value)} /></label><label>Nombre de estructura<input value={name} onChange={e=>setName(e.target.value)} /></label></div>{saved&&<div className="alert ok">{saved}</div>}<div className="production-callout"><strong>{boms.length ? "Versiones guardadas para este producto." : "La estructura todavía no tiene una versión activa."}</strong><span>Agregá los componentes que se consumen para fabricar una unidad.</span></div><div className="bom-lines-head"><h3>Componentes</h3><button type="button" className="btn btn-outline compact" onClick={addLine}>+ Agregar componente</button></div>{lines.length>0&&<div className="bom-line bom-line-head muted" aria-hidden="true"><span>Componente</span><span>Cantidad</span><span>Unidad</span><span>Merma %</span><span>Variante</span></div>}{lines.map((line,index)=><div className="bom-line" key={index}><ProductPicker aria-label={`Componente ${index + 1}`} value={line.componentProductId} onChange={(id,product)=>setLines(xs=>xs.map((x,i)=>i===index?{...x,componentProductId:id,unit:product?.baseUnit||x.unit}:x))} products={products.filter(p=>p.id!==selected.id)} price="cost" placeholder="Seleccionar componente" /><input type="number" min="0.0001" step="0.0001" value={line.quantity} onChange={e=>setLines(xs=>xs.map((x,i)=>i===index?{...x,quantity:Number(e.target.value)}:x))} placeholder="Cantidad" /><span className="muted" title="La unidad es la del producto en el catálogo">{line.unit}</span><input type="number" min="0" step="0.01" value={line.scrapPercent} onChange={e=>setLines(xs=>xs.map((x,i)=>i===index?{...x,scrapPercent:Number(e.target.value)}:x))} placeholder="Merma %" /><input type="text" value={line.appliesToVariant} onChange={e=>setLines(xs=>xs.map((x,i)=>i===index?{...x,appliesToVariant:e.target.value}:x))} placeholder="Variante (opcional)" /><label className="check-label"><input type="checkbox" checked={line.isOptional} onChange={e=>setLines(xs=>xs.map((x,i)=>i===index?{...x,isOptional:e.target.checked}:x))} /> Opcional</label><button type="button" className="btn btn-danger compact" onClick={()=>setLines(xs=>xs.filter((_,i)=>i!==index))}>×</button></div>)}{!lines.length&&<div className="bom-empty">Todavía no hay componentes. Agregá la primera materia prima o semielaborado.</div>}<div className="production-checklist"><h3>Para qué sirve esta lista</h3><span>✓ Dice cuánto material necesita cada orden</span><span>✓ Avisa qué consumo falta cargar</span><span>✓ Calcula el costo de materiales</span><span>✓ Guarda versiones sin perder las anteriores</span></div></> : <div className="production-empty"><span>▦</span><h2>Elegí un producto</h2><p className="muted">La lista de materiales será el punto de partida para compras, producción, costos y trazabilidad.</p></div>}</section></div>
  </div>;
}
