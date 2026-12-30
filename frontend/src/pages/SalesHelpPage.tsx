import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve y quién puede hacer qué" },
  { id: "antes", title: "Antes de empezar" },
  { id: "circuito", title: "El circuito de una venta, paso a paso" },
  { id: "presupuestos", title: "Presupuestos" },
  { id: "pedidos", title: "Pedidos de venta" },
  { id: "servicios", title: "Órdenes de servicio y agenda" },
  { id: "remitos", title: "Remitos y devoluciones" },
  { id: "facturas", title: "Facturas y autorización en ARCA" },
  { id: "notas", title: "Notas de crédito y débito" },
  { id: "especiales", title: "Dólares y Factura de Crédito Electrónica" },
  { id: "problemas", title: "Cuando el sistema no te deja" },
  { id: "estados", title: "Qué significa cada estado" }
];

/** Ayuda de Ventas: manual de instrucciones del circuito comercial completo, con ARCA. */
export function SalesHelpPage() {
  return (
    <HelpManual
      eyebrow="VENTAS · MANUAL"
      title="Ayuda de Ventas y facturación"
      intro="Del presupuesto a la factura autorizada en ARCA y el cobro: cada paso, qué botón tocar y qué hacer cuando el sistema frena algo."
      sections={SECTIONS}
      actions={<><Link to="/presupuestos" className="btn">Presupuestos</Link><Link to="/facturas" className="btn btn-outline">Facturas</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve y quién puede hacer qué">
        <p style={{ margin: 0 }}>
          Ventas reúne <strong>presupuestos</strong>, <strong>pedidos</strong>, <strong>órdenes de servicio</strong>, <strong>remitos</strong> y <strong>facturas electrónicas</strong> (autorizadas en ARCA con CAE).
          Los cobros y las cuentas corrientes están en Finanzas.
        </p>
        <ul style={{ margin: 0 }}>
          <li><strong>Ver</strong>: consulta y exporta.</li>
          <li><strong>Cargar</strong>: crea y edita presupuestos, pedidos, órdenes de servicio, remitos y borradores de factura.</li>
          <li><strong>Aprobar</strong>: además <strong>autoriza en ARCA</strong>, consulta envíos sin confirmar, anula, descarta borradores de factura y cancela órdenes de servicio.</li>
          <li>Quien no tiene Ventas pero sí <strong>Flota o Metrología</strong> (los técnicos) ve en el menú solo la agenda y las órdenes de servicio, para consultar. No llevan importes.</li>
          <li>Sin el permiso <strong>Costos y márgenes</strong> no se ven costos ni precios de compra de los productos.</li>
        </ul>
      </ManualPart>

      <ManualPart id="antes" title="2. Antes de empezar">
        <Steps>
          <Step title="Datos de la empresa y logo: Configuración → Empresa." />
          <Step title="Facturación ARCA: Configuración → Facturación ARCA.">
            Punto de venta de este sistema y certificado digital. Está explicado paso a paso en la Ayuda de Configuración.
          </Step>
          <Step title="Cuenta para transferencias: Configuración → Cobros y bancos.">Sale en la factura y es obligatoria para la Factura de Crédito Electrónica.</Step>
          <Step title="Clientes con CUIT y condición frente al IVA: Directorio → Clientes.">
            La letra del comprobante depende de la condición: Responsable Inscripto o Monotributo → A; Consumidor Final o Exento → B.
          </Step>
          <Step title="Productos y servicios: Inventario → Catálogo de productos." />
        </Steps>
      </ManualPart>

      <ManualPart id="circuito" title="3. El circuito de una venta, paso a paso">
        <Steps>
          <Step title="Presupuesto.">En <Link to="/presupuestos">Presupuestos</Link> → “+ Nuevo Presupuesto”. Se envía por correo o se descarga en PDF.</Step>
          <Step title="El cliente acepta: “Convertir a Pedido”.">Desde el listado de presupuestos. Se crea el pedido de venta con los renglones.</Step>
          <Step title="Si hay trabajo en el cliente: “🛠️ Coordinar servicio” desde el pedido.">Se crea la orden de servicio, se programa y se asignan técnicos y unidades. Eso arma la agenda. Está explicado en el punto 6.</Step>
          <Step title="Entrega: “🚚 Generar Remito” desde el pedido.">Podés entregar todo o una parte; el remito descuenta el stock. Si hubo orden de servicio, generá el remito desde la orden.</Step>
          <Step title="Factura: “📄 Facturar Remito” desde Remitos oficiales.">Queda como <strong>borrador</strong> con lo entregado.</Step>
          <Step title="Autorizar en ARCA: “Autorizar ARCA” en el listado de facturas.">ARCA devuelve el CAE y la factura queda autorizada, con su QR.</Step>
          <Step title="Enviar: “🖨️ PDF / QR” o “✉️ Enviar por Email”.">
            La factura sale de la casilla de administración, y los presupuestos, pedidos y remitos, de la de ventas, los mande quien los mande.
            Si no leés esa casilla, el sistema te avisa que la respuesta la sigue otra área. Debajo del documento, “Enviado por mail” muestra quién lo mandó, cuándo y a quién.
          </Step>
          <Step title="Cobrar: “💵 Cobrar” en la factura.">Abre el recibo de cobro en Finanzas con la factura ya elegida.</Step>
        </Steps>
        <Tip>
          También se puede facturar directo, sin presupuesto ni remito (venta de mostrador): <Link to="/facturas">Facturas</Link> → “+ Nueva Factura”.
          Si el pedido ya tiene remitos, hay que facturar desde el remito, para respetar las devoluciones.
        </Tip>
      </ManualPart>

      <ManualPart id="presupuestos" title="4. Presupuestos">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>Elegí la <strong>moneda</strong> (pesos, dólar billete o dólar divisa). La cotización del Banco Nación se trae sola y convierte los precios del catálogo.</li>
          <li>Desde el mismo formulario podés dar de alta un cliente, una planta, un contacto o un producto nuevo (“+ Alta Rápida”, “+ Crear Producto Nuevo”).</li>
          <li>Un renglón <strong>Opcional</strong> no suma al total: sirve para ofrecer alternativas. Al pasar a pedido se usan los obligatorios.</li>
          <li>“Marcar Enviado” lleva el control de lo enviado; “Anular” lo deja en el listado como anulado; “Eliminar” lo saca del listado: pide el motivo y queda en el historial con quién lo hizo.</li>
          <li>Cada vez que se guarda con un cambio que ve el cliente (renglones, precios, condiciones, notas) sube la <strong>revisión</strong> (Rev. 2, 3…). Guardar sin cambios no la sube.</li>
          <li>La fecha del presupuesto es la de la revisión vigente, y la validez (por ejemplo, 15 días) se cuenta desde ahí. Los avisos de vencimiento usan esa misma fecha.</li>
          <li>Las revisiones anteriores quedan guardadas tal como se mandaron. En el presupuesto aparece <strong>Revisiones anteriores</strong>: cada una se abre e imprime con la marca "Revisión reemplazada". Son solo de consulta; no se editan ni se envían por email.</li>
          <li>Un presupuesto hecho desde Ventas, sin pasar por el CRM, abre solo una <strong>oportunidad</strong> del cliente en etapa Propuesta: queda en el embudo y en la ficha del cliente. Al generar el pedido la oportunidad se gana; si el presupuesto se rechaza o se anula, se pierde.</li>
          <li>Al generar el pedido, el presupuesto pasa a <strong>Pedido de venta</strong> y deja de ofrecer “Generar pedido”.</li>
          <li>“Descargar PDF” pregunta dónde guardarlo (en Chrome y Edge): así va directo a la carpeta del cliente. En otros navegadores se descarga como siempre.</li>
        </ul>
      </ManualPart>

      <ManualPart id="pedidos" title="5. Pedidos de venta">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>Se crean desde el presupuesto o con “+ Nuevo Pedido” en <Link to="/pedidos">Pedidos de venta</Link>.</li>
          <li>En la ficha (“Ver Ficha ➔”) cada renglón dice cuánto se remitió y cuánto se facturó. En el listado, la columna <strong>Qué falta</strong> y su filtro muestran lo que queda por entregar o facturar.</li>
          <li>El estado <strong>avanza solo</strong>: con un remito parcial pasa a Despachado, con todo entregado a Entregado y con todo facturado a Facturado. Si anulás un comprobante, vuelve atrás.</li>
          <li>
            <strong>Editar:</strong> podés cambiar cantidades, precios y renglones mientras no estén remitidos o facturados. De lo ya remitido no se puede bajar la cantidad, y de lo facturado tampoco cambiar el precio.
            Si el cliente ya no quiere lo que falta, bajá la cantidad a lo entregado y el pedido queda completo.
          </li>
          <li><strong>Cancelar pedido</strong> se puede solo si no tiene remitos ni facturas vigentes: anulá primero esos comprobantes.</li>
          <li>
            Los opcionales que el cliente todavía no confirmó quedan como <strong>repuestos posibles</strong>: con su precio, sin sumar al total y sin entregarse con el remito.
            Al convertir el presupuesto podés destildar esa opción; en un pedido a mano, marcá “Posible” en el renglón.
          </li>
          <li>La sección <em>Órdenes de servicio</em> del pedido muestra cuántos servicios se vendieron, cuántas órdenes hay, cuántas se terminaron y cuántos faltan coordinar, con el remito de cada una.</li>
        </ul>
      </ManualPart>

      <ManualPart id="servicios" title="6. Órdenes de servicio y agenda">
        <p style={{ margin: 0 }}>
          Cada visita al cliente es una <strong>orden de servicio</strong>: qué hay que hacer, cuándo, quién va y con qué unidad.
          La <Link to="/ventas/agenda">agenda</Link> no se carga aparte: es el cronograma que arman las órdenes programadas.
        </p>
        <Steps>
          <Step title="En el pedido de venta, tocá “🛠️ Coordinar servicio”.">
            Si el pedido tiene varios servicios, creá una orden por visita. En la Agenda, “Pedidos de venta sin coordinar” muestra los que todavía no tienen ninguna.
          </Step>
          <Step title="Escribí qué hay que hacer y dónde, y poné inicio y fin.">Si todavía no hay fecha, guardala igual: queda “Sin fecha” para coordinar.</Step>
          <Step title="Marcá los técnicos y las unidades que van.">
            Los que <strong>no se pueden asignar</strong> aparecen con el motivo: licencia o VTV vencida (o que vence antes de terminar), en taller, u ocupados en otra orden.
          </Step>
          <Step title="Seguila en la Agenda.">
            Si después de programar algo vence o la unidad entra al taller, la orden se marca en rojo y llega el aviso “Órdenes de servicio con problemas”.
          </Step>
          <Step title="Si la planta pide papeles: “🏭 Documentación para el cliente”.">Abre RRHH → Ingresos a planta con las personas y unidades de la orden.</Step>
          <Step title="Antes de salir: “Generar remito para llevar…”.">
            Elegí qué servicio del pedido va en el remito. Se imprime con la lista de repuestos posibles y la <strong>cantidad en blanco</strong>, más renglones vacíos,
            para que el técnico complete lo que usó y el cliente firme. Queda <em>En servicio</em>: los repuestos todavía no salen del stock y no se puede facturar.
          </Step>
          <Step title="Al volver, completá lo usado en “Repuestos y materiales”.">
            Los cotizados aparecen solos, con su precio. Poné la cantidad que se usó (dos celdas en vez de una, por ejemplo); lo que queda vacío no se usó.
            Lo imprevisto se agrega buscándolo, o con “+ Material sin código”, y se le pone precio.
          </Step>
          <Step title="Revisá “Se cobra” y el precio.">
            Lo que va en garantía o de cortesía se destilda: sale igual del stock, pero no va a la factura. El sistema avisa si algo no estaba cotizado,
            si cambió el precio pactado, y si el cliente compró con una orden de compra que puede quedar corta.
          </Step>
          <Step title="Subí el remito firmado, contá qué se hizo y tocá “Cerrar orden”.">
            Ahí los repuestos se suman al remito, salen del stock y el remito queda para facturar. En “Historial de la orden” queda quién la cerró y con qué precios.
          </Step>
          <Step title="Factura.">Desde Remitos, “📄 Facturar Remito”: trae el servicio y los repuestos con los precios confirmados.</Step>
        </Steps>
        <Tip warn>Sin cerrar la orden no se puede facturar. Si te equivocaste al cerrar, “Reabrir para corregir…” devuelve los repuestos al stock y pide el motivo; ya facturada, no se reabre.</Tip>
        <Tip>Si el trabajo no se hace, “Cancelar orden…” pide el motivo y anula también el remito que se había emitido.</Tip>
        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>Trabajos sin pedido</h3>
        <p style={{ margin: 0 }}>Toda orden sale de un pedido. Si no lo tiene, elegí “Sin pedido…” y el motivo:</p>
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Garantía</strong>: va con su remito. Si el remito ya está hecho, buscalo y elegilo (sus repuestos ya salieron del stock). Si no, dejalo vacío y generalo desde la orden. Sin remito no se puede cerrar.</li>
          <li><strong>Visita previa</strong>: un relevamiento antes de presupuestar. Puede ser alguien que todavía no es cliente.</li>
          <li><strong>Cortesía</strong>: un trabajo que no se cobra. Como en la garantía, el remito sale sin cargo.</li>
          <li><strong>Trabajo interno</strong>: para la propia empresa. No lleva remito; los repuestos salen del stock al cerrar.</li>
        </ul>
      </ManualPart>

      <ManualPart id="remitos" title="7. Remitos y devoluciones">
        <Steps>
          <Step title="“🚚 Generar Remito” desde el pedido (o “+ Nuevo Remito” para uno suelto).">
            Para cada renglón se ve lo pedido, lo ya remitido y lo pendiente. Poné cuánto entregás ahora; podés agregar números de serie.
          </Step>
          <Step title="Al emitirlo se descuenta el stock y se abre el remito para imprimir y firmar.">Si falta mercadería, antes te avisa cuánto sale y cuánto hay.</Step>
          <Step title="Si el cliente devuelve algo, antes de facturar: “↩ Devoluciones” → elegí ítems, cantidad y motivo, y confirmá la recepción.">
            Lo devuelto vuelve al stock. Después “Facturar saldo neto →” factura lo entregado menos lo devuelto. Si volvió todo, el remito queda Devuelto y el pedido, otra vez por entregar.
          </Step>
          <Step title="Si el remito se hizo mal y todavía no se facturó: “Anular”, con el motivo.">
            El stock vuelve y queda registrado quién lo anuló. El de una orden de servicio se corrige desde la orden.
          </Step>
        </Steps>
        <Tip>En <Link to="/remitos">Remitos oficiales</Link> filtrá “⏳ Solo Pendientes de Facturar” para ver lo que falta facturar.</Tip>
        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>Entregar algo que ya se facturó</h3>
        <p style={{ margin: 0 }}>
          Si facturaste primero desde el pedido (por ejemplo, porque pagó por adelantado), hacé el remito igual: el sistema reconoce lo ya facturado, no lo descuenta otra vez del stock ni lo ofrece para facturar.
        </p>
        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>Facturar varios remitos juntos</h3>
        <p style={{ margin: 0 }}>
          En el listado, tildá los remitos y tocá “📄 Facturar juntos”. Tienen que ser del mismo cliente y de pedidos en la misma moneda. También podés facturarlos de a uno.
        </p>
      </ManualPart>

      <ManualPart id="facturas" title="8. Facturas y autorización en ARCA">
        <Steps>
          <Step title="Guardá el borrador (“💾 Guardar borrador”).">
            Revisá cliente, tipo de comprobante, concepto (productos, servicios o ambos), condición de venta, renglones y alícuotas de IVA.
            Para facturar un anticipo usá “Facturación Parcial / Anticipo %”.
          </Step>
          <Step title="¿Hay algo mal en el borrador? “✏️ Editar”, en el listado o en la vista de impresión.">
            Podés cambiar cliente, fecha, condición, cotización, renglones y precios. Al guardar, el corregido reemplaza al anterior, que queda anulado en el historial.
            Sigue vinculado al mismo remito o pedido. En una venta sin remito, si cambiás productos o cantidades, el stock se ajusta solo. Con CAE ya no se edita.
          </Step>
          <Step title="En el listado, “Autorizar ARCA”.">
            El sistema pide confirmación (emite un comprobante fiscal), <strong>reserva el número</strong> y lo envía a ARCA. Si sale bien, queda autorizada con CAE.
          </Step>
          <Step title="Si la autorización quedó “Envío sin confirmar · consultar ARCA”: tocá “Consultar ARCA”.">
            El sistema pregunta a ARCA por ese mismo número y lo concilia. <strong>Nunca</strong> generes otra factura por lo mismo: se duplicaría.
          </Step>
          <Step title="Si ARCA la rechazó: leé el motivo debajo del estado y tocá “Corregir y reintentar”.">
            Se abre una copia para corregir; al guardarla, el borrador rechazado se anula.
          </Step>
          <Step title="Si el borrador no va: “Descartar” (nivel Aprobar), con el motivo.">
            Devuelve el stock que había movido y libera el remito o el pedido para facturarlo de nuevo. Queda en el listado (filtro “Descartadas”) con el motivo y quién lo hizo. Una factura con CAE no se descarta: se hace una nota de crédito.
          </Step>
        </Steps>
        <Tip>
          Un borrador <strong>todavía no es deuda</strong>: entra en la cuenta corriente del cliente y se puede cobrar recién cuando ARCA lo autoriza. Si el cliente pagó antes, cargá el cobro a cuenta y aplicalo después.
        </Tip>
        <Tip warn>
          La fecha de emisión tiene que estar dentro de los <strong>5 días</strong> anteriores o posteriores a hoy si son productos, o <strong>10 días</strong> si son servicios.
          A un borrador viejo hay que cambiarle la fecha antes de autorizarlo.
        </Tip>
      </ManualPart>

      <ManualPart id="notas" title="9. Notas de crédito y débito">
        <Steps>
          <Step title="En el listado de facturas, sobre la factura original, tocá “NC” (crédito) o “ND” (débito).">
            La nota queda asociada a esa factura, como pide ARCA.
          </Step>
          <Step title="Ajustá renglones e importes. Si es una devolución de mercadería, marcá “Es una devolución: reingresar los productos al stock”." />
          <Step title="Guardá el borrador y autorizalo en ARCA como una factura." />
        </Steps>
      </ManualPart>

      <ManualPart id="especiales" title="10. Dólares y Factura de Crédito Electrónica">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>En dólares:</strong> elegí la moneda USD. Si además el cliente paga en dólares, marcá “Se cobra en dólares”. ARCA exige su cotización oficial: si la del borrador no coincide, usá “Usar cotización ARCA”.</li>
          <li><strong>Factura de Crédito Electrónica (FCE MiPyMEs):</strong> si al cliente le corresponde por el importe, el formulario lo avisa y ofrece “Cambiar a Factura de Crédito Electrónica”. Requiere el CUIT del cliente y el CBU de la empresa (Configuración → Cobros y bancos). La FCE debe tener fecha entre 5 días atrás y mañana.</li>
          <li>Si el cliente <strong>rechazó la FCE</strong> en ARCA, la nota de crédito se marca como “Es de anulación”.</li>
        </ul>
      </ManualPart>

      <ManualPart id="problemas" title="11. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“A un cliente Responsable Inscripto o Monotributista le corresponde un comprobante A” (o B)</>, <>Cambiá el tipo de comprobante, o corregí la condición frente al IVA del cliente.</>],
          [<>“El cliente debe tener un CUIT válido…” / “Indicá la condición frente al IVA del cliente”</>, <>Completá CUIT y condición en la ficha del cliente.</>],
          [<>“La fecha de emisión debe estar dentro de los cinco (o diez) días…”</>, <>Cambiá la fecha del borrador a hoy o a una fecha dentro de la ventana.</>],
          [<>“Envío sin confirmar · consultar ARCA” / “El borrador ya tiene una reserva fiscal”</>, <>Tocá “Consultar ARCA”. No crees otra factura por lo mismo.</>],
          [<>“Solicitud rechazada · requiere revisión”</>, <>Leé el motivo y usá “Corregir y reintentar”.</>],
          [<>“Este cliente está obligado a recibir Factura de Crédito Electrónica…”</>, <>Usá “Cambiar a Factura de Crédito Electrónica”.</>],
          [<>“ARCA ya había dado un permiso de acceso que sigue vigente…”</>, <>No es el certificado ni la moneda. Guardá el borrador y emití más tarde: ARCA da un permiso nuevo cuando vence el anterior (hasta 12 horas).</>],
          [<>“Cargá el CBU de la empresa (22 dígitos)…”</>, <>Configuración → Cobros y bancos.</>],
          [<>“La cotización del borrador no coincide con la oficial de ARCA”</>, <>Usá “Usar cotización ARCA”.</>],
          [<>“Desde $10.000.000 el consumidor final debe identificarse con DNI o CUIT”</>, <>Cargá el documento del cliente.</>],
          [<>“La cantidad a remitir supera el saldo pendiente del pedido”</>, <>Bajá la cantidad: ya se remitió parte.</>],
          [<>“El pedido tiene remitos entregados o en servicio. Facturá desde el remito”</>, <>Facturá con “📄 Facturar Remito” desde Remitos oficiales.</>],
          [<>“… ya está facturado” / “quedan X por facturar del pedido”</>, <>Ese renglón ya tiene factura, aunque sea en borrador. Si el borrador está mal, descartalo y facturá de nuevo.</>],
          [<>“… no está en el pedido”</>, <>Agregá el renglón al pedido con “✏️ Editar” y después facturá, o hacé una factura aparte.</>],
          [<>“El pedido tiene remitos o facturas: anulá primero…”</>, <>Para cancelar el pedido, anulá el remito o descartá el borrador. Si la factura tiene CAE, hacé la nota de crédito.</>],
          [<>“… todavía es un borrador: autorizala en ARCA antes de cobrarla”</>, <>Autorizá la factura, o cargá el cobro a cuenta y aplicalo después.</>],
          [<>“Tiene cobros aplicados” / “Lo que factura ya se entregó con un remito”</>, <>Para descartar el borrador, primero anulá ese recibo o ese remito.</>],
          [<>“La devolución debe confirmarse antes de facturar el remito”</>, <>Terminá la devolución en “↩ Devoluciones”.</>],
          [<>“… <strong>ocupada</strong> en OS-…”</>, <>Esa persona o unidad ya está en otra orden en ese horario: cambiá el horario o elegí otra.</>],
          [<>“Para generar el remito, la orden tiene que tener un cliente de la base o un pedido de venta”</>, <>Editá la orden y elegí el cliente buscándolo en la base (no como texto suelto), o vinculala a un pedido.</>],
          [<>“… quedan X por entregar”</>, <>Estás remitiendo más de lo que falta entregar del pedido: bajá la cantidad.</>],
          [<>“El remito … está en servicio” / “El pedido tiene una orden de servicio sin cerrar”</>, <>Cerrá la orden de servicio con los repuestos usados. En Remitos, “🛠️ Cerrar la orden” te lleva.</>],
          [<>Al facturar el remito no aparecen los repuestos</>, <>Al cerrar la orden quedaron sin cantidad en “Usado” o sin el tilde “Se cobra”. En la orden, “Reabrir para corregir…”, completalos y volvé a cerrarla: el remito se actualiza solo.</>],
          [<>“Se usaron repuestos: generá primero el remito”</>, <>Tocá “Generar remito para llevar…” y después cerrá la orden.</>],
          [<>“… no tiene precio: cargalo, o marcá que no se cobra”</>, <>Ese repuesto no estaba cotizado: poné el precio, o destildá “Se cobra”.</>],
          [<>“Ya se descontó el stock: los repuestos no se cambian”</>, <>La orden está cerrada. Usá “Reabrir para corregir…”, si todavía no se facturó.</>],
          [<>“Los remitos elegidos son de pedidos en monedas distintas”</>, <>Facturalos por separado.</>],
          [<>“Elegí el pedido de venta. Si el trabajo no tiene, indicá el motivo…”</>, <>Elegí el pedido, o “Sin pedido…” y el motivo. Las órdenes viejas sin pedido también lo piden al guardarlas.</>],
          [<>“Una garantía se termina con su remito”</>, <>Elegí el remito en la orden o generalo desde “Generar remito para llevar…”.</>],
          [<>“La orden tiene repuestos cargados y el remito ya descontó los suyos”</>, <>Quitá los repuestos de la orden, o no vincules el remito y generá uno desde la orden.</>],
          [<>“Emisión ARCA deshabilitada”</>, <>La empresa todavía no tiene habilitada la emisión real. Consultá al administrador del sistema.</>],
          [<>“El certificado de ARCA está vencido”</>, <>Generá y cargá un certificado nuevo en Configuración → Facturación ARCA.</>]
        ]} />
      </ManualPart>

      <ManualPart id="estados" title="12. Qué significa cada estado">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Presupuestos:</strong> Borrador, Enviado, Aceptado, Rechazado, Anulado, Pedido de Venta (ya convertido).</li>
          <li><strong>Pedidos:</strong> Borrador, Confirmado, En Preparación, Despachado, Entregado, Facturado, Cancelado.</li>
          <li><strong>Órdenes de servicio:</strong> <em>Sin fecha</em> (para coordinar) → <em>Programada</em> → <em>En curso</em> → <em>Terminada</em>; o <em>Cancelada</em> (libera a las personas y unidades).</li>
          <li><strong>Remitos:</strong> Borrador, <em>En servicio</em> (salió con el técnico; falta cerrar la orden), Entregado, Anulado; y en facturación: Pendiente de facturar, Facturado o Sin cargo.</li>
          <li><strong>Facturas (ARCA):</strong> Borrador (sin CAE), Autorizada (con CAE y QR), Rechazado ARCA; un borrador puede mostrar “Reserva sin enviar” o “Envío sin confirmar · consultar ARCA”.</li>
          <li><strong>Cobro:</strong> Pendiente, Cobro Parcial, Cobrada.</li>
        </ul>
      </ManualPart>
    </HelpManual>
  );
}
