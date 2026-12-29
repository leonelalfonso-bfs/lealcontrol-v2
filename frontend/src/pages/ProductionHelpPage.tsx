import { Link } from "react-router-dom";

export function ProductionHelpPage() {
  return (
    <div className="crm-help page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">AYUDA · PRODUCCIÓN</span>
          <h1>Manual de Producción</h1>
          <p className="muted">El circuito completo: qué lleva cada producto, la orden, los materiales que se usan y lo que se fabrica.</p>
        </div>
        <Link className="btn btn-outline" to="/produccion">Volver a Producción</Link>
      </div>
      <div className="card pad help-grid">
        <section>
          <h2>1. Lista de materiales</h2>
          <p>En <Link to="/produccion">Maestro de fabricación</Link> elegí el producto terminado y agregá los componentes que se usan para hacer <strong>una unidad</strong>, con su cantidad y la merma prevista. La unidad es la que tiene cada producto en el catálogo.</p>
          <p>Si cambia la fórmula, usá <strong>“+ Nueva versión a partir de esta”</strong>: la anterior queda guardada para las órdenes que ya la usan.</p>
        </section>
        <section>
          <h2>2. Rutas y centros de trabajo (opcional)</h2>
          <p>Primero cargá los <Link to="/produccion/centros">centros de trabajo</Link> (sectores o máquinas) y después la <Link to="/produccion/rutas">ruta</Link>: los pasos, en orden, con los minutos de preparación y por unidad. Hoy es información de consulta: no frena la orden ni suma al costo.</p>
        </section>
        <section>
          <h2>3. Crear la orden</h2>
          <p>En <Link to="/produccion/ordenes">Órdenes de producción</Link> elegí producto, cantidad y fechas previstas. El número lo pone el sistema (PROD-0001…); se puede cambiar desde qué número sigue en Configuración, junto con los demás documentos.</p>
          <p>Nace en <strong>borrador</strong>. Para cargar movimientos pasala a <strong>planificada</strong> o <strong>liberada</strong>; con el primer movimiento queda sola <strong>en proceso</strong>.</p>
        </section>
        <section>
          <h2>4. Cargar lo que pasa en el taller</h2>
          <ul>
            <li><strong>Consumo:</strong> material que sale del depósito. En la tabla “Materiales” ves cuánto necesita la orden y cuánto falta, y “Cargar consumo” te completa el formulario.</li>
            <li><strong>Devolución:</strong> material que sobró y vuelve. No puede ser más de lo consumido.</li>
            <li><strong>Producto terminado:</strong> lo fabricado, que entra al stock. Si supera lo planificado, pregunta antes.</li>
            <li><strong>Merma:</strong> lo que se rompió o salió mal. Descuenta del stock.</li>
          </ul>
          <p>Todo se mueve en el depósito principal. Si falta stock avisa y deja seguir: queda en negativo hasta que cargues la recepción o el recuento.</p>
        </section>
        <section>
          <h2>5. Cerrar la orden</h2>
          <p>Al pasarla a <strong>completada</strong> te avisa si falta fabricar o cargar algún consumo. Cerrada no acepta más movimientos y no se vuelve a abrir.</p>
          <p>Para <strong>cancelar</strong> una orden que ya usó materiales, primero cargá la devolución: así el stock queda bien y se ve qué pasó.</p>
        </section>
        <section>
          <h2>6. Costos, reportes y rastro</h2>
          <p><Link to="/produccion/costos">Costos</Link> usa el precio de la última compra de cada material (o el costo del catálogo si nunca se compró), en pesos y sin IVA. Lo cargado en dólares se pasa con el dólar divisa del día. Si un material no tiene costo, lo avisa. No incluye mano de obra.</p>
          <p><Link to="/produccion/reportes">Reportes</Link> resume órdenes y movimientos. En Stock, <strong>“¿Dónde se usó?”</strong> muestra en qué orden se fue cada material.</p>
        </section>
      </div>
      <div className="card pad">
        <h2>Si algo no te deja</h2>
        <ul>
          <li><strong>“La orden está en borrador”:</strong> cambiá el estado a planificada o liberada.</li>
          <li><strong>“La orden ya movió stock”:</strong> no se puede cancelar ni volver a borrador; devolvé los materiales o completala.</li>
          <li><strong>“Ya tiene una lista de materiales con esa versión”:</strong> abrí la que existe o poné otro número de versión.</li>
          <li><strong>Me equivoqué en un consumo:</strong> cargá una devolución por la diferencia. <strong>Cargué producto terminado de más:</strong> cargá la diferencia como merma, aclarando el motivo en observaciones.</li>
        </ul>
      </div>
    </div>
  );
}
