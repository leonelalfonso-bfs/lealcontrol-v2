import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "orden", title: "En qué orden configurar una empresa nueva" },
  { id: "empresa", title: "Empresa" },
  { id: "arca", title: "Facturación ARCA (certificado y punto de venta)" },
  { id: "bancos", title: "Cobros y bancos" },
  { id: "documentos", title: "Documentos" },
  { id: "numeracion", title: "Numeración" },
  { id: "comunicaciones", title: "Comunicaciones (correo)" },
  { id: "usuarios", title: "Usuarios y permisos" },
  { id: "avisos", title: "Mis avisos" },
  { id: "historial", title: "Historial de cambios" },
  { id: "respaldo", title: "Respaldo" },
  { id: "navegacion", title: "Encontrar pantallas y ordenar favoritos" },
  { id: "problemas", title: "Cuando el sistema no te deja" }
];

/** Ayuda de Configuración: manual para dejar una empresa lista para trabajar. */
export function ConfigurationHelpPage() {
  return (
    <HelpManual
      eyebrow="CONFIGURACIÓN · MANUAL"
      title="Ayuda de Configuración"
      intro="Cómo dejar la empresa lista para trabajar: datos fiscales, facturación electrónica con ARCA, cuentas, documentos, correo y quién puede hacer qué."
      sections={SECTIONS}
      actions={<Link to="/configuracion" className="btn">Ir a Configuración</Link>}
    >
      <ManualPart id="orden" title="1. En qué orden configurar una empresa nueva">
        <Steps>
          <Step title="Empresa: logo, datos fiscales, domicilio y contacto." />
          <Step title="Facturación ARCA: punto de venta y certificado digital." />
          <Step title="Cobros y bancos: la cuenta para transferencias." />
          <Step title="Documentos: estilo y textos de presupuestos, remitos, órdenes de compra y facturas." />
          <Step title="Comunicaciones: la casilla de correo para enviar facturas y presupuestos." />
          <Step title="Usuarios y permisos: dar de alta a cada persona con su perfil." />
        </Steps>
        <Tip>La Configuración la maneja quien tiene el nivel Administrar. Los cambios se guardan por sección.</Tip>
      </ManualPart>

      <ManualPart id="empresa" title="2. Empresa">
        <p style={{ margin: 0 }}>
          Logo, razón social y nombre de fantasía, CUIT, condición frente al IVA, Ingresos Brutos, inicio de actividades, domicilio fiscal, teléfono, correo y web.
          El logo (y las fotos de productos) se achican solos al subirlos: viajan en cada inicio de sesión y en cada presupuesto.
          Salen en facturas, presupuestos, remitos y demás documentos. Tocá guardar al terminar.
        </p>
      </ManualPart>

      <ManualPart id="arca" title="3. Facturación ARCA (certificado y punto de venta)">
        <Steps>
          <Step title="Punto de venta de este sistema.">
            En ARCA creá un punto de venta para facturación por web service y cargá ese número en “Punto de venta de este sistema” → “Guardar punto de venta”.
            Tiene que ser exclusivo de este sistema: si lo usás también desde otro lado, la numeración se cruza.
          </Step>
          <Step title="Elegí el ambiente: 🧪 Homologación (pruebas) o 🚀 Producción real, el CUIT asociado al certificado y un alias (por ejemplo “LealControl”)." />
          <Step title="Paso 1 — “📥 Generar y descargar archivo de consulta”.">
            Se descarga el <strong>.csr</strong> y la clave privada queda guardada en el servidor.
            Subí el .csr en ARCA: en producción, <em>Administrador de Certificados Digitales</em>; en homologación, <em>WSASS</em>. ARCA te da el <strong>.crt</strong>.
          </Step>
          <Step title="En ARCA → Administrador de Relaciones, asociá el certificado a “Facturación electrónica” (wsfe) y a “Constancia de Inscripción” (ws_sr_constancia_inscripcion)." />
          <Step title="Paso 2 — “📄 Seleccionar archivo .CRT” y “🔐 Guardar configuración ARCA”." />
          <Step title="Paso 3 — “🔎 Probar certificado y servicios ARCA”.">Cada prueba sale con ✓ o ✗ y el detalle de qué falta.</Step>
          <Step title="Paso 4 — “Consultar último autorizado”: muestra el último número de Factura A y B en ARCA para ese punto de venta." />
        </Steps>
        <Tip warn>
          Generar otro archivo de consulta reemplaza la clave privada guardada y borra el certificado actual: hacelo solo si vas a cargar un certificado nuevo.
          La emisión real en producción, además, la habilita el administrador del sistema para cada empresa.
        </Tip>
      </ManualPart>

      <ManualPart id="bancos" title="4. Cobros y bancos">
        <p style={{ margin: 0 }}>
          La cuenta para transferencias (banco, CBU de 22 dígitos, alias y titular) que sale en las facturas.
          Es obligatoria para emitir Factura de Crédito Electrónica, porque se informa a ARCA.
        </p>
      </ManualPart>

      <ManualPart id="documentos" title="5. Documentos">
        <p style={{ margin: 0 }}>
          Estilo visual (modelo de diseño y color de acento) y los textos fijos de cada plantilla: presupuesto, remito, orden de compra y factura
          (condiciones, garantía, datos bancarios, anexo técnico con fotos…). “Restaurar textos de fábrica” vuelve a los textos originales.
        </p>
      </ManualPart>

      <ManualPart id="numeracion" title="6. Numeración">
        <p style={{ marginTop: 0 }}>
          <Link to="/configuracion/numeracion">Configuración → Numeración</Link> dice con qué número sigue cada documento: presupuestos, pedidos, remitos, compras,
          transferencias, recibos, órdenes de pago, retenciones y rendiciones. Sirve para continuar la numeración del sistema anterior.
        </p>
        <Steps>
          <Step title="Buscá el último número que usaste en el otro sistema." />
          <Step title="Tocá “Cambiar” y poné el siguiente.">En los remitos va también el punto de venta. Si el último fue 0003-00001234, cargá 3 y 1235.</Step>
          <Step title="Guardá y revisá “El próximo va a ser”.">Si te equivocaste, volvé a cambiarlo antes de cargar otro documento.</Step>
        </Steps>
        <Tip>El sistema no deja poner un número que ya existe, y borrar o anular un documento no libera el suyo. Las facturas A, B y C las numera ARCA. Cada cambio queda en el Historial.</Tip>
      </ManualPart>

      <ManualPart id="comunicaciones" title="7. Comunicaciones (correo)">
        <Steps>
          <Step title="En “Agregar cuenta”, elegí el proveedor y cargá la casilla.">
            <strong>Gmail</strong>: con una <em>contraseña de aplicación</em> (no la contraseña normal) o conectando con Google (OAuth).
            <strong> Microsoft</strong>: se conecta por OAuth. Para otros, servidor y puerto IMAP y SMTP.
          </Step>
          <Step title="“Uso de la casilla”: Comercial, Servicios, Administración, Metrología, RRHH o Gerencia.">
            Se propone según la dirección (rrhh@, admin@…) y se puede cambiar. La IA lee solo las comerciales. Un mismo mail recibido
            en dos casillas de distinto uso queda en las dos, como conversaciones separadas. Las casillas las configura quien tiene
            “Configuración y usuarios”.
          </Step>
          <Step title="“Quién la lee”: según el área, o solo las personas que elijas.">
            Según el área: <strong>Comercial y Servicios</strong>, quienes ven Ventas; <strong>Administración</strong>, Finanzas o Compras;
            <strong> Metrología</strong>, Metrología o Calidad; <strong>RRHH</strong>, RRHH; <strong>Gerencia</strong>, Configuración y usuarios.
            Con <strong>personas elegidas</strong> no importan los módulos: alguien de administración puede facturar sin leer ventas@, y un técnico
            puede leer servicios@ sin vender. Cada persona necesita además el permiso <strong>Comunicaciones</strong> para abrir la bandeja.
            A los demás no les aparece en la bandeja ni en la ficha del cliente. Queda anotado quién cambió los lectores y cuándo.
          </Step>
          <Step title="“De qué casilla sale cada documento”: presupuestos, pedidos, remitos, facturas, recibos, órdenes de pago y estados de cuenta.">
            Si no elegís nada, los presupuestos, pedidos y remitos salen de la casilla comercial, y las facturas, los recibos, las órdenes de pago y los estados de cuenta, de la de
            administración. Salen de ahí <strong>lo mande quien lo mande</strong>, aunque no lea esa casilla: la respuesta la sigue el área.
            Al enviar se puede cambiar solo por otra casilla que esa persona lea. En el documento, “Enviado por mail” muestra quién lo mandó, cuándo,
            a quién y desde dónde.
          </Step>
          <Step title="“Remitente principal”: la casilla que se propone para lo demás (un mail nuevo o desde la ficha del cliente)." />
          <Step title="Tocá “Probar”: tiene que decir “Conexión correcta”. “Recibir” trae los correos nuevos a la bandeja de Comunicaciones." />
          <Step title="Carpetas: “Carpetas a leer” (por defecto INBOX; podés sumar otras, como INBOX.CRM) y “Carpeta de enviados”.">
            La carpeta de enviados se detecta sola; sirve para saber qué mails ya respondiste, aunque los contestes desde Thunderbird. Cada respuesta se suma a la conversación del mail que cita; si el programa no lo indica, a la del mismo asunto ("RE:", "RV:") y el mismo contacto de los últimos 60 días. La fecha es la del mail; si falta o viene del futuro, la de llegada al servidor.
            Lo que se manda desde Leal Control queda copiado en esa carpeta, así se ve también desde Thunderbird, el webmail o el celular (Gmail y Microsoft la guardan solos). De los demás mails solo lee: no los marca como leídos, no los mueve ni los borra. Si la copia no se pudo guardar, el motivo aparece en la casilla.
          </Step>
          <Step title="“Mails sin atender”: elegí a cuántas horas hábiles avisar (por defecto 24).">
            Un mail recibido sin respuesta pasa a la carpeta SLA de la bandeja y a “Mis avisos” (y al resumen diario por mail), en rojo
            cuando pasa el doble del plazo. Cuentan solo los días hábiles: un mail del viernes a la tarde avisa el lunes a la tarde.
            Vincularlo a un cliente no lo da por atendido: el aviso se va cuando hay respuesta.
            Vale para las casillas comerciales y de servicios; en las demás no hay plazo.
          </Step>
          <Step title="“Inteligencia artificial”: pegá la clave de la API de Anthropic, fijá el tope mensual y tocá “Probar la clave”.">
            La clave se crea en console.anthropic.com → API Keys (con un medio de pago cargado allá). Se guarda cifrada y no se vuelve
            a mostrar. Completá “Qué hace la empresa” y activá “Leer los mails nuevos con IA”: cada 5 minutos, cada conversación con un
            mail nuevo de un contacto recibe categoría, urgencia y un resumen, que se ven en la bandeja. Si es un pedido comercial
            nuevo y está activada la apertura automática, se abre la oportunidad con la etiqueta “IA”: con el cliente si el CUIT o el
            mail ya existen, si no con un lead nuevo. Las que no sirvan se pasan a Perdida. El gasto del mes se ve en la misma
            tarjeta; al llegar al tope, la IA se frena hasta el mes siguiente.
            “Supervisor comercial”: cada día hábil, desde las 6, lee los avisos de ventas (mails sin atender, presupuestos sin
            respuesta o por vencer, actividades vencidas, oportunidades frías) y elige las 3 a 5 prioridades del día, con el porqué
            y el enlace para resolverlas. Salen primero en “Mis avisos” y en el resumen diario; quien no ve importes recibe la
            versión sin montos. Es una sola consulta por día.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="usuarios" title="8. Usuarios y permisos">
        <Steps>
          <Step title="“+ Nuevo usuario”: nombre, usuario, contraseña inicial y perfil.">
            Se entra con el <strong>usuario</strong> (por ejemplo juan.perez): cada persona tiene el suyo, no se comparte. El correo es opcional y sirve
            solo para recibir sus avisos: no pongas gerencia@ ni servicios@, eso se configura en las casillas de correo.
          </Step>
          <Step title="Pasale el usuario y la contraseña inicial, y que la cambie al entrar.">
            Tocando su nombre, abajo a la izquierda → “Cambiar contraseña”. Mínimo 8 caracteres, con letras y números.
          </Step>
          <Step title="El perfil define qué puede hacer en cada módulo.">
            Perfiles de fábrica: <em>Dueño</em> (todo; no se modifica), <em>Administración</em>, <em>Ventas</em>, <em>Compras</em>, <em>RRHH</em>, <em>Técnico</em> y <em>Solo lectura</em>.
            Podés copiar uno y ajustarlo (“+ Nuevo perfil”, “Copiar”).
          </Step>
          <Step title="Si a una persona le hace falta algo distinto de su perfil, cargale una excepción en su usuario." />
          <Step title="Antes de guardar, leé “Qué va a poder hacer”: es el resumen en palabras de lo que le estás dando." />
        </Steps>
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Niveles por módulo:</strong> Ver (consultar y exportar), Cargar (crear y editar), Aprobar (autorizar, anular, confirmar) y Administrar (configurar el módulo).</li>
          <li><strong>Datos sensibles:</strong> <em>Importes y saldos</em> (Finanzas, Contabilidad, cuentas corrientes), <em>Costos y márgenes</em> (Compras, costos, precios de compra) y <em>Sueldos</em>. Sin ese permiso, esos datos no salen del servidor.</li>
          <li><strong>Usuarios que ya existían:</strong> siguen entrando con su correo. Editalos para ponerles su usuario; desde ahí pueden usar cualquiera de los dos,
            con la misma contraseña.</li>
          <li><strong>Cinco intentos fallidos</strong> bloquean al usuario 15 minutos. Si es urgente, cargale una contraseña nueva y entra enseguida.</li>
          <li><strong>Más de una empresa:</strong> si la persona usa el mismo usuario y la misma contraseña en todas, entra una vez y elige la empresa.</li>
          <li>Para que alguien no entre más, desmarcá “Usuario activo”: no se borra su historial.</li>
          <li><strong>Cada usuario es una persona.</strong> Si ya es colaborador en RRHH con el mismo mail, el usuario queda unido a su legajo
            y toma el nombre de ahí (el nombre se corrige en RRHH, no acá). Si no es colaborador (por ejemplo, el contador), el nombre se
            maneja desde acá.</li>
          <li><strong>Configuración → Personas</strong> muestra a todos: quién tiene usuario, quién tiene legajo y quién las dos cosas.
            Desde una persona sin usuario, “Darle acceso” abre el alta del usuario ya unido a ella.</li>
          <li><strong>Ordenar personas:</strong> si alguien quedó cargado dos veces (por ejemplo, un usuario con un mail y su legajo con otro),
            aparece arriba en Personas con el motivo (mismo nombre, mail, DNI o CUIL). “Son la misma persona” las une: queda una sola ficha
            con su usuario y su legajo, y los datos del legajo. No se unen dos usuarios ni dos legajos vigentes: primero eliminá o desactivá
            el usuario que sobra, o dá de baja el legajo repetido. Unir lo hace solo quien administra usuarios y queda registrado.</li>
          <li><strong>Eliminar o desactivar:</strong> un usuario que es colaborador, o que figura en registros de Calidad (autorizaciones,
            competencias, roles, confidencialidad, tomas de conocimiento) o firmó certificados de Metrología, no se elimina: se desactiva,
            para que esos registros sigan mostrando quién fue. Al intentar eliminarlo, el sistema explica por qué y ofrece desactivarlo.
            Eliminar queda para usuarios cargados por error que no dejaron rastro.</li>
        </ul>
        <Tip>Los cambios de permisos se aplican en menos de un minuto, sin que la persona tenga que volver a entrar.</Tip>
      </ManualPart>

      <ManualPart id="avisos" title="9. Mis avisos">
        <p style={{ margin: 0 }}>
          Cada persona elige en <Link to="/mi-perfil/avisos">Mi perfil → Mis avisos</Link> qué avisos quiere (facturas vencidas, presupuestos por vencer,
          cheques a depositar, vencimientos de flota…) y si quiere el resumen diario por correo. Solo ve avisos de lo que tiene permiso.
        </p>
      </ManualPart>

      <ManualPart id="historial" title="10. Historial de cambios">
        <p style={{ marginTop: 0 }}>
          <Link to="/configuracion/historial">Configuración → Historial de cambios</Link> muestra quién cargó, cambió o borró cada cosa, cuándo y qué decía antes.
          Lo ve quien administra la empresa. Nadie lo puede modificar ni borrar desde el sistema.
        </p>
        <Steps>
          <Step title="Buscá por número, nombre, usuario o motivo, y filtrá por tipo, acción y fecha.">Para controlar, empezá por “Acción: Borró”.</Step>
          <Step title="Desde un documento: “🕘 Historial”.">
            Está en pedidos, presupuestos, remitos, facturas de venta y de compra, órdenes de pago, vehículos, legajos y clientes. Lo ve quien puede ver ese módulo, sin
            los importes o sueldos que no tenga permitidos.
          </Step>
          <Step title="Al borrar, el sistema pide el motivo.">Sin motivo no se borra. Queda guardado con tu nombre y con todo lo que decía lo borrado.</Step>
        </Steps>
        <Tip>Las contraseñas y claves nunca se guardan en el historial. Empezó en diciembre de 2026: lo anterior no figura.</Tip>
      </ManualPart>

      <ManualPart id="respaldo" title="11. Respaldo">
        <p style={{ margin: 0 }}>
          “Descargar copia (.sql.gz)” baja una copia completa de los datos de la empresa. Además, el sistema guarda una copia cifrada todas las noches fuera del servidor.
        </p>
      </ManualPart>

      <ManualPart id="navegacion" title="Encontrar pantallas y ordenar favoritos">
        <Steps>
          <Step title="Abrí Todos los módulos en el menú lateral.">
            Elegí un módulo y después la pantalla que querés abrir.
          </Step>
          <Step title="Tocá la estrella para fijar o quitar una pantalla.">
            Está en la barra superior y junto a cada pantalla del panel. Podés tener hasta seis favoritos por usuario y empresa en este navegador.
          </Step>
          <Step title="Usá Ordenar en Favoritos para mover tus accesos.">
            Subilos o bajalos con las flechas y tocá Listo al terminar.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="problemas" title="13. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“Indicá un punto de venta ARCA válido (1 a 99998)”</>, <>Cargá el número del punto de venta de web service creado en ARCA.</>],
          [<>“Falta la clave privada (.key)…”</>, <>Generá el archivo de consulta en este sistema (Paso 1), o cargá el .key si lo generaste por tu cuenta.</>],
          [<>Prueba de ARCA con ✗ en “Constancia de Inscripción”</>, <>En ARCA → Administrador de Relaciones, asociá el certificado a ws_sr_constancia_inscripcion.</>],
          [<>“El certificado de ARCA está vencido”</>, <>Repetí los pasos 1 a 3 con un certificado nuevo.</>],
          [<>“Microsoft requiere conexión OAuth” / Gmail rechaza la contraseña</>, <>Conectá con OAuth, o en Gmail usá una contraseña de aplicación.</>],
          [<>“Tiene que quedar al menos un usuario activo que administre la configuración y los usuarios.”</>, <>Antes de quitarle la administración a alguien (o desactivarlo), dásela a otra persona.</>]
        ]} />
      </ManualPart>
    </HelpManual>
  );
}
