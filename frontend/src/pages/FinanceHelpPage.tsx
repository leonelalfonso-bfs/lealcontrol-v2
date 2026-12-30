import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve y quién puede hacer qué" },
  { id: "puesta-en-marcha", title: "Puesta en marcha (una sola vez)" },
  { id: "cobros", title: "Cobrar a un cliente" },
  { id: "pagos", title: "Pagar a un proveedor" },
  { id: "cheques", title: "Cartera de cheques" },
  { id: "bancos", title: "Bancos, extractos y conceptos" },
  { id: "retenciones", title: "Retenciones de Ganancias" },
  { id: "cuentas", title: "Cuentas corrientes" },
  { id: "cashflow", title: "Disponibilidad y cash flow" },
  { id: "problemas", title: "Cuando el sistema no te deja" }
];

/** Ayuda de Finanzas: manual de instrucciones de cobros, pagos, cheques y bancos. */
export function FinanceHelpPage() {
  return (
    <HelpManual
      eyebrow="FINANZAS · MANUAL"
      title="Ayuda de Finanzas"
      intro="Cómo registrar cobros y pagos, manejar los cheques, importar los extractos del banco y tener al día las cuentas corrientes de clientes y proveedores."
      sections={SECTIONS}
      actions={<><Link to="/finanzas/cobranzas" className="btn">Registrar cobro</Link><Link to="/finanzas/cuenta-corriente" className="btn btn-outline">Cuentas corrientes</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve y quién puede hacer qué">
        <p style={{ margin: 0 }}>
          Finanzas registra <strong>lo que entra</strong> (recibos de cobro) y <strong>lo que sale</strong> (órdenes de pago), los <strong>cheques</strong> en cartera,
          las <strong>cuentas bancarias y cajas</strong> con sus extractos, y calcula las <strong>cuentas corrientes</strong> y el <strong>cash flow</strong>.
        </p>
        <ul style={{ margin: 0 }}>
          <li>Para entrar a Finanzas hace falta el permiso <strong>Importes y saldos</strong>.</li>
          <li><strong>Cargar</strong>: registra cobros, pagos, cheques y movimientos. <strong>Aprobar</strong>: además anula, deposita cheques y concilia.</li>
        </ul>
      </ManualPart>

      <ManualPart id="puesta-en-marcha" title="2. Puesta en marcha (una sola vez)">
        <Steps>
          <Step title="Cuentas: Finanzas → Disponibilidad → “+ Nueva cuenta”.">
            Una por cada banco, caja, billetera virtual o inversión. Elegí si se lleva <em>con extracto bancario (CSV)</em> o <em>manual</em> (movimientos uno a uno).
          </Step>
          <Step title="Conceptos y reglas: Finanzas → Conceptos y reglas.">
            Los conceptos clasifican cada movimiento (alquiler, sueldos, impuestos…). Las reglas los reconocen solos por el texto del extracto (“contiene”, “comienza con”…).
          </Step>
          <Step title="La cuenta para transferencias que sale en las facturas se elige en Configuración → Cobros y bancos." />
        </Steps>
      </ManualPart>

      <ManualPart id="cobros" title="3. Cobrar a un cliente">
        <Steps>
          <Step title="Desde la factura (“💵 Cobrar”) o en Finanzas → Recibos de cobro.">La pantalla “Registrar cobro” tiene tres preguntas.</Step>
          <Step title="1. ¿Quién pagó? Elegí el cliente." />
          <Step title="2. ¿Cómo pagó? Agregá los medios: transferencia, efectivo, cheque (“+ Cargar un cheque nuevo” o uno ya cargado) y retenciones que te hicieron (Ganancias, Ingresos Brutos…)." />
          <Step title="3. ¿Qué cancela? El importe se aplica solo a las facturas pendientes, en orden; podés ajustarlo a mano o “Volver a aplicar automáticamente”. Lo que sobra queda a cuenta." />
          <Step title="Revisá el resumen y guardá: se emite el recibo y la factura queda cobrada (o con cobro parcial)." />
          <Step title="Para mandarlo, abrí el recibo y tocá “📄 PDF / enviar por mail”.">
            Sale de la casilla de administración aunque no la leas: la respuesta la sigue el área. Abajo queda anotado quién lo mandó, cuándo y a quién. Un recibo anulado no se puede enviar.
          </Step>
        </Steps>
        <Tip>
          Si el cliente pagó en dólares, elegí “Pagó en: Dólares” y completá la “Cotización del día” (sugiere la del BNA). Con esa cotización
          Contabilidad lo pasa a pesos y registra la diferencia contra la cotización de la factura.
        </Tip>
        <h3>Anticipos y señas</h3>
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>Lo que quedó a cuenta aparece en <strong>Finanzas → Cuentas corrientes</strong>, dentro de la cuenta del cliente o proveedor, en “Anticipos”.</li>
          <li>Cuando exista la factura, tocá <strong>“Aplicar a facturas”</strong>, elegí cuánto va a cada una y guardá. No hace falta otro recibo ni otra orden de pago: la plata ya entró o salió.</li>
          <li>Si te equivocaste, <strong>“Quitar”</strong> pide el motivo y deja el importe a cuenta otra vez.</li>
          <li>Un anticipo en pesos contra una factura en dólares toma la cotización del día en que se cobró o pagó; la diferencia con la factura queda a documentar.</li>
          <li>Una seña no se puede aplicar a una Proforma (X): esas se cobran en un recibo aparte.</li>
        </ul>
        <Tip>Un recibo mal cargado se anula con “Anular recibo” (nivel Aprobar) y la factura vuelve a quedar pendiente.</Tip>
      </ManualPart>

      <ManualPart id="pagos" title="4. Pagar a un proveedor">
        <Steps>
          <Step title="Desde la factura de compra (“💳 Pagar”) o en Finanzas → Órdenes de pago → “💳 + Nueva Orden de Pago”." />
          <Step title="1. Proveedor y fecha." />
          <Step title="2. Facturas a cancelar: marcalas (o “✓ Imputar todas”).">
            Aparecen solo las del proveedor con saldo pendiente; el monto propuesto es lo que falta pagar (en un pago parcial, el saldo
            figura debajo del total).
          </Step>
          <Step title="3. Medios de pago: “+ Transferencia”, “+ Cheque Propio”, “+ Cheque Cartera” (endosar uno recibido), “+ Efectivo” o “+ Retención” (Ganancias, IIBB, SUSS).">
            Cada transferencia necesita su cuenta y su cartera (concepto de egreso).
          </Step>
          <Step title="4. Resumen: los medios tienen que alcanzar para lo imputado. Si se paga de más (por ejemplo, una transferencia mayor que la factura), el sobrante queda a cuenta del proveedor y se aplica después a otro comprobante: ver “Anticipos y señas”. Guardá, tocá “🖨️ Imprimir OP” y bajala con “📥 Descargar PDF”, o mandala con “✉️ Enviar por Email”.">
            El mail sale de la casilla de administración, con la orden en PDF y, si llevó retención de Ganancias, el certificado. El texto se
            revisa antes de enviar, y abajo de la orden queda cuándo y a quién se mandó.
          </Step>
        </Steps>
        <h3>Facturas en dólares</h3>
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>Se pueden pagar <strong>en pesos</strong> o en dólares (“Moneda del pago”). En pesos se usa la <strong>cotización del día del pago</strong>: viene la del Banco Nación (divisa vendedor del día anterior) y se puede cambiar por la acordada.</li>
          <li>Si esa cotización es distinta a la de la factura, la diferencia queda <strong>a documentar</strong> en la cuenta corriente del proveedor: si el dólar subió, el proveedor manda una nota de débito; si bajó, una de crédito.</li>
          <li>Cuando llega la nota: cargala en Compras y, en la cuenta corriente, tocá <strong>“Vincular ND/NC del proveedor”</strong>. No hay que pagarla aparte: ya está incluida en el pago.</li>
          <li>Excepción: si acordaron no hacer nota, <strong>“Cerrar sin nota”</strong> pide el motivo y guarda quién lo hizo. Se puede reabrir. Avisale al estudio: el asiento de esa diferencia se carga a mano.</li>
        </ul>
        <p style={{ marginBottom: 0 }}>Una orden anulada sigue en el listado, con quién la anuló y por qué, y no suma en los totales.</p>
      </ManualPart>

      <ManualPart id="cheques" title="5. Cartera de cheques">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Para encontrar un cheque</strong>: buscá por número, cliente o proveedor, titular, banco o importe, y acotá por vencimiento (desde / hasta) o por estado; “Falta el recibo” (o “Falta la orden de pago”) deja solo los que tenés que completar, y “Pendientes”, los que falta cobrar o pagar. La lista empieza por los que falta completar, sigue con los pendientes por vencimiento y deja al final los terminados. En <strong>“Vinculado a”</strong> se ve el recibo o la orden de pago, sus facturas y el movimiento del banco; al tocarlos se abren. Arriba de la lista se ven la cantidad y el total. <strong>📥 Descargar Excel</strong> baja lo que está en pantalla, con los filtros puestos.</li>
          <li>Los cheques recibidos en un cobro entran solos a la <Link to="/finanzas/echeqs">Cartera de cheques</Link>. También se pueden importar (“⇧ Importar recibidos / emitidos”).</li>
          <li><strong>Cheques recibidos</strong>: en la columna “Recibido de (cliente)” se elige qué cliente lo entregó (al cargarlo a mano o importarlo, si el CUIT coincide con un único cliente, se asigna solo). Si vino en un recibo de cobro, el cliente es el del recibo.</li>
          <li><strong>El recibo y la orden de pago mandan.</strong> Un cheque recibido que no entró por un recibo de cobranza (por ejemplo, uno importado del banco o cargado a mano) no se puede depositar ni endosar: en su lugar aparece <strong>Hacer recibo</strong>, que abre el cobro con ese cheque ya cargado. Lo mismo con los emitidos: el débito del banco se concilia con el cheque recién cuando el cheque está en una orden de pago.</li>
          <li><strong>Depositar</strong>: elegís la cuenta bancaria y la fecha; queda “Depositado”. Al importar el extracto, el crédito se empareja solo y el cheque pasa a <strong>Acreditado</strong>. Si lo depositaste sin marcarlo, en la bandeja de conciliación el crédito ofrece <strong>“Es un cheque de cartera depositado…”</strong> con los cheques en cartera del mismo importe que ya están en un recibo.</li>
          <li><strong>Deshacer depósito</strong> (nivel Aprobar): mientras el banco no lo acreditó, borra el ingreso anotado y el cheque vuelve a cartera.</li>
          <li>Un cheque entra en un solo recibo, por su importe exacto. Un recibo no se puede anular mientras su cheque esté depositado, acreditado o entregado a un proveedor: primero se deshace ese paso.</li>
          <li><strong>Endosar</strong>: abre una orden de pago con el cheque como “Cheque Cartera”; elegís el proveedor e imputás las facturas. El cheque queda “Endosado” a ese proveedor. En la orden solo se listan los cheques que entraron por un recibo.</li>
          <li><strong>Rechazar</strong> (las facturas que cancelaba vuelven a quedar pendientes y, si estaba depositado, se descuenta de la cuenta con los gastos) o <strong>Anular</strong>.</li>
          <li><strong>Cheques emitidos</strong> (cargados a mano o importados del home banking): en la columna “Entregado a (proveedor)” se elige a quién se le dio. Al importar, si el CUIT del beneficiario coincide con un único proveedor, se asigna solo.</li>
          <li>Con el proveedor asignado aparece <strong>Orden de pago</strong>: abre la orden con ese proveedor y el cheque ya cargado como medio de pago; solo falta imputar las facturas. Un cheque entra en una sola orden, y desde ahí el proveedor es el de la orden.</li>
          <li><strong>Cuando el banco debita un cheque emitido no se hace otra orden de pago</strong>: la orden ya se hizo al entregarlo. En la cuenta bancaria (o en Conciliación) tocá <strong>“🎫 Es un cheque”</strong> en el débito, elegí el cheque y “Vincular cheque”. El cheque pasa de Emitido a <strong>Debitado</strong> y el movimiento queda conciliado con su orden. El botón aparece si el importe es el mismo y el cheque está en una orden de pago.</li>
          <li>¿Elegiste el cheque equivocado? Tocá <strong>Desvincular</strong> en el movimiento de la cuenta o en la Cartera de cheques. El emitido vuelve a Emitido y el recibido a cartera (o a Depositado, junto con los demás del mismo depósito); el movimiento queda libre y la orden de pago o el recibo no cambian.</li>
          <li>Si se anula la orden de pago de un cheque ya debitado, el cheque vuelve a Emitido y el movimiento del banco queda libre para vincularlo de nuevo.</li>
          <li>Los avisos personales muestran los cheques próximos a depositar.</li>
        </ul>
      </ManualPart>

      <ManualPart id="bancos" title="6. Bancos, extractos y conceptos">
        <Steps>
          <Step title="En Bancos y cajas, abrí la cuenta y tocá “Importar extracto”: elegí el archivo tal como lo bajaste del home banking.">
            Los extractos de <strong>Galicia</strong> (CSV de movimientos), <strong>Santander</strong> (CSV de movimientos),{" "}
            <strong>BBVA</strong> (Excel “Movimientos.xls” o CSV) y <strong>Credicoop</strong> (CSV “saldos_y_movimientos”) se reconocen solos, sin mapear columnas. Además de la fecha y el importe, guardan
            la contraparte de cada transferencia (nombre y CUIT) y el código de operación del banco: con el CUIT, el movimiento ya queda
            sugerido para el proveedor o cliente que lo tenga cargado.
          </Step>
          <Step title="Los movimientos “Pendiente” del Galicia (por ejemplo, un echeq en proceso) no se importan.">
            El banco los muestra con fecha y saldo provisorios; entran cuando los impute, en el próximo extracto. Dos
            movimientos iguales en días distintos (por ejemplo, dos suscripciones a un fondo por el mismo importe) son dos: entran los dos.
          </Step>
          <Step title="Si un movimiento quedó dos veces: “Es un duplicado” (nivel Aprobar).">
            El botón aparece cuando hay otro renglón del extracto con el mismo importe en esos días. Antes fijate en el banco que la operación figure una sola vez:
            dos movimientos iguales también pueden ser reales. Pide el motivo y queda en el historial de cambios.
          </Step>
          <Step title="“♻ Reiniciar extracto” borra lo importado de la cuenta para volver a cargarlo desde cero.">
            Antes de confirmar muestra cuántos movimientos se borran, deja corregir el saldo inicial de la cuenta (el saldo del banco antes
            del primer renglón que vas a cargar) y pide escribir el nombre de la cuenta. Los que tienen un cobro, pago,
            cheque o transferencia vinculado quedan como pendientes de banco y se emparejan solos al reimportar; recibos, órdenes de pago,
            cheques y asientos no se tocan. Se pierden las clasificaciones hechas a mano de los que se borran. Después se puede volver a
            subir el mismo archivo.
          </Step>
          <Step title="“🗑 Borrar cuenta” (dentro de la cuenta, cuando no tiene movimientos) la elimina, por ejemplo una creada de más.">
            Solo se puede si no tiene movimientos, extractos, cheques, recibos, órdenes de pago, lotes, rendiciones ni fondos FCI; si tiene
            algo, el sistema dice qué. Se van con ella su perfil de importación, sus reglas propias y la cuenta contable asignada.
          </Step>
          <Step title="“⚠ Reiniciar Compras y Finanzas” (solo administradores, en Bancos y Cajas) borra todo lo operativo para recargarlo desde cero.">
            Borra las operaciones de Compras, los comprobantes de venta sin autorización fiscal y las operaciones de Tesorería,
            incluidas transferencias entre cuentas y rendiciones. Revierte los asientos y el stock de las operaciones borradas.
            Conserva las compras constatadas por ARCA con las recepciones, órdenes y comprobantes importados vinculados,
            y las ventas autorizadas o con resultado fiscal pendiente. Conserva también presupuestos, pedidos, remitos y datos maestros.
            Las cuentas y billeteras se conservan con saldo cero, junto con sus reglas, conceptos y numeración.
            La vista previa muestra el alcance y pide escribir BORRAR COMPRAS Y FINANZAS. Si el próximo extracto empieza con saldo,
            usá “♻ Reiniciar extracto” para cargarlo antes de importar.
          </Step>
          <Step title="Columnas “Saldo sistema” y “Saldo extracto”: en cada renglón, el saldo que calcula el sistema y el que informa el banco.">
            En verde coinciden; en rojo hay diferencia (pasá el mouse para verla). La primera diferencia de la lista, de abajo hacia arriba, marca
            el movimiento a revisar: uno que falta, uno duplicado o un movimiento manual que el banco no tiene.
          </Step>
          <Step title="Otro banco: la primera vez mapeá las columnas (fecha, descripción, importe o débito/crédito) y guardá el perfil; los próximos extractos se leen solos.">
            Hay una plantilla para descargar si el banco no exporta CSV. Un mismo archivo no se importa dos veces.
          </Step>
          <Step title="Al importar, cada movimiento se clasifica: primero por las reglas de la empresa (Conceptos y reglas) y, si ninguna lo reconoce, por los textos del banco.">
            Se reconocen solos el impuesto a los débitos y créditos, SIRCREB, IVA y percepciones, comisiones e intereses del banco,
            suscripciones y rescates de fondos (FIMA), transferencias entre cuentas propias y acreditación de haberes. Con el CUIT de la transferencia queda sugerido el
            proveedor o cliente.
          </Step>
          <Step title="Finanzas → Conciliación bancaria → elegí la cuenta: aparece cada movimiento del extracto sin vincular con su acción sugerida.">
            <ul style={{ margin: "4px 0 0" }}>
              <li><strong>Conciliar con una orden de pago o un recibo</strong> del sistema: mismo importe, hasta 5 días de diferencia; si hay varios, el del mismo CUIT y la fecha más cercana.</li>
              <li><strong>Paga varias juntas</strong>: una transferencia que cancela de 2 a 5 órdenes de pago (o recibos) del mismo CUIT que suman su importe.</li>
              <li><strong>Cheques emitidos</strong>: el débito “Echeq … Nro. N” (o “Cheque … Nro. N”) se vincula solo con el cheque emitido N de la cartera, si el importe coincide. Si el banco solo dice que es un cheque, lo busca por el comprobante o toma el único de ese importe. Si no lo nombra (cheque físico, clearing), en el débito aparece <strong>“Es un cheque emitido…”</strong> con los cheques entregados sin debitar del mismo importe: elegís el que corresponde y se confirma con el resto. El cheque pasa a <strong>Debitado</strong> y el débito queda vinculado a su orden de pago.</li>
              <li><strong>Transferencias entre cuentas propias</strong> (de un banco a otro, a la caja o a una billetera de viáticos): en el movimiento elegís <strong>“Transferencia a cuenta propia…”</strong> (o “desde”, si es un crédito) y la otra cuenta. Al confirmar, el movimiento queda conciliado y en la otra cuenta se registra la otra punta; si es un banco, se concilia después con su propio extracto. Si el CUIT del movimiento es el de un empleado con billetera de viáticos, la bandeja lo sugiere sola.</li>
              <li><strong>Gasto o impuesto del banco</strong>: ya clasificado, solo falta confirmarlo.</li>
              <li><strong>Inversión (FCI)</strong>: suscripciones y rescates de fondos (ej. FIMA). Al confirmarlos quedan conciliados; la tenencia y el rendimiento se ven en Fondos de inversión.</li>
              <li><strong>Crear orden de pago / recibo</strong>: el CUIT es de un proveedor o cliente cargado; el botón abre la orden de pago o el recibo con el proveedor, el importe y el movimiento del banco ya elegidos. En la orden de pago quedan propuestas las facturas pendientes que suman el importe (una o hasta cuatro): revisalas antes de guardar.</li>
              <li><strong>Sin identificar</strong>: crear la orden de pago o el recibo a mano, o una regla en Conceptos y reglas para que la próxima vez se reconozca solo.</li>
            </ul>
          </Step>
          <Step title="Usá la casilla del encabezado para tildar o destildar las sugerencias del filtro actual.">
            En “Todos” abarca todas las sugerencias seleccionables de la cuenta. Las selecciones de otros filtros se conservan y se incluyen al confirmar.
          </Step>
          <Step title="Revisá las sugerencias tildadas (podés destildar las que no correspondan) y tocá “✓ Confirmar”: se concilian todas juntas." />
          <Step title="¿A qué corresponde un movimiento? Está en la cuenta, en la columna “Estado / Vinculado a”.">
            Muestra la orden de pago o el recibo, el cliente o proveedor, cada factura con su importe y el cheque o la otra cuenta; todo se abre con
            un clic. “A cuenta” es la parte que no se aplicó a ninguna factura: se aplica desde Cuentas corrientes. El buscador también encuentra
            por número de factura, orden, recibo o nombre.
          </Step>
          <Step title="El movimiento dice “Cerrado sin pago ni cobro” y la factura sigue impaga: se confirmó como gasto.">
            Tocá <strong>“✏️ Cambiar”</strong>, elegí “Pago a proveedor” (o “Cobro de cliente”) y registrá la orden o el recibo con esa factura. El
            filtro “Cerrados sin pago ni cobro” los muestra todos juntos.
          </Step>
          <Step title="“Pendiente banco” registrado después de importar el extracto: se une solo con su renglón.">
            Un cobro, un pago o un depósito de cheque queda “Pendiente banco” hasta que aparece en el extracto. Si el renglón del
            banco ya estaba importado (aunque lo hayas clasificado a mano), al registrar el documento se unen solos y queda un solo
            movimiento conciliado, con el concepto y el vínculo al recibo, pago o cheque. Se une con certeza: el número de cheque
            presente en el renglón del banco (un cheque diferido puede acreditarse hasta 60 días después del depósito), o un único
            renglón del mismo tipo, importe y fecha cercana (±5 días). Para lo que quedó separado de antes, en la cuenta tocá
            <strong> “🔗 Buscar parejas pendientes”</strong>: muestra qué va a unir antes de hacerlo. Lo dudoso (por ejemplo, dos
            renglones iguales) se une a mano con <strong>🔗</strong> en el renglón del banco, eligiendo uno o varios pendientes
            que sumen su importe (varios cheques de un mismo depósito).
          </Step>
        </Steps>
        <Tip>Una cuenta manual se carga con “+ Cargar movimiento”. Una “+ Expectativa manual” anota algo que va a entrar o salir y se empareja sola al importar el extracto.</Tip>
      </ManualPart>

      <ManualPart id="retenciones" title="6 bis. Retenciones de Ganancias (RG 830)">
        <Steps>
          <Step title="Una vez: Finanzas → Retenciones de Ganancias → tildá “La empresa es agente de retención” y la fecha desde la que retiene.">
            Antes, confirmá con el estudio los regímenes (código de SICORE, mínimo no sujeto del mes, alícuotas y retención mínima)
            contra el Anexo VIII vigente de la RG 830. Vienen cargados 078 (bienes) y 094 (servicios); se pueden editar y agregar otros.
          </Step>
          <Step title="Para cada proveedor al que se le retiene: condición (inscripto, no inscripto, monotributista, exento) y régimen.">
            Monotributistas y exentos no tienen retención. Si el proveedor presenta un certificado de exclusión de ARCA, cargá la fecha
            hasta la que vale: hasta ese día no se retiene. Los proveedores sin condición cargada no tienen retención.
          </Step>
          <Step title="En la orden de pago, al elegir el proveedor y las facturas, la retención se calcula sola y aparece como medio de pago “Retención”.">
            Base: lo pagado sin IVA ni percepciones (cada factura en proporción a su neto). Inscripto: los pagos del mes al mismo
            proveedor y régimen se suman, se resta el mínimo no sujeto, se aplica la alícuota y se descuenta lo ya retenido en el mes;
            si da menos que la retención mínima, no se retiene (y el pago igual acumula). No inscripto: alícuota sobre el pago, sin mínimo.
            Ajustá la transferencia por el neto. Al guardar, el sistema la vuelve a calcular: si no coincide, avisa cuánto corresponde.
          </Step>
          <Step title="Retenciones de Ganancias → “Certificado” en cada retención: bajalo con “📥 Descargar PDF” y mandáselo al proveedor con la orden de pago." />
          <Step title="Para presentar: elegí el período (quincena o mes) → “⬇️ Archivo SICORE” → en SICORE, importá el archivo con el formato estándar.">
            Lleva una retención por renglón: orden de pago, impuesto 217, régimen, base, fecha, condición, importe retenido y CUIT. Si a
            un proveedor le falta el CUIT, el sistema avisa antes de generar el archivo. El total a depositar figura al pie del listado.
          </Step>
          <Step title="Si se anula la orden de pago, su retención se anula: deja de acumular en el mes y no va a SICORE." />
        </Steps>
      </ManualPart>

      <ManualPart id="sufridas" title="6 ter. Retenciones y percepciones sufridas (Convenio Multilateral · SIFERE)">
        <Steps>
          <Step title="Una vez: Finanzas → Retenciones y percepciones sufridas → elegí la jurisdicción de las percepciones de IIBB.">
            Es la que se usa para las percepciones de IIBB de las facturas de compra que no tengan otra elegida (en general, la
            provincia del proveedor que percibe). Se puede cambiar factura por factura en el detalle.
          </Step>
          <Step title="Al registrar un recibo de cobro con medio “Retención” de IIBB, elegí la jurisdicción (901 CABA, 902 Buenos Aires, 921 Santa Fe…).">
            Cargá también el número de certificado (por ejemplo 0001-00012345): de ahí salen la sucursal y el número de constancia
            que pide SIFERE. Las retenciones de Ganancias, IVA y SUSS se listan igual, para controlar, pero no van a SIFERE.
          </Step>
          <Step title="Las percepciones de IIBB e IVA salen solas de las facturas de compra; las notas de crédito restan." />
          <Step title="Lo que cobra el banco (SIRCREB y percepción de IVA) aparece cuando el extracto se importa y se clasifica en la conciliación.">
            Es solo para control: las recaudaciones bancarias se toman en SIFERE desde el padrón de SIRCREB y no se exportan.
          </Step>
          <Step title="Elegí el período → revisá los totales por impuesto y jurisdicción → completá las jurisdicciones que falten en el detalle.">
            Si falta una jurisdicción o el CUIT de un agente, el aviso de arriba dice cuál y los archivos no se generan hasta corregirlo.
          </Step>
          <Step title="“⬇️ SIFERE retenciones” y “⬇️ SIFERE percepciones” → en SIFERE WEB, importá cada archivo en la declaración jurada del mes." />
        </Steps>
      </ManualPart>

      <ManualPart id="lotes" title="6 quater. Pagos por archivo (Interbanking)">
        <Steps>
          <Step title="Una vez por cuenta: Finanzas → Pagos por archivo → elegí la cuenta bancaria → cargá su CBU → “Guardar CBU”.">
            Es la cuenta que se debita. El sistema controla los dígitos verificadores del CBU.
          </Step>
          <Step title="Emití las órdenes de pago como siempre, con medio “Transferencia” desde esa cuenta.">
            Quedan pendientes de banco y aparecen en “Transferencias pendientes”.
          </Step>
          <Step title="Si a un proveedor le falta el CBU, cargalo ahí mismo en su renglón → “Guardar”. Queda guardado para los próximos pagos." />
          <Step title="Tildá las transferencias, elegí la fecha de pago y si el débito es consolidado → “Generar lote”.">
            Se descarga el archivo con el diseño de Interbanking por CBU (TEF a proveedores). “Débito consolidado” tiene que
            coincidir con lo que elijas en Interbanking al confeccionar la transferencia. Una transferencia que ya está en un
            lote no se ofrece de nuevo.
          </Step>
          <Step title="En Interbanking: Transferencias → importar archivo → tipo Proveedores, por CBU → revisá y enviá a firmar.">
            Si hay que corregir algo, anulá el lote en el sistema: sus transferencias vuelven a quedar disponibles.
          </Step>
          <Step title="Cuando importes el extracto, la conciliación reconoce el débito del lote consolidado y propone las órdenes de pago juntas.">
            Si el débito no es consolidado, cada transferencia se concilia sola por importe y CUIT, como cualquier pago.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="fondos" title="6 quinquies. Fondos comunes de inversión (FCI)">
        <Steps>
          <Step title="En el home banking de Galicia: Inversiones → Fondos → Movimientos → elegí el período y descargá el Excel (uno por moneda).">
            Trae el número de operación, el fondo, las fechas, el tipo (agregar o retirar), el importe, las cuotapartes, su valor y el estado.
          </Step>
          <Step title="Finanzas → Fondos comunes de inversión → “📥 Importar movimientos de fondos” → elegí el archivo.">
            Cada fondo se crea solo la primera vez. Se puede volver a importar un período: no duplica y actualiza las operaciones
            que estaban pendientes.
          </Step>
          <Step title="Una vez por fondo: elegí la cuenta bancaria y cargá la tenencia inicial → “Guardar”.">
            La tenencia inicial son las cuotapartes que había el día anterior a la primera operación importada, con lo que costaron
            (o su valuación de ese día). Sin ella la tenencia puede dar negativa, porque faltan las suscripciones anteriores. Lo más simple es usar la “Posición al …” del resumen de la cuenta
            comitente: cuotapartes, esa fecha en “al día” y el saldo valorizado como costo. Solo suman las operaciones liquidadas después de esa fecha.
          </Step>
          <Step title="La valuación usa el último valor de cuotaparte importado; si querés valuar a otra fecha, cargá el valor del día.">
            Rendimiento = valuación − aportado neto (tenencia inicial + suscripciones − rescates).
          </Step>
          <Step title="La columna “Extracto” muestra si cada suscripción o rescate figura en el extracto importado de la cuenta.">
            Se busca el mismo importe y sentido, con hasta 2 días de diferencia, en un renglón de suscripción o rescate de fondos.
            “No figura” indica que falta importar el extracto o que la operación no pasó por esa cuenta.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="viaticos" title="6 sexies. Viáticos y rendiciones de gastos">
        <Steps>
          <Step title="Una vez por empleado: Finanzas → Viáticos y rendiciones → “Nueva billetera para…” → elegí el empleado y cargá el saldo actual de su planilla.">
            La billetera es una cuenta de Finanzas del tipo Billetera vinculada al empleado de RRHH: su saldo aparece también en Disponibilidad.
          </Step>
          <Step title="¿La billetera ya estaba creada sin saldo? Tocá “Saldo inicial” en su renglón y cargá lo que el empleado tenía antes del primer movimiento.">
            Si la empresa le debía plata, va en negativo. Antes de guardar se ve cómo queda el saldo. Para corregirlo después pide el motivo, y queda registrado quién lo cambió, cuándo y de cuánto a cuánto.
          </Step>
          <Step title="Para darle viáticos: “💸 Depositar viáticos” → cuenta de origen, fecha e importe.">
            Es una transferencia entre cuentas: sale del banco y entra a la billetera. El débito del extracto se concilia como cualquier transferencia.
          </Step>
          <Step title="“＋ Rendición” abre la rendición de la semana. Elegí el vehículo (sale la patente en la planilla) y, si corresponde, la orden de servicio del viaje.">
            La rendición queda abierta: en viajes largos se va cargando día a día y se ve el saldo que quedaría al aprobarla.
          </Step>
          <Step title="“＋ Gasto” por cada comprobante: fecha, categoría (hospedaje, comida, refrigerio, combustible, taxis, ferretería, mantenimiento del vehículo u otros), proveedor, comprobante e importe.">
            En comida, refrigerio y hospedaje indicá cuántas personas cubre: el tope se multiplica. Si un gasto supera el tope de la política
            al dólar billete vendedor del Banco Nación, se marca con ⚠; se puede cargar igual (hay zonas donde el tope queda corto).
          </Step>
          <Step title="Factura A a nombre de la empresa: tiene que estar en Compras (cargada a mano o importada de Mis Comprobantes). En el gasto, elegila en “Factura en Compras”.">
            Así el crédito de IVA se toma una sola vez: al aprobar, el sistema la paga con una orden de pago desde la billetera, y queda saldada en Compras.
            Mientras falte vincular alguna, la rendición no se puede aprobar.
          </Step>
          <Step title="“✓ Aprobar”: los gastos salen de la billetera (uno por comprobante, con el concepto de su categoría) y se guarda el dólar usado para los topes.">
            Si algún gasto supera el tope, el sistema pregunta antes de aprobar. “Reabrir” devuelve los gastos a la billetera y anula los pagos de las facturas A.
          </Step>
          <Step title="“🖨️ Planilla” abre, para descargar en PDF o imprimir, la FS 7.1 901 R2: días por categoría, total rendido, anticipos de la semana, saldo, comprobantes y firmas." />
        </Steps>
      </ManualPart>

      <ManualPart id="cuentas" title="7. Cuentas corrientes">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><Link to="/finanzas/cuenta-corriente">Cuentas corrientes</Link> calcula el saldo de cada cliente (a cobrar) y proveedor (a pagar), con su detalle de comprobantes, cobros y pagos.</li>
          <li>“Ver cuenta” abre el detalle: desde ahí “Registrar cobro”, “Emitir orden de pago”, “Descargar PDF”, “✉ Email” (estado de cuenta al cliente) o “📥 Descargar Excel”.</li>
          <li>“🔄 Cuentas Mixtas” muestra a quienes son cliente y proveedor a la vez, para compensar.</li>
        </ul>
      </ManualPart>

      <ManualPart id="cashflow" title="8. Disponibilidad y cash flow">
        <p style={{ margin: 0 }}>
          <Link to="/finanzas">Disponibilidad</Link> muestra el saldo de cada cuenta y la valuación de cada fondo común de inversión. <Link to="/finanzas/cashflow">Cash flow</Link> proyecta en un calendario
          lo que va a entrar y salir: facturas por cobrar y pagar, cheques y órdenes de pago. El punto de partida son los saldos en pesos más
          los fondos comunes en pesos, porque se rescatan en el día.
        </p>
      </ManualPart>

      <ManualPart id="problemas" title="9. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“La factura … ya está cobrada / pagada” o “tiene un saldo de …”</>, <>Otra persona la registró antes, o el importe supera lo que falta. Actualizá la pantalla y revisá la cuenta corriente.</>],
          [<>“El cheque N° … está depositado: primero deshacé el depósito”</>, <>En Cartera de cheques, “Deshacer depósito”; después anulá el recibo.</>],
          [<>“Los medios de pago (…) no coinciden con el total imputado…”</>, <>Ajustá los medios o las facturas. En una orden de pago, lo que se paga de más queda a cuenta.</>],
          [<>“Elegí la cartera (concepto) para cada transferencia bancaria vinculada”</>, <>Elegí la cartera de egreso en cada transferencia.</>],
          [<>“Este movimiento ya está conciliado con un recibo u orden de pago. No se puede reclasificar.”</>, <>Es correcto: ese movimiento ya está explicado. Si fue un error, anulá el recibo o la orden de pago.</>],
          [<>“No se reconocieron las columnas…” al importar</>, <>Abrí la cuenta y usá el asistente de mapeo, o la plantilla LealControl.</>],
          [<>“Creá una cuenta bancaria primero” (cheques)</>, <>Creá la cuenta en Disponibilidad → “+ Nueva cuenta”.</>],
          [<>No veo Finanzas en el menú</>, <>Te falta el permiso Importes y saldos (Configuración → Usuarios y permisos).</>]
        ]} />
      </ManualPart>
    </HelpManual>
  );
}
