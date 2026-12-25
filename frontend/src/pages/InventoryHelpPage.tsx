import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve y quién puede hacer qué" },
  { id: "productos", title: "Catálogo de productos y servicios" },
  { id: "depositos", title: "Depósitos" },
  { id: "movimientos", title: "De dónde salen los movimientos de stock" },
  { id: "recuento", title: "Recuento y ajuste" },
  { id: "transferencias", title: "Transferencias entre depósitos" },
  { id: "kardex", title: "¿Dónde se usó cada producto?" },
  { id: "informe", title: "Informe anual para la contadora" },
  { id: "reposicion", title: "Stock mínimo y reabastecimiento" },
  { id: "problemas", title: "Cuando el sistema no te deja" }
];

/** Ayuda de Inventario: manual de productos, depósitos y movimientos de stock. */
export function InventoryHelpPage() {
  return (
    <HelpManual
      eyebrow="INVENTARIO · MANUAL"
      title="Ayuda de Inventario"
      intro="Cómo cargar los productos, organizar los depósitos y entender de dónde sale cada movimiento de stock, para que lo que dice el sistema coincida con lo que hay en el estante."
      sections={SECTIONS}
      actions={<><Link to="/inventario" className="btn">Stock y depósitos</Link><Link to="/productos" className="btn btn-outline">Catálogo</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve y quién puede hacer qué">
        <p style={{ margin: 0 }}>
          Inventario lleva el <strong>catálogo</strong> de productos y servicios, los <strong>depósitos</strong> (incluidos los móviles técnicos) y cada <strong>movimiento de stock</strong>.
          Casi todos los movimientos se generan solos desde Compras, Ventas y Flota; acá se hacen los recuentos y las transferencias.
        </p>
        <ul style={{ margin: 0 }}>
          <li><strong>Cargar</strong>: crea productos, depósitos, recuentos y transferencias.</li>
          <li>Los costos y precios de compra de los productos los ve solo quien tiene el permiso <strong>Costos y márgenes</strong>.</li>
        </ul>
      </ManualPart>

      <ManualPart id="productos" title="2. Catálogo de productos y servicios">
        <Steps>
          <Step title="Inventario → Catálogo de productos → “+ Nuevo Producto / Servicio”." />
          <Step title="General & Precios: código (SKU), nombre, tipo (producto o servicio), categoría, unidad, precio de venta y su moneda, costo y su moneda, y la descripción para presupuestos y facturas." />
          <Step title="Stock & Trazabilidad: “Control de Stock Físico” (si se cuenta en el depósito), stock mínimo de alerta, número de serie obligatorio o lote.">
            Los servicios y los productos sin control de stock no generan movimientos.
          </Step>
          <Step title="Contabilidad & Impuestos ARCA: alícuota de IVA y cuentas contables." />
          <Step title="Muchos de una vez: “Importar” con la plantilla de Excel (Código, Nombre, Rubro, Tipo, Unidad, Moneda Venta, Precio Venta, Moneda Compra, Costo, IVA, Stock Mínimo, Imagen).">
            El rubro que no existe se crea solo. Moneda: ARS (si se deja vacía), USD o “USD Billete” (dólar billete BNA) o “USD Divisa”. En “Imagen” va el enlace a la foto (mejor la oficial del fabricante): el sistema la
            baja y la achica como si la subieras a mano. Si el código ya existe, solo se le carga la foto, sin tocar precios ni datos;
            así podés completar las fotos de un catálogo ya cargado importando solo Código e Imagen.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="depositos" title="3. Depósitos">
        <p style={{ margin: 0 }}>
          En <Link to="/inventario">Stock y depósitos</Link> → “➕ Nuevo Depósito / Móvil”: almacén principal, taller o laboratorio, móvil técnico (vehículo) o cuarentena.
          El stock se ve por depósito en “🏢 Matriz Multi-Depósito”.
        </p>
      </ManualPart>

      <ManualPart id="movimientos" title="4. De dónde salen los movimientos de stock">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>📥 Recepción Proveedor</strong>: Compras → Recepciones. Suma stock.</li>
          <li><strong>📦 Remito de Venta</strong>: Ventas → Remitos. Resta stock.</li>
          <li><strong>↩ Devolución de Remito</strong>: devoluciones del cliente. Suma stock.</li>
          <li><strong>🔧 Repuesto usado en servicio</strong>: sale al cerrar la orden de servicio (Ventas), con la cantidad que se usó. Resta stock.</li>
          <li><strong>↩ Remito anulado o reabierto</strong>: se canceló un servicio o se reabrió su orden para corregirla. Devuelve lo que había salido.</li>
          <li><strong>🔧 Consumo interno</strong>: repuestos usados en un trabajo interno, sin remito. Resta stock.</li>
          <li><strong>📤 / 📥 Transferencias</strong>: entre depósitos (ver punto 6).</li>
          <li><strong>⚖️ Ajuste Conteo Físico</strong>: recuentos (ver punto 5).</li>
        </ul>
        <p style={{ margin: 0 }}>
          El stock de un producto es siempre la <strong>suma de sus depósitos</strong>: lo que ves en el catálogo, en el depósito y en “¿Dónde se usó?” coincide.
          Las ventas salen del almacén principal. Los servicios no llevan stock ni aparecen acá.
        </p>
        <p style={{ margin: 0 }}>
          <strong>Si falta mercadería</strong>, el remito y la factura directa avisan cuánto sale y cuánto hay, y vos decidís si seguís. Si seguís, el stock queda en negativo:
          es lo que falta cargar. Se corrige con la recepción de compra, una transferencia o un recuento.
        </p>
        <Tip>Cada movimiento queda en “📜 ¿Dónde se usó?” con su comprobante de origen: así siempre se puede explicar por qué cambió el stock.</Tip>
      </ManualPart>

      <ManualPart id="recuento" title="5. Recuento y ajuste">
        <Steps>
          <Step title="Tocá “⚖️ Recuento” en el artículo, desde Stock y depósitos o desde el Catálogo.">Así se carga también el stock inicial: poné lo que contaste, no lo que se suma.</Step>
          <Step title="Cargá cuántos hay ahora (no la diferencia) y elegí el motivo.">
            Stock inicial, recuento, uso interno, rotura, pérdida o error de carga. En uso interno hay que decir dónde se usó; en rotura, pérdida y error de carga, qué pasó.
          </Step>
          <Step title="Guardá: el stock pasa a ser el contado y la diferencia queda registrada con su motivo.">El recuento es del depósito elegido: los demás no cambian.</Step>
        </Steps>
      </ManualPart>

      <ManualPart id="transferencias" title="6. Transferencias entre depósitos">
        <Steps>
          <Step title="“➕ Nueva Transferencia Interna”: origen, destino y artículos.">Al despacharla queda “En Tránsito”.</Step>
          <Step title="Cuando llega, en el depósito de destino: “📥 Recibir en Destino”." />
        </Steps>
      </ManualPart>

      <ManualPart id="kardex" title="7. ¿Dónde se usó cada producto?">
        <Steps>
          <Step title="En “Stock y depósitos” o en el catálogo, tocá 📜 en el producto.">
            Se ve cada entrada y salida: la fecha, para quién fue, los comprobantes (se abren con un clic) y cuántos quedaban.
          </Step>
          <Step title="Arriba están los totales por motivo.">Compra, venta, servicio, garantía, cortesía, uso interno y recuento. Tocá uno para ver solo esos.</Step>
          <Step title="Filtrá por cliente, número de serie, depósito o fechas.">“Año …” elige el año completo. “↓ Exportar Excel” baja lo que se ve.</Step>
        </Steps>
        <p>Lo mismo desde el cliente: en su ficha, <strong>“📦 Productos entregados”</strong> muestra todo lo que se le vendió o se le puso.</p>
        <p>
          <strong>La fecha es la del comprobante, no la de carga.</strong> Un remito del 30/12 cargado el 3/1 cuenta en diciembre. Al pie de cada renglón se ve quién lo cargó y cuándo.
          Una anulación lleva la fecha del comprobante anulado, así el año cierra bien.
        </p>
        <p>“Quedan” puede dar negativo en fechas anteriores al stock inicial: el sistema todavía no sabía cuántos había.</p>
        <Tip>El número de serie aparece si se cargó al recibir la mercadería o al cerrar la orden de servicio.</Tip>
      </ManualPart>

      <ManualPart id="informe" title="8. Informe anual para la contadora">
        <Steps>
          <Step title="“Stock y depósitos” → “📑 Informe anual” → elegí el año.">
            Por producto: con cuánto se empezó, compras, ventas, servicios, garantías, uso interno, ajustes y con cuánto se terminó.
          </Step>
          <Step title="“↓ Bajar Excel”.">Trae las unidades, los pesos, cada movimiento con su cliente y comprobante, y una hoja que explica cómo se calcula.</Step>
        </Steps>
        <p>
          Las compras van al precio pagado; lo demás, al último precio de compra a esa fecha. El stock final es el mismo número que “Existencias y costo de ventas” de Contabilidad.
          Si un producto solo tiene costo en dólares, completá la cotización.
        </p>
        <Tip>Antes de mandarlo, revisá los avisos: productos sin costo (valen cero) o con stock negativo (falta cargar una compra o un recuento).</Tip>
      </ManualPart>

      <ManualPart id="reposicion" title="9. Stock mínimo y reabastecimiento">
        <p style={{ margin: 0 }}>
          Los artículos por debajo de su stock mínimo aparecen como <em>Reposición Mínima</em> o <em>Quiebre / Sin Stock</em>.
          “⚡ Reabastecimiento Automático” genera una solicitud de compra con todos ellos, que sigue su circuito en Compras.
        </p>
      </ManualPart>

      <ManualPart id="problemas" title="10. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“Se requieren al menos 2 depósitos para realizar una transferencia interna”</>, <>Creá el segundo depósito con “➕ Nuevo Depósito / Móvil”.</>],
          [<>“El depósito de origen y el depósito de destino no pueden ser el mismo”</>, <>Elegí otro destino.</>],
          [<>“El código SKU y el nombre del producto son obligatorios”</>, <>Completá ambos campos en la pestaña General.</>],
          [<>“En … hay …: no se pueden transferir …”</>, <>Una transferencia no puede sacar más de lo que hay en el origen. Hacé primero el recuento de ese depósito.</>],
          [<>El stock está en negativo</>, <>Salió más de lo que había cargado. Cargá la recepción que falta o hacé un recuento.</>],
          [<>El stock no coincide con el estante</>, <>Mirá “📜 ¿Dónde se usó?” del artículo para ver qué movimiento lo cambió; si hace falta, hacé un recuento.</>]
        ]} />
      </ManualPart>
    </HelpManual>
  );
}
