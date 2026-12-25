import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve y quién puede hacer qué" },
  { id: "antes", title: "Antes de empezar" },
  { id: "circuito", title: "El circuito de una compra, paso a paso" },
  { id: "recepcion", title: "Recepción de mercadería" },
  { id: "factura", title: "Factura del proveedor" },
  { id: "arca", title: "Importar comprobantes de ARCA" },
  { id: "pago", title: "Pago y cuenta corriente" },
  { id: "reportes", title: "Evaluación de proveedores" },
  { id: "problemas", title: "Cuando el sistema no te deja" },
  { id: "estados", title: "Qué significa cada estado" }
];

/** Ayuda de Compras: manual de instrucciones del circuito de abastecimiento completo. */
export function PurchaseHelpPage() {
  return (
    <HelpManual
      eyebrow="COMPRAS · MANUAL"
      title="Ayuda de Compras"
      intro="De la necesidad interna al pago al proveedor: solicitud, presupuestos, orden de compra, recepción en stock, factura y orden de pago, sin cargar dos veces la misma mercadería."
      sections={SECTIONS}
      actions={<><Link to="/compras" className="btn">Centro de control</Link><Link to="/compras/facturas" className="btn btn-outline">Facturas</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve y quién puede hacer qué">
        <p style={{ margin: 0 }}>
          Compras ordena el abastecimiento: <strong>solicitudes</strong> internas, <strong>presupuestos</strong> de proveedores, <strong>órdenes de compra</strong>,
          <strong> recepciones</strong> (que suben el stock) y <strong>facturas de proveedor</strong> (que generan la deuda a pagar).
        </p>
        <ul style={{ margin: 0 }}>
          <li><strong>Ver</strong>: consulta. <strong>Cargar</strong>: crea solicitudes, órdenes, recepciones y facturas. <strong>Aprobar</strong>: aprueba o rechaza solicitudes y anula.</li>
          <li>Compras muestra precios de compra: hace falta el permiso <strong>Costos y márgenes</strong> para entrar.</li>
        </ul>
      </ManualPart>

      <ManualPart id="antes" title="2. Antes de empezar">
        <Steps>
          <Step title="Proveedores cargados con CUIT: Directorio (o “+ Nuevo Proveedor Completo” desde la orden)." />
          <Step title="Productos e insumos en Inventario → Catálogo de productos (o “+ Crear Insumo / Producto” desde la orden)." />
          <Step title="Depósitos en Inventario → Stock y depósitos." />
        </Steps>
      </ManualPart>

      <ManualPart id="circuito" title="3. El circuito de una compra, paso a paso">
        <Steps>
          <Step title="Solicitud: Compras → Solicitudes → “+ Nueva Solicitud de Compra”.">
            Quién la pide, para qué sector, la prioridad, el motivo y los artículos. Queda <em>Pendiente de Aprobación</em>.
          </Step>
          <Step title="Aprobación: “✓ Aprobar” (o rechazar con el motivo)." />
          <Step title="Presupuestos: en la solicitud, “+ Cargar Presupuesto de Proveedor”.">
            Cargá cada oferta (proveedor, importes, moneda, condición de pago, PDF adjunto). El cuadro comparativo las ordena; elegí la ganadora con “⭐ Elegir este Presupuesto”.
          </Step>
          <Step title="Orden de compra: “📝 Generar OC” (o “+ Nueva Orden de Compra” directa).">
            Proveedor, condición de pago, fecha y lugar de entrega, artículos y precios. Se imprime o descarga con “📄 PDF” para mandarla al proveedor.
          </Step>
          <Step title="Recepción: cuando llega la mercadería, Recepciones → “+ Registrar Recepción de Mercadería”.">Sube el stock (ver punto 4).</Step>
          <Step title="Factura: “🧾 Facturar” desde la recepción (o desde la orden).">Registra la deuda sin volver a sumar stock (ver punto 5).</Step>
          <Step title="Pago: “💳 Pagar” en la factura, o desde Finanzas → Órdenes de pago." />
        </Steps>
        <Tip>Los pasos de solicitud y presupuestos son opcionales: para una compra simple se puede arrancar directo con la orden, o incluso con la factura.</Tip>
      </ManualPart>

      <ManualPart id="recepcion" title="4. Recepción de mercadería">
        <Steps>
          <Step title="Elegí proveedor, depósito de ingreso y fecha. Cargá el N° de remito del proveedor (o desmarcalo si es una recepción directa)." />
          <Step title="Cada renglón tiene que tener un producto del catálogo: sin producto no se genera stock.">Podés cargar número de serie o lote.</Step>
          <Step title="Guardá: el stock del depósito sube y queda registrado en “¿Dónde se usó?” como compra." />
        </Steps>
        <p className="t-strong">Cuando llega en partes</p>
        <Steps>
          <Step title="Cargá solo lo que llegó.">Desde la orden (“📦 Recibir”) o la factura (“📦 Recibir Mercadería”) aparecen los renglones que faltan, con cuánto falta de cada uno. Si algo no llegó, sacalo con ✕.</Step>
          <Step title="La próxima entrega: “📦 Recibir Saldo”.">Trae solo lo pendiente. La orden queda en <em>Recepción Parcial</em> hasta que llegue <strong>cada renglón</strong>; los servicios no se esperan.</Step>
          <Step title="¿No va a llegar más?">En la orden, “Cerrar saldo”. En la factura, “No llega más”, con el motivo.</Step>
        </Steps>
        <p className="t-strong">Si llega de más o algo que no se pidió</p>
        <p>El sistema avisa qué producto y cuánto sobra, y pregunta antes de ingresarlo.</p>
        <p className="t-strong">Si la recepción está mal cargada</p>
        <p>En Recepciones, “Anular” (devuelve el stock). Si ya está en una factura, primero “Desvincular” y después “Anular”. Una orden con mercadería recibida no se puede anular.</p>
      </ManualPart>

      <ManualPart id="factura" title="5. Factura del proveedor">
        <Steps>
          <Step title="Desde la recepción (“🧾 Facturar”), la factura se vincula sola y no vuelve a sumar stock." />
          <Step title="Si cargás la factura por otro lado (“＋ Cargar Factura Manual”) y la mercadería ya entró, marcá en “Recepciones de esta factura” todas las entregas que cubre (puede ser más de una), o después en el listado con “Vincular recepción…”." />
          <Step title="Completá tipo, punto de venta y número (sin valores por defecto), fechas, CAE, renglones con su IVA y percepciones." />
          <Step title="Rubro de cada renglón (Producto/Gasto del Libro IVA Compras).">
            Elegí el rubro en la columna “Rubro”; el ⚙ abre la lista para dar de alta los rubros con los mismos códigos que usa el estudio
            (PAP, GMR, SEG…). Un renglón nuevo copia el rubro del anterior. Un comprobante con dos rubros (por ejemplo, gastos bancarios e
            impuestos) se carga en dos renglones. A una factura ya cargada se le asigna con “🏷 Rubro” en el listado (muestra ✓ cuando
            todos sus renglones tienen rubro); no cambia importes ni el asiento. Si el renglón es un producto del catálogo, en el
            libro sale la categoría de ese producto (la que tiene cargada en Productos); el rubro queda para los gastos sin producto.
            La descripción que escribas en cada renglón sale en la columna “Producto” del libro.
          </Step>
          <Step title="Tributos, cada uno en su casilla: Percepción IVA, IIBB, Ganancias, impuestos internos, municipales y otros.">
            Así salen en su columna del Libro IVA Compras y en su campo del Libro IVA Digital. La jurisdicción del libro es la provincia
            fiscal del proveedor.
          </Step>
          <Step title="Tique factura y comprobantes de bancos o seguros: tipos “Tique factura A/B” y “Otros comp. RG 1415”.">
            “Otros comp. RG 1415, con IVA” es para resúmenes de banco, pólizas y servicios que discriminan IVA (suma crédito fiscal); “sin IVA”
            para los que no. No tienen CAE, así que no se constatan en ARCA.
          </Step>
          <Step title="Liquidación A / B (código 063 / 064): el comprobante mensual que emiten bancos, tarjetas y seguros.">
            Desde julio de 2026 (RG 5824/2026) las entidades financieras, de tarjetas y de seguros facturan en un único
            comprobante electrónico por mes, con CAE, y aparece en Mis Comprobantes. La Liquidación A discrimina IVA: va al
            Libro IVA Compras como 063 y suma crédito fiscal. Al registrarla desde Comprobantes ARCA, el tipo se elige solo
            (también las notas de crédito y débito). Si el banco ya no manda resumen con IVA, usá la liquidación y no cargues
            “Otros comp. RG 1415” por lo mismo.
          </Step>
          <Step title="Período de imputación: a qué mes va la compra en el Libro IVA Compras y en el asiento.">
            Por defecto, el mes de la factura. Si Contabilidad ya cerró ese mes, se imputa sola al primer mes abierto (la factura conserva su fecha).
            Se puede elegir otro mes abierto, nunca anterior al de la factura. Ya cargada, “📅 Período” en el listado la cambia mientras no tenga asiento.
          </Step>
          <Step title="Compra sin factura: tipo “Compra sin factura (X)”.">
            Registra la deuda con el proveedor, el stock y el gasto, pero no es fiscal: va sin IVA, sin percepciones ni CAE, no entra al
            Libro IVA Compras ni se constata en ARCA. El número es opcional (vacío = se numera solo). En el listado se filtra con el tipo X.
          </Step>
        </Steps>
        <Tip warn>El sistema no deja cargar dos veces la misma factura: mismo proveedor, tipo, punto de venta y número.</Tip>
      </ManualPart>

      <ManualPart id="arca" title="6. Importar comprobantes de ARCA">
        <Steps>
          <Step title="Descargá de ARCA “Mis Comprobantes Recibidos” en CSV." />
          <Step title="Compras → Comprobantes ARCA → subí el archivo.">
            Subilo tal como se descarga, sin abrirlo con Excel. Si de alguno no se entiende la fecha de emisión, no se carga y el resultado avisa cuántos fueron.
          </Step>
          <Step title="Por cada comprobante: “⚡ Registrar Factura” (con un clic), “👥 Registrar Proveedor” si falta, o ignorarlo.">
            Los filtros muestran pendientes de carga, registrados e ignorados, así no se te escapa ninguna factura de compra.
          </Step>
          <Step title="La factura se arma con un renglón por alícuota, tal como la informa ARCA.">
            Si la factura tiene 21% y 10,5%, quedan dos renglones (y uno al 0% si tiene importes exentos o no gravados). Los
            comprobantes que se importaron antes de este cambio toman el desglose al volver a subir el archivo; mientras
            tanto, el sistema lo deduce de los totales.
          </Step>
          <Step title="Si anulás una factura cargada desde ARCA, el comprobante vuelve a “Pendiente” para cargarlo bien.">
            Una factura que ya está en una orden de pago no se anula sola: al tocar “Anular” el sistema muestra la orden y
            pregunta si anularla también (si esa orden paga otras facturas, avisa que quedan impagas). Si preferís, anulá
            primero la orden desde Finanzas.
          </Step>
          <Step title="Una factura anulada no se borra: desaparece de todos lados y queda en “Ver anuladas”.">
            Al anular hay que escribir el motivo. La factura deja de figurar en el listado, los pendientes de pago, la cuenta
            corriente, el flujo de fondos y el Libro IVA. En <strong>Facturas de Compra → Ver anuladas</strong> se consulta
            cuándo se anuló, quién y por qué; no se puede modificar ni pagar. Si estaba mal cargada, cargala de nuevo con el
            mismo número.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="constatar" title="6 bis. Constatar las facturas recibidas en ARCA">
        <Steps>
          <Step title="Una vez: en ARCA, con clave fiscal → Administrador de Relaciones → Nueva relación → ARCA → WebServices → “Constatación de Comprobantes” → elegí el mismo certificado (alias) que usa el sistema para facturar.">
            Es el mismo certificado que ya está cargado en Configuración → ARCA; solo hay que habilitarle este servicio. Mientras
            no esté habilitado, la constatación avisa “ARCA no autorizó el acceso a wscdc”.
          </Step>
          <Step title="Compras → Facturas de compra → “🔎 Constatar en ARCA”.">
            Revisa, de a una, las facturas del mes pasado y de este mes que todavía no quedaron constatadas. ARCA confirma que el
            comprobante existe con ese CAE, CUIT del proveedor, tipo, punto de venta, número, fecha, total y que la empresa es la receptora.
          </Step>
          <Step title="En la columna CAE de cada factura queda el resultado; pasá el mouse para ver el detalle y la fecha de la consulta.">
            “✓ Constatada en ARCA”: está todo bien. “✗ ARCA no la reconoce”: algún dato no coincide (el detalle dice cuál, por
            ejemplo el importe o el CAE); revisá la factura contra el PDF y, si el error es del proveedor, pedile que la corrija.
            “No se puede constatar”: falta el CAE o el CUIT del proveedor. “No se pudo consultar”: debajo dice el motivo (por ejemplo, que
            el certificado todavía no tiene habilitada la constatación, o que ARCA no responde); corregilo y usá “Reintentar”.
          </Step>
          <Step title="Una factura también se puede constatar sola, con “Constatar” en su renglón." />
        </Steps>
        <p className="muted" style={{ margin: "8px 0 0" }}>
          El sistema no entra a la página de ARCA ni guarda la clave fiscal: usa el servicio oficial de constatación con el certificado de la empresa.
          Los comprobantes recibidos se siguen trayendo con el archivo de Mis Comprobantes.
        </p>
      </ManualPart>

      <ManualPart id="pago" title="7. Pago y cuenta corriente">
        <p style={{ margin: 0 }}>
          La factura queda en la cuenta corriente del proveedor como <em>Pendiente</em>. Se paga con una <strong>orden de pago</strong> en Finanzas
          (transferencia, cheque propio, cheque de cartera, efectivo y retenciones). Está explicado en la Ayuda de Finanzas.
        </p>
      </ManualPart>

      <ManualPart id="reportes" title="8. Evaluación de proveedores">
        <p style={{ margin: 0 }}>
          <Link to="/compras/reportes">Evaluación proveedores</Link> muestra el gasto, las órdenes abiertas, las entregas demoradas y el cumplimiento de cada proveedor.
        </p>
      </ManualPart>

      <ManualPart id="problemas" title="9. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“Ya existe una factura con el mismo tipo, punto de venta y número para este proveedor”</>, <>Esa factura ya está cargada: buscala en el listado. Si era otra, revisá el número.</>],
          [<>“La solicitud debe estar aprobada antes de cargar cotizaciones”</>, <>Aprobá la solicitud primero.</>],
          [<>“Cada línea debe tener un producto del catálogo…” (recepción)</>, <>Elegí el producto en cada renglón o crealo en el catálogo.</>],
          [<>“El proveedor de la factura no coincide con el de la recepción / la orden”</>, <>Revisá que sea el mismo proveedor, o vinculá la recepción correcta.</>],
          [<>“La recepción … ya está vinculada a la factura …”</>, <>Cada recepción va en una sola factura (una factura sí puede tener varias). Si está en la equivocada, en Recepciones usá “Desvincular”.</>],
          [<>“La recepción … está en la factura …” al anular</>, <>Desvinculala primero y después anulala.</>],
          [<>“La orden de compra vinculada se encuentra anulada”</>, <>Usá otra orden o cargá la factura sin vincular.</>],
          [<>“La factura está en la orden de pago …: anulá primero la orden…”</>, <>Anulá la orden de pago desde Finanzas, o confirmá anularla junto con la factura.</>],
          [<>“La factura … está anulada: no se puede pagar”</>, <>Alguien la anuló: mirá el motivo en Facturas de Compra → Ver anuladas.</>],
          [<>“Indicá el punto de venta y el número de factura…”</>, <>Copiá punto de venta y número tal cual del comprobante del proveedor.</>]
        ]} />
      </ManualPart>

      <ManualPart id="servicios" title="Servicios, gastos y mercadería: qué se recibe y qué no">
        <p style={{ marginTop: 0 }}>
          Una factura de compra pide <strong>recepción (remito)</strong> solo si tiene renglones de productos que <strong>llevan
          stock</strong> (insumos, repuestos, mercadería). Los servicios (mano de obra, calibraciones externas, fletes), los gastos
          (luz, internet, software, alquiler) y los renglones sin producto no se reciben: la factura queda como
          <strong> “Sin recepción (servicio o gasto)”</strong> y solo falta pagarla.
        </p>
        <Steps>
          <Step title="Al dar de alta un producto, elegí bien el tipo.">
            Mercadería o insumo: tipo <em>Producto</em>, <em>Repuesto</em> o <em>Materia prima</em> con “Controla stock”. Mano de obra,
            fletes, abonos y gastos: tipo <em>Servicio</em> (no lleva stock). Ante la duda: ¿se guarda en un depósito? Entonces lleva stock.
          </Step>
          <Step title="En la factura de compra, los gastos pueden ir sin producto.">
            Para luz, teléfono o software alcanza con la descripción y el rubro de gasto; no hace falta elegir un producto.
          </Step>
          <Step title="Factura mixta (repuestos + mano de obra): “📦 Recibir Mercadería” ofrece solo los repuestos.">
            Aunque el remito incluya la mano de obra, los servicios no suman existencias.
          </Step>
          <Step title="Si ves el aviso “N productos de compras nunca se recibieron”, revisalos.">
            Arriba del listado de facturas aparece cuando hay productos que llevan stock, se facturaron y nunca se recibieron: casi
            siempre son gastos o servicios dados de alta como mercadería. Tocá “Ver cuáles”, entrá a cada uno y cambiá el tipo a
            <em> Servicio</em> (o sacale “Controla stock”). Sus facturas dejan de pedir recepción al instante.
          </Step>
        </Steps>
        <Tip>Si un producto sí es mercadería pero nunca se recibió, no lo cambies: registrá la recepción (o vinculá la que ya existe) para que el stock quede bien.</Tip>
      </ManualPart>

      <ManualPart id="estados" title="10. Qué significa cada estado">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Solicitudes:</strong> Pendiente de Aprobación, Aprobada, En Orden de Compra, Rechazada.</li>
          <li><strong>Órdenes de compra:</strong> Borrador, Enviada a Proveedor, Recepción Parcial, Recibida Completa, Anulada.</li>
          <li><strong>Recepciones:</strong> Sin factura, Facturada, Anulada.</li>
          <li><strong>Facturas de compra:</strong> Pendiente, Pago Parcial, Pagada, Anulada; y en stock: Stock Recibido, Recibida en parte, Recepción Pendiente (tiene renglones de productos que llevan stock) o Sin recepción (servicio o gasto).</li>
        </ul>
      </ManualPart>
    </HelpManual>
  );
}
