import { useEffect, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { api } from "../api/client";
import { errorText } from "../lib/production";
import type { ProductionRoute, ProductionWorkCenter, Product } from "../api/types";

type OperationDraft = { workCenterId: string; sequence: number; code: string; name: string; setupMinutes: number; runMinutesPerUnit: number; isQualityCheckpoint: boolean };

export function ProductionSetupPage() {
  const kind = useLocation().pathname.split("/").pop();
  const [centers, setCenters] = useState<ProductionWorkCenter[]>([]); const [routes, setRoutes] = useState<ProductionRoute[]>([]); const [products, setProducts] = useState<Product[]>([]);
  const [code, setCode] = useState(""); const [centerName, setCenterName] = useState(""); const [capacity, setCapacity] = useState(8); const [description, setDescription] = useState(""); const [message, setMessage] = useState<string | null>(null); const [error, setError] = useState<string | null>(null); const [saving, setSaving] = useState(false);
  const [routeId, setRouteId] = useState(""); const [productId, setProductId] = useState(""); const [version, setVersion] = useState("1.0"); const [routeName, setRouteName] = useState(""); const [operations, setOperations] = useState<OperationDraft[]>([]);
  useEffect(() => {
    setMessage(null);
    setError(null);
    const fail = (e: unknown) => setError(errorText(e, "No se pudieron cargar los datos."));
    api.listProductionWorkCenters().then(setCenters).catch(fail);
    if (kind !== "rutas") return;
    api.listProducts("", "Product", "", true).then(setProducts).catch(fail);
    api.listProductionRoutes().then(setRoutes).catch(fail);
  }, [kind]);
  const save = async (action: () => Promise<void>, done: string, fallback: string) => {
    setMessage(null);
    setError(null);
    setSaving(true);
    try { await action(); setMessage(done); } catch (e) { setError(errorText(e, fallback)); } finally { setSaving(false); }
  };
  const saveCenter = () => save(async () => {
    await api.createProductionWorkCenter({ code, name: centerName, description: description.trim() || null, capacityHoursPerDay: capacity });
    setCode(""); setCenterName(""); setDescription("");
    setCenters(await api.listProductionWorkCenters());
  }, "Centro guardado correctamente.", "No se pudo guardar el centro.");
  const addOperation = () => setOperations(xs => { const sequence = Math.max(0, ...xs.map(x => x.sequence)) + 1; return [...xs, { workCenterId: centers[0]?.id ?? "", sequence, code: `OP-${sequence}`, name: "", setupMinutes: 0, runMinutesPerUnit: 0, isQualityCheckpoint: false }]; });
  const clearRoute = () => { setRouteId(""); setProductId(""); setVersion("1.0"); setRouteName(""); setOperations([]); };
  const productName = (id: string) => products.find(x => x.id === id)?.name ?? "";
  const editRoute = (route: ProductionRoute) => { setRouteId(route.id); setProductId(route.productId); setVersion(route.version); setRouteName(route.name); setOperations(route.operations.map(x => ({ workCenterId: x.workCenterId, sequence: x.sequence, code: x.code, name: x.name, setupMinutes: x.setupMinutes, runMinutesPerUnit: x.runMinutesPerUnit, isQualityCheckpoint: x.isQualityCheckpoint }))); };
  const saveRoute = () => save(async () => {
    const body = { productId, version, name: routeName, isActive: true, operations };
    if (routeId) await api.updateProductionRoute(routeId, body); else await api.createProductionRoute(body);
    clearRoute();
    setRoutes(await api.listProductionRoutes());
  }, "Ruta guardada correctamente.", "No se pudo guardar la ruta.");
  if (kind === "centros") return <div className="production-page page-wide"><div className="page-head"><div><span className="eyebrow">PRODUCCIÓN · CONFIGURACIÓN</span><h1>Centros de trabajo</h1><p className="muted">Máquinas, sectores o puestos donde se realizan operaciones.</p></div><Link className="btn btn-outline" to="/produccion">← Maestro</Link></div><div className="split"><section className="card pad"><h2>Nuevo centro</h2><label>Código<input value={code} onChange={e => setCode(e.target.value)} placeholder="CORTE-01" /></label><label>Nombre<input value={centerName} onChange={e => setCenterName(e.target.value)} placeholder="Sector de corte" /></label><label>Descripción<input value={description} maxLength={500} onChange={e => setDescription(e.target.value)} placeholder="Opcional" /></label><label>Horas disponibles por día<input type="number" min=".1" value={capacity} onChange={e => setCapacity(Number(e.target.value))} /></label>{error && <div className="alert">{error}</div>}{message && <div className="alert ok">{message}</div>}<button className="btn" disabled={saving || !code.trim() || !centerName.trim() || capacity <= 0} onClick={() => void saveCenter()}>Guardar centro</button></section><section className="card pad"><h2>Centros registrados</h2>{centers.map(x => <div className="production-setup-row" key={x.id}><div><strong>{x.code} · {x.name}</strong>{x.description && <span className="muted"> {x.description}</span>}</div><span className="badge ok">{x.capacityHoursPerDay} h/día</span></div>)}{!centers.length && <p className="muted">Todavía no hay centros.</p>}</section></div></div>;
  return <div className="production-page page-wide"><div className="page-head"><div><span className="eyebrow">PRODUCCIÓN · CONFIGURACIÓN</span><h1>Rutas y operaciones</h1><p className="muted">Definí el orden de fabricación y sus tiempos.</p></div><Link className="btn btn-outline" to="/produccion">← Maestro</Link></div><div className="split"><section className="card pad"><h2>{routeId ? "Editar ruta" : "Nueva ruta"}</h2><label>Producto terminado<select value={productId} disabled={!!routeId} onChange={e => setProductId(e.target.value)}><option value="">Seleccionar producto</option>{products.map(x => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}</select></label><div className="grid-2"><label>Versión<input value={version} onChange={e => setVersion(e.target.value)} /></label><label>Nombre<input value={routeName} onChange={e => setRouteName(e.target.value)} placeholder="Ruta estándar" /></label></div>{!centers.length && <p className="muted">Primero cargá al menos un <Link to="/produccion/centros">centro de trabajo</Link>.</p>}{operations.length > 0 && <div className="production-operation-row muted" aria-hidden="true"><span>Orden</span><span>Centro</span><span>Operación</span><span>Preparación (min)</span><span>Min. por unidad</span><span /></div>}{operations.map((op, i) => <div className="production-operation-row" key={i}><input type="number" min="1" value={op.sequence} onChange={e => setOperations(xs => xs.map((x, j) => j === i ? { ...x, sequence: Number(e.target.value) } : x))} /><select value={op.workCenterId} onChange={e => setOperations(xs => xs.map((x, j) => j === i ? { ...x, workCenterId: e.target.value } : x))}>{centers.map(x => <option key={x.id} value={x.id}>{x.code}</option>)}</select><input value={op.name} placeholder="Ej.: Cortar" aria-label="Operación" onChange={e => setOperations(xs => xs.map((x, j) => j === i ? { ...x, name: e.target.value } : x))} /><input type="number" min="0" step="any" value={op.setupMinutes} aria-label="Minutos de preparación" onChange={e => setOperations(xs => xs.map((x, j) => j === i ? { ...x, setupMinutes: Number(e.target.value) } : x))} /><input type="number" min="0" step="any" aria-label="Minutos por unidad" value={op.runMinutesPerUnit} onChange={e => setOperations(xs => xs.map((x, j) => j === i ? { ...x, runMinutesPerUnit: Number(e.target.value) } : x))} placeholder="min/unidad" /><button className="btn btn-danger compact" type="button" onClick={() => setOperations(xs => xs.filter((_, j) => j !== i))}>×</button></div>)}<div className="toolbar"><button className="btn btn-outline" type="button" disabled={!centers.length} onClick={addOperation}>+ Operación</button><button className="btn" disabled={saving || !productId || !routeName.trim() || !operations.length || operations.some(o => !o.name.trim() || !o.workCenterId)} onClick={() => void saveRoute()}>{routeId ? "Actualizar ruta" : "Guardar ruta"}</button>{routeId && <button className="btn btn-outline" type="button" onClick={clearRoute}>Cancelar</button>}</div>{error && <div className="alert">{error}</div>}{message && <div className="alert ok">{message}</div>}</section><section className="card pad"><h2>Rutas registradas</h2>{routes.map(x => <div className="production-setup-row" key={x.id}><div><strong>{x.version} · {x.name}</strong><span className="muted"> {productName(x.productId)} · {x.operations.length === 1 ? "1 operación" : `${x.operations.length} operaciones`}</span></div><button className="btn btn-outline compact" onClick={() => editRoute(x)}>Editar</button></div>)}{!routes.length && <p className="muted">Todavía no hay rutas.</p>}</section></div></div>;
}
