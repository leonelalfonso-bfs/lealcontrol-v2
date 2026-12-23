import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip, Troubleshooting } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve y quién puede hacer qué" },
  { id: "puesta-en-marcha", title: "Puesta en marcha (una sola vez)" },
  { id: "trabajos", title: "Los trabajos de cada unidad" },
  { id: "taller", title: "Taller y plan de mantenimiento" },
  { id: "uso", title: "Kilómetros y horas de uso" },
  { id: "combustible", title: "Combustible" },
  { id: "costos", title: "Costos por unidad" },
  { id: "avisos", title: "Avisos" },
  { id: "legajo", title: "Documentos escaneados" },
  { id: "problemas", title: "Cuando el sistema no te deja" },
  { id: "estados", title: "Qué significa cada estado" }
];

/** Ayuda de Flota: manual de instrucciones del circuito completo. */
export function FleetHelpPage() {
  return (
    <HelpManual
      eyebrow="FLOTA · MANUAL"
      title="Ayuda de Flota"
      intro="Cómo cargar las unidades y sus vencimientos, el taller, el combustible y los costos, para que ninguna salga a trabajar con algo vencido."
      sections={SECTIONS}
      actions={<><Link to="/flota" className="btn">Unidades</Link><Link to="/flota/mantenimiento" className="btn btn-outline">Mantenimiento</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve y quién puede hacer qué">
        <p style={{ margin: 0 }}>
          Flota controla las <strong>unidades</strong> (camionetas, camiones, semis, autoelevadores): sus vencimientos, el taller, el combustible y los costos.
          Las personas que las manejan están en RRHH, y los trabajos a los que van, en Ventas.
        </p>
        <ul style={{ margin: 0 }}>
          <li><strong>Ver</strong> Flota: consulta todo, sin cambiar nada.</li>
          <li><strong>Cargar</strong> en Flota: carga unidades, vencimientos, cargas de combustible y trabajos de taller.</li>
          <li>Los <strong>importes</strong> (costos de taller, combustible y vencimientos) y la pantalla <em>Costos por unidad</em> los ve solo quien tiene el permiso <strong>Costos y márgenes</strong>.</li>
        </ul>
        <Tip>Los permisos se asignan en Configuración → Usuarios y permisos.</Tip>
      </ManualPart>

      <ManualPart id="puesta-en-marcha" title="2. Puesta en marcha (una sola vez)">
        <h3 style={{ margin: 0, fontSize: "1.05rem" }}>2.1 Cargar las unidades</h3>
        <Steps>
          <Step title="Entrá a Flota → Unidades y vencimientos y tocá “+ Nueva unidad”." />
          <Step title="Completá los datos.">
            Tipo, <strong>patente</strong> (o un <strong>código interno</strong> si no tiene, como un autoelevador: “AE-01”), marca, modelo y año.
            En <em>Se mide por</em> elegí si se controla por kilómetros, por horas o por los dos (los semirremolques no miden nada) y cargá la lectura actual.
          </Step>
          <Step title="Tocá “Crear unidad”." />
        </Steps>

        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>2.2 Cargar los vencimientos de cada unidad</h3>
        <Steps>
          <Step title="En la ficha de la unidad, sección Vencimientos, tocá “+ Cargar vencimiento”." />
          <Step title="Elegí el tipo y cargá la fecha en que vence.">
            Podés sumar número, emisor, fecha de emisión, costo y con cuántos días de anticipación querés el aviso (30 por defecto).
          </Step>
          <Step title="Guardá. Cuando renueves, usá “Renovar”: el anterior pasa al historial." />
        </Steps>
        <Tip>
          Documentación <strong>obligatoria</strong>: camiones, tractores, camionetas, utilitarios, autos, semis y acoplados → VTV y seguro;
          autoelevadores → habilitación. Si falta, la unidad figura “Sin cargar” y <strong>no se puede asignar a trabajos</strong>.
          El RUTA ya no se pide: se eliminó en diciembre de 2024 y los cargados quedan en el historial de la unidad.
        </Tip>

        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>2.3 Sumar a las personas (en RRHH)</h3>
        <p className="muted" style={{ margin: 0 }}>
          Flota es para los vehículos. Quién maneja, quién opera autoelevador, quién es técnico y sus licencias se cargan en RRHH;
          Flota los lee para asignarlos a trabajos y cargas de combustible.
        </p>
        <Steps>
          <Step title="Primero tienen que existir en RRHH → Colaboradores, como empleados activos." />
          <Step title="En RRHH → Choferes, técnicos y licencias tocá “+ Agregar persona”, elegí el empleado y marcá sus roles.">
            Chofer, chofer de cargas, autoelevadorista y/o técnico.
          </Step>
          <Step title="En su ficha está su legajo: tocá “📤 Subir” en lo que pide su rol (licencia con categoría, carnet) y cargá el vencimiento." />
        </Steps>
        <Tip>
          Según el rol se pide: chofer → licencia; chofer de cargas → licencia nacional profesional (cargala como licencia, con su categoría); autoelevadorista → carnet.
          La LINTI ya no se pide: se eliminó en 2025 y las que estén cargadas quedan en el legajo como historial.
          Sin ellas, o vencidas, la persona <strong>no se puede asignar</strong>.
        </Tip>

        <h3 style={{ margin: "8px 0 0", fontSize: "1.05rem" }}>2.4 Armar el plan de mantenimiento</h3>
        <Steps>
          <Step title="En la ficha de cada unidad, sección Plan de mantenimiento, tocá “+ Agregar ítem”." />
          <Step title="Indicá qué se hace (por ejemplo “Aceite y filtros”) y cada cuántos km, horas o días.">
            Vence por lo que llegue primero. En <em>Último hecho</em> poné cuándo se hizo por última vez (fecha y lectura): desde ahí se cuenta.
          </Step>
          <Step title="Ajustá el margen de aviso (por ejemplo, avisar 1.000 km antes) y guardá." />
        </Steps>
      </ManualPart>

      <ManualPart id="trabajos" title="3. Los trabajos de cada unidad">
        <p style={{ margin: 0 }}>
          Las <strong>órdenes de servicio</strong> y la <strong>agenda</strong> están en Ventas, porque cada trabajo sale de un pedido. Ahí se elige la unidad y quién va.
          Flota pone el control: una unidad con algo vencido, en taller u ocupada <strong>no se puede asignar</strong>.
        </p>
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>En la ficha de la unidad, <em>Próximos trabajos</em> muestra a qué órdenes está asignada, cuándo y quiénes van.</li>
          <li>Con permiso de Flota podés consultar <Link to="/ventas/agenda">la agenda</Link> y <Link to="/ventas/ordenes-servicio">las órdenes</Link>. Para programar o cambiarlas hace falta el permiso de Ventas.</li>
          <li>Si una unidad entra al taller o se le vence algo con un trabajo programado, la orden se marca en rojo y le llega un aviso a quien programa.</li>
        </ul>
      </ManualPart>

      <ManualPart id="taller" title="4. Taller y plan de mantenimiento">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Entra al taller</strong> (en la ficha de la unidad, sección Taller): la unidad queda <em>en taller</em> y no se puede asignar. Cuando sale, tocá <strong>Terminar</strong> y cargá km u horas, taller, comprobante y costo.</li>
          <li><strong>+ Registrar trabajo</strong>: para cargar algo ya hecho, o <em>programado</em> para otra fecha (los días programados la unidad tampoco se asigna).</li>
          <li>Si el trabajo cumple un ítem del plan, marcalo (o usá <strong>Registrar hecho</strong> desde el plan): la cuenta del próximo service vuelve a empezar desde ese día y esa lectura.</li>
          <li><Link to="/flota/mantenimiento">Mantenimiento</Link> muestra los services vencidos o próximos de toda la flota, lo que está en taller, lo programado y los últimos trabajos.</li>
        </ul>
        <Tip>Un service vencido avisa pero no bloquea la asignación. Lo que bloquea es estar en taller o tener taller programado esos días.</Tip>
      </ManualPart>

      <ManualPart id="uso" title="5. Kilómetros y horas de uso">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li>En la ficha de la unidad, sección <em>Uso</em>, cargá la lectura y tocá <strong>Registrar lectura</strong>.</li>
          <li>Las cargas de combustible y los trabajos de taller también actualizan la lectura.</li>
          <li>Los valores <strong>no pueden bajar</strong>. Si se cargó mal, marcá “Corrección de un error” y explicá el motivo: queda registrado.</li>
        </ul>
      </ManualPart>

      <ManualPart id="combustible" title="6. Combustible">
        <Steps>
          <Step title="Flota → Combustible → “+ Registrar carga”." />
          <Step title="Elegí la unidad, la fecha y quién cargó; poné los km (u horas) del tablero y los litros.">
            Cargá el precio por litro o el total del ticket (el otro se calcula), y si querés la estación y el medio de pago.
          </Step>
          <Step title="Guardá: el sistema muestra el consumo desde la carga anterior (km/l, o l/h en autoelevadores)." />
        </Steps>
        <Tip>Para que el consumo sea real, cargá siempre los km del tablero. Una carga equivocada se borra con “Borrar”, con el motivo, y el consumo se recalcula. Lo borrado queda en “🕘 Historial” de la unidad.</Tip>
      </ManualPart>

      <ManualPart id="costos" title="7. Costos por unidad">
        <p style={{ margin: 0 }}>
          <Link to="/flota/costos">Costos por unidad</Link> suma, para el período elegido, el combustible, el taller y los vencimientos (por fecha de emisión) de cada unidad,
          y lo divide por los km u horas de uso. Sirve para comparar unidades y decidir cuándo conviene cambiarlas.
        </p>
      </ManualPart>

      <ManualPart id="avisos" title="8. Avisos">
        <p style={{ margin: 0 }}>
          En <Link to="/mi-perfil/avisos">Mi perfil → Mis avisos</Link> cada persona elige qué avisos de Flota quiere ver (y recibir por correo):
          vencimientos de unidades y services. El de órdenes de servicio con problemas está en los de Ventas. También aparecen en la campanita del menú.
        </p>
      </ManualPart>

      <ManualPart id="legajo" title="8 bis. Documentos escaneados">
        <Steps>
          <Step title="En cada vencimiento de la unidad (VTV, seguro, cédula…) : “📎 Subir” el PDF o la foto. Los de las personas (licencia, apto…) van en su legajo de RRHH.">
            Se aceptan PDF, JPG o PNG de hasta 15 MB. “📎 Ver” lo abre; “Cambiar” lo reemplaza. Al renovar, el nuevo vencimiento lleva su propio archivo
            y el anterior queda en el historial.
          </Step>
          <Step title="Estos archivos van al legajo para ingreso a planta, que se arma en RRHH → Ingresos a planta. Desde la orden de servicio (Ventas), “🏭 Documentación para el cliente” la abre con las personas y unidades asignadas, lista para mandar por mail o bajar." />
        </Steps>
      </ManualPart>

      <ManualPart id="problemas" title="9. Cuando el sistema no te deja">
        <Troubleshooting rows={[
          [<>“No se puede asignar: … <strong>vence el</strong> …” o “… vencida”</>, <>Renová el vencimiento de la unidad en su ficha, o la licencia en el legajo de la persona, o elegí otra. Una que vence antes del <strong>fin</strong> del trabajo también bloquea.</>],
          [<>“… sin VTV / RTO cargada” (o seguro, habilitación, licencia, carnet)</>, <>Cargá ese vencimiento en la ficha de la unidad o la licencia en el legajo de la persona, con su fecha de vencimiento (sin fecha no cuenta).</>],
          [<>“… en taller” o “taller programado el …”</>, <>Terminá el trabajo de taller (si ya salió) o elegí otra unidad.</>],
          [<>“no está en RRHH → Choferes, técnicos y licencias” o la persona no aparece</>, <>Agregala en RRHH → Choferes, técnicos y licencias. Tiene que estar activa en RRHH.</>],
          [<>“Los kilómetros no pueden bajar”</>, <>Si fue un error de carga, marcá “Corrección de un error” y explicá el motivo.</>],
          [<>No veo importes ni Costos por unidad</>, <>Te falta el permiso Costos y márgenes.</>]
        ]} />
      </ManualPart>

      <ManualPart id="estados" title="10. Qué significa cada estado">
        <ul style={{ margin: 0, display: "grid", gap: 6 }}>
          <li><strong>Vencimientos y licencias:</strong> <em>Al día</em>, <em>Por vencer</em> (dentro de los días de aviso), <em>Vencido</em>, <em>Sin cargar</em> (obligatorio y falta).</li>
          <li><strong>Services del plan:</strong> <em>Al día</em>, <em>Próximo</em> (dentro del margen de aviso), <em>Vencido</em>.</li>
          <li><strong>Taller:</strong> <em>Programado</em>, <em>En taller ahora</em>, <em>Hecho</em>, <em>Cancelado</em>.</li>
          <li><strong>Unidades:</strong> <em>Disponible</em>, <em>En taller</em>, <em>Fuera de servicio</em>, <em>Dada de baja</em>.</li>
        </ul>
      </ManualPart>
    </HelpManual>
  );
}
