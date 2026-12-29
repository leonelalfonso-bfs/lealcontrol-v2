import { Link } from "react-router-dom";
import { HelpManual, ManualPart, Step, Steps, Tip } from "../components/help/HelpManual";

const SECTIONS = [
  { id: "para-que", title: "Para qué sirve" },
  { id: "legajo", title: "Alta y legajo de un colaborador" },
  { id: "documentos", title: "Legajo: qué se pide, qué falta y qué vence" },
  { id: "capacitaciones", title: "Capacitaciones" },
  { id: "epp", title: "Entrega de elementos de protección (EPP)" },
  { id: "organigrama", title: "Organigrama y descripción de puestos" },
  { id: "manuales", title: "Manuales de procedimientos" },
  { id: "documentacion-empresa", title: "Documentación de la empresa (ingreso a planta)" },
  { id: "ingresos-planta", title: "Ingresos a planta: avisar al cliente" },
  { id: "legajo-planta", title: "Legajo para ingreso a planta" },
  { id: "seguridad-social", title: "Datos de seguridad social del legajo" },
  { id: "configuracion", title: "Configuración de sueldos" },
  { id: "convenios", title: "Convenios colectivos" },
  { id: "sueldos", title: "Liquidación de sueldos" },
  { id: "vacaciones", title: "Vacaciones" },
  { id: "aguinaldo", title: "Aguinaldo" },
  { id: "lsd", title: "Libro de Sueldos Digital y F.931" },
  { id: "final", title: "Liquidación final" }
];

/** Ayuda de RRHH: manual de legajos, documentos, EPP, organigrama y manuales; liquidación mensual, vacaciones, aguinaldo, Libro de Sueldos Digital y liquidación final. */
export function HumanResourcesHelpPage() {
  return (
    <HelpManual
      eyebrow="RECURSOS HUMANOS · MANUAL"
      title="Ayuda de RRHH"
      intro="Cómo llevar el legajo de cada colaborador con su documentación, las entregas de elementos de protección, el organigrama con la descripción de cada puesto y los manuales de procedimientos."
      sections={SECTIONS}
      actions={<><Link to="/rrhh/empleados" className="btn">Colaboradores</Link><Link to="/rrhh/organigrama" className="btn btn-outline">Organigrama</Link></>}
    >
      <ManualPart id="para-que" title="1. Para qué sirve">
        <p style={{ margin: 0 }}>
          RRHH guarda todo lo de cada colaborador en un solo lugar: datos personales, contrato y convenio, cuenta bancaria, documentación
          y entregas de EPP. También el organigrama y los manuales de la empresa. Los sueldos de cada persona solo los ve quien tiene el
          permiso de <strong>sueldos</strong>.
        </p>
      </ManualPart>

      <ManualPart id="legajo" title="2. Alta y legajo de un colaborador">
        <Steps>
          <Step title="RRHH → Colaboradores & Legajos → “+ Nuevo Colaborador”." />
          <Step title="“👤 1. Datos Personales”: nombre, DNI, CUIL, fecha de nacimiento, domicilio y contacto de emergencia." />
          <Step title="“💼 2. Contrato & Convenio”: fecha de ingreso, vinculación, puesto del organigrama, cargo, área, convenio, categoría, obra social y sueldo básico.">
            <strong>Vinculación:</strong> “Relación de dependencia” cobra sueldo por el sistema. “Contratado” es un monotributista o
            autónomo que presta servicios: no entra en la liquidación de sueldos ni en el Libro de Sueldos, y el legajo le pide el pago
            mensual y el seguro de accidentes personales. A los socios que son empleados y además aportan como autónomos, marcales
            “También aporta como autónomo”: siguen en sueldos y el legajo les pide el pago mensual de autónomos.
            <br /><strong>Puesto:</strong> el del organigrama. Define qué documentos se le piden. El cargo es el texto que figura en el recibo.
          </Step>
          <Step title="“🏦 3. Datos Bancarios”: banco, CBU (22 dígitos) y alias de la cuenta sueldo." />
          <Step title="Guardá. El legajo queda en la lista con su estado (activo, licencia o baja)." />
        </Steps>
        <p style={{ margin: 0 }}>
          <strong>Cada colaborador es una persona del sistema.</strong> Nombre, DNI, CUIL, mail y teléfono se cargan acá, una sola vez,
          y son los mismos en todos los módulos. Si la persona además entra al sistema, su usuario toma el nombre del legajo: corregilo
          acá y se corrige allá. Si vuelve a trabajar después de una baja, cargá el legajo nuevo con el mismo CUIL: el sistema lo reconoce
          como la misma persona.
        </p>
        <p style={{ margin: 0 }}>
          En <strong>RRHH → Personas</strong> ves a todos, con su acceso al sistema y su legajo. A alguien que ya está como persona (por
          ejemplo, tiene usuario pero no legajo) se le carga el legajo con “Cargar legajo”: el formulario viene con sus datos. En la ficha
          del colaborador, “🔑 Acceso al sistema” muestra si entra al sistema y desde cuándo.
        </p>
        <p style={{ margin: 0 }}>
          <strong>RRHH → Choferes, técnicos y licencias</strong> (antes estaba en Flota): marcá quién es chofer, chofer de cargas,
          autoelevadorista o técnico. En su ficha está su legajo, donde se cargan licencia, carnet y apto médico. Flota los usa
          para asignar trabajos y cargas de combustible, pero no los modifica. Los vencimientos llegan a “Mis avisos” de quien tiene RRHH.
        </p>
        <p style={{ margin: 0 }}>
          <strong>Baja de alguien que entra al sistema:</strong> al guardar el legajo como “Egresado / Baja”, si la persona tiene usuario activo
          el sistema pregunta si desactivarle el acceso (si no administrás usuarios, te dice a quién avisar). Si queda activo, quien administra
          usuarios lo ve en “Mis avisos” como “Dados de baja con acceso al sistema”.
        </p>
      </ManualPart>

      <ManualPart id="documentos" title="3. Legajo: qué se pide, qué falta y qué vence">
        <p style={{ margin: 0 }}>
          A cada persona se le piden: los documentos marcados “se pide a todos”, los que pide <strong>su puesto</strong>, los de su
          <strong> vinculación</strong> (contratados y socios autónomos) y los que se le <strong>agreguen</strong> a ella sola. Lo que no le
          corresponde se le <strong>exime</strong>, con el motivo. Al que está trabajando se le piden los de ingreso y los periódicos; al dado
          de baja, los de egreso.
        </p>
        <Steps>
          <Step title="Una vez, en RRHH → Tipos de documento: revisá el catálogo.">
            Viene cargado con los de siempre más antecedentes penales, IERIC, pago de autónomos, pago del monotributo, recibo de sueldo, seguro de accidentes
            personales y contrato de locación. En cada uno se define si vence, la vigencia en meses (si no se carga la fecha, se calcula
            desde la emisión), con cuántos días de anticipación avisa y a quién se le pide.
          </Step>
          <Step title="En cada puesto (Organigrama & Puestos → editar): marcá en “Documentos que pide el puesto” lo que corresponde.">
            Por ejemplo, el técnico de campo: licencia de conducir, antecedentes penales y examen periódico. Un cambio acá se aplica a
            todos los que tienen ese puesto.
          </Step>
          <Step title="En el colaborador, “💼 2.”: elegí su puesto y su vinculación." />
          <Step title="En “📂 4. Legajo”: arriba está el porcentaje al día y “Qué le falta y qué vence”. Tocá “📤 Subir” en cada uno.">
            Elegí el archivo (PDF, foto o Word) y la fecha de emisión; si vence, la de vencimiento. El estado (vigente, por vencer,
            vencido, falta) sale de la fecha: no se marca a mano.
          </Step>
          <Step title="Para renovar, “📤 Renovar”: se carga uno nuevo y el anterior queda como historial en “Documentos cargados”." />
          <Step title="Contratados y socios autónomos: el pago de cada mes se controla en RRHH → Contratados y autónomos.">
            Cada fila es una persona y cada columna un mes: ✓ presentado (tocalo para ver el comprobante), “Falta” o “Pendiente” si
            todavía está en plazo. Tocá el mes que falta y subí el comprobante. Son dos pagos distintos: el <strong>monotributo</strong> vence el
            20 del mismo mes (diciembre, el 20/12) y <strong>autónomos</strong> es a mes vencido (diciembre, el 7 de enero). Los días se cambian en
            Tipos de documento. A un contratado se le pide el monotributo; si es autónomo, marcalo en su legajo, en “💼 2.”. Al lado está el seguro de accidentes personales, obligatorio para los contratados porque no tienen ART. Lo que
            falta llega a “Mis avisos”: el pago, desde 10 días antes del plazo. Si alguien se atrasó, lo que cuenta es el mes que elegís, no el día en que pagó.
          </Step>
          <Step title="Recibos de sueldo firmados: en RRHH → Recibos firmados, o en el legajo de cada uno.">
            Es un solo documento por mes con dos archivos: el <strong>recibo firmado</strong>, escaneado, y el <strong>comprobante de
            acreditación</strong> del banco. Podés subirlos juntos o de a uno: el mes dice cuál falta hasta que estén los dos. El aguinaldo va en
            el mismo mes, en “Otro archivo del mes”. Se pide a mes vencido, hasta el día 15 (el de diciembre, hasta el 15 de enero), desde
            diciembre de 2026; los meses anteriores se cargan desde el legajo y no figuran como faltantes. Los archivos los abre solo quien
            tiene permiso para ver sueldos.
          </Step>
          <Step title="“+ Pedirle otro documento” o “Eximir de un requisito” para los casos especiales de una persona." />
        </Steps>
        <Tip>
          El Tablero de RRHH tiene el cuadro “Vencimientos”: qué venció, qué falta y qué está por vencer, de quién y cuándo. Tocá un renglón para
          abrir ese legajo. En RRHH → Colaboradores, cada tarjeta muestra el porcentaje del legajo y cuántos faltan o vencen. “Solo con faltantes o
          vencimientos” deja a la vista a quién hay que pedirle algo. Los vencidos y por vencer llegan a “Mis avisos” como
          “Vencimientos del legajo”.
        </Tip>
        <p className="muted t-small" style={{ margin: 0 }}>
          La licencia, el carnet de autoelevador y el apto médico se cargan acá, una sola vez, con categoría, número y emisor.
          A quien tiene rol de chofer, chofer de cargas o autoelevadorista (RRHH → Choferes, técnicos y licencias) se le piden solos y no se
          eximen: si no le corresponde, se le quita el rol. Flota los lee para dejar asignar a la persona; lo que está cargado sin fecha de
          vencimiento no le sirve. “Falta el archivo” quiere decir que está la fecha pero no el PDF o la foto.
        </p>
      </ManualPart>

      <ManualPart id="capacitaciones" title="3 bis. Capacitaciones">
        <Steps>
          <Step title="RRHH → Capacitaciones muestra quién tiene cada curso al día, cuándo vence y a quién le falta.">
            Vienen cargadas “Capacitación en higiene y seguridad” y “Manejo defensivo”. Otra se agrega en Tipos de documento, con la
            categoría “Capacitación” y su vigencia.
          </Step>
          <Step title="“+ Registrar capacitación”: elegí el curso, la fecha y todas las personas que asistieron, y subí la planilla firmada o el certificado.">
            Se guarda en el legajo de cada una con un solo archivo.
          </Step>
          <Step title="Para exigirla, marcala en los requisitos del puesto (Organigrama & Puestos) o pedísela a una persona desde su legajo.">
            Lo que vence llega a “Mis avisos”, como los demás documentos.
          </Step>
          <Step title="El programa anual es otra cosa: se planifica en Calidad → PG06, R01 Capacitaciones." />
        </Steps>
      </ManualPart>

      <ManualPart id="epp" title="4. Entrega de elementos de protección (EPP)">
        <Steps>
          <Step title="En el legajo, “🛡️ 5. Entrega de EPP” → “+ Registrar entrega”: elemento, cantidad, fecha y certificación.">
            Si ese elemento ya se entregó alguna vez, elegilo de la lista: completa la marca, el certificado y cuánto dura.
          </Step>
          <Step title="Subí la constancia firmada por el trabajador (Resolución SRT 299/2011). La entrega sin constancia queda marcada." />
          <Step title="Una entrega o un documento mal cargado se borra con el motivo.">Lo borrado queda en “🕘 Historial” del legajo.</Step>
          <Step title="Con la fecha de reposición cargada, avisa en “Mis avisos” 30 días antes.">
            Al registrar una entrega nueva del mismo elemento, la anterior pasa a “Reemplazado” y deja de avisar.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="organigrama" title="5. Organigrama y descripción de puestos">
        <Steps>
          <Step title="Primero, las áreas: en Organigrama & Puestos, “Áreas de la empresa” → “＋ Agregar área”. Cada empresa define las suyas.">
            Las áreas agrupan los puestos y los manuales. Renombrar un área actualiza los puestos y manuales que la usan; solo se puede
            borrar si no tiene ninguno.
          </Step>
          <Step title="RRHH → Organigrama & Puestos → “➕ Nuevo Puesto en Organigrama”.">
            Nombre del puesto, área, a quién reporta, quién lo ocupa y nivel.
          </Step>
          <Step title="Completá la misión, las responsabilidades, los requisitos, las competencias y los indicadores." />
          <Step title="“📄 Ver Descripción” muestra la descripción del puesto lista para imprimir." />
        </Steps>
      </ManualPart>

      <ManualPart id="manuales" title="6. Manuales de procedimientos">
        <Steps>
          <Step title="RRHH → Manuales de Procedimientos → “➕ Nuevo Procedimiento / Instructivo”.">
            Código, título, área, versión, fecha de vigencia y estado (vigente, en revisión u obsoleto).
          </Step>
          <Step title="Al guardarlo queda abierto: “📎 Subir” el documento (PDF, Word o imagen, hasta 25 MB). “📎 Ver” lo abre y “Cambiar” lo reemplaza.">
            Si además el original está en una carpeta compartida, se puede cargar el enlace externo (opcional).
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="documentacion-empresa" title="6 bis. Documentación de la empresa (ingreso a planta)">
        <Steps>
          <Step title="RRHH → Documentación de la empresa → “＋ Documento”: ART (certificado de cobertura), seguro de vida obligatorio, responsabilidad civil, F.931, sindicato, procedimientos de trabajo, capacitaciones o programa de seguridad.">
            Cargá número o póliza, emisor, emisión y vencimiento (vacío si no vence, como un procedimiento). Después “📎 Subir” el archivo.
          </Step>
          <Step title="F.931 y sindicato: uno por mes, con la boleta y el pago en un mismo PDF.">
            Elegí el mes que corresponde y, en el sindicato, su nombre (por ejemplo UECARA). Si tenés la boleta y el pago en archivos separados, cargá dos documentos del mismo mes
            y diferencialos en “Detalle”. Al cargar un mes nuevo, el anterior queda archivado solo. En “Renovar antes del” podés poner cuándo necesitás el próximo, para que avise.
          </Step>
          <Step title="La planilla del sindicato y la del F.931 pueden mostrar el sueldo de cada persona.">
            Por eso el archivo solo lo abre quien tiene permiso para ver sueldos, y en el legajo de ingreso a planta no se tilda solo. Si la planta pide únicamente el pago, subí el PDF sin esa hoja.
          </Step>
          <Step title="Lo que vence avisa con la anticipación elegida (aviso “Documentación de la empresa”). Lo que ya no se usa se archiva; “Ver también los archivados” lo muestra." />
        </Steps>
      </ManualPart>

      <ManualPart id="ingresos-planta" title="6 bis. Ingresos a planta: avisar al cliente">
        <Steps>
          <Step title="Una sola vez: RRHH → Ingresos a planta → “Lo que se manda siempre”. Es la documentación básica de la empresa, de cada persona y de cada unidad.">
            Viene con ART, seguro de vida, DNI, y seguro y cédula del vehículo. El apto médico no viene tildado porque es un dato de salud: agregalo solo si hace falta.
          </Step>
          <Step title="Por cliente, “+ Definir una planta”: no pide nada, se avisa por mail, o tiene portal propio (Certronic, SICOP…).">
            Para el mail se carga el contacto de ingresos: es el único que recibe la documentación. Si la planta pide algo más, tildalo en
            “Además pide” y va incluido desde la próxima vez.
          </Step>
          <Step title="Cuando una orden de servicio tiene gente o unidades asignadas, aparece en la lista. Tocá “Preparar”: el mail ya está escrito y los documentos, tildados.">
            Arriba se avisa lo que falta y lo que vence antes de que termine el trabajo. A un contratado se le pide su seguro de accidentes, porque la ART de la empresa no lo cubre.
          </Step>
          <Step title="Revisalo y “Enviar”. Sale desde rrhh@, con un ZIP ordenado por persona. Nada se manda solo.">
            Queda registrado quién lo mandó, cuándo, a quién y qué documentos. En la bandeja queda el mensaje, sin los archivos.
          </Step>
          <Step title="Con portal propio: “Descargar ZIP”, cargalo en el portal y marcá “Ya lo cargué en el portal”." />
          <Step title="“Mis avisos” recuerda las órdenes de los próximos 15 días que faltan, y también si se sumó alguien después de avisar." />
        </Steps>
      </ManualPart>

      <ManualPart id="legajo-planta" title="6 ter. Legajo para ingreso a planta">
        <Steps>
          <Step title="RRHH → Legajo para ingreso a planta → tildá las personas y, si van con vehículo, las unidades. Sirve para armarlo suelto; si hay una orden de servicio, usá “Ingresos a planta”." />
          <Step title="Se juntan solos: la documentación de la empresa (casilla “Incluir…”), el legajo de RRHH de cada persona (DNI, alta temprana, licencia, apto…; de cada uno, el vigente) y los vencimientos de cada unidad (VTV, seguro, cédula…).">
            Aparece cada documento con su vencimiento y estado. Van tildados los que tienen archivo y no están vencidos; los vencidos y los que no
            tienen archivo se avisan arriba.
          </Step>
          <Step title="“⬇️ Descargar ZIP”: una carpeta Empresa, una por persona (con su DNI) y una por unidad (con su patente), y un Indice.txt con lo enviado y lo que falta, listo para mandar al cliente." />
        </Steps>
      </ManualPart>

      <ManualPart id="seguridad-social" title="7. Datos de seguridad social del legajo">
        <p style={{ margin: 0 }}>
          En “💼 2. Contrato & Convenio”, la sección “🏛️ Seguridad social (ARCA)” guarda los datos que pide ARCA en el Libro de Sueldos
          Digital y el F.931. Son códigos de las tablas de ARCA (SICOSS / Declaración en línea); si no sabés alguno, pedíselo al estudio.
        </p>
        <ul style={{ margin: 0, display: "grid", gap: 4 }}>
          <li><strong>Situación de revista:</strong> 1 Activo, o la licencia que corresponda en el mes.</li>
          <li><strong>Condición:</strong> 1 Servicios comunes mayor de 18 años; 2 Jubilado.</li>
          <li><strong>Modalidad de contratación:</strong> 8 a tiempo completo indeterminado; 102 eventual.</li>
          <li><strong>Actividad:</strong> vacía, se usa la de la empresa. <strong>Siniestrado:</strong> 0 si no tiene incapacidad.</li>
          <li><strong>Obra social:</strong> el código de 6 dígitos del RNOS, y los adherentes.</li>
          <li><strong>Familia y jornada:</strong> cónyuge e hijos a cargo, afiliado al sindicato, jornada parcial con sus horas semanales.</li>
        </ul>
        <Tip>El CUIL se controla con su dígito verificador: si no lo acepta, revisá los 11 números.</Tip>
      </ManualPart>

      <ManualPart id="configuracion" title="8. Configuración de sueldos">
        <Steps>
          <Step title="RRHH → Configuración de sueldos → “Empleador”.">
            Indicá si la empresa es MiPyME y si su actividad es de comercio o servicios: de eso salen la contribución patronal (18 % o 20,40 %)
            y el Fondo de Asistencia Laboral desde noviembre de 2026 (2,5 % o 1 %). Completá la ART (alícuota y suma fija), el seguro de vida
            obligatorio y el ID FAL.
          </Step>
          <Step title="“Parámetros legales vigentes”: elegí el mes para ver cada valor, desde cuándo rige y su norma.">
            Los aportes, las contribuciones, la detracción, el FAL y los topes de ANSES los trae el sistema.
          </Step>
          <Step title="Si aparece “Falta el valor de …”, es un tope de ANSES del mes que el sistema todavía no trae: cargalo en “Cargar un valor nuevo” con su resolución." />
        </Steps>
      </ManualPart>

      <ManualPart id="convenios" title="9. Convenios colectivos">
        <p style={{ margin: 0 }}>
          Cada convenio se configura con sus datos: categorías (por grupo), zonas si las tiene, la escala de cada mes y sus reglas
          (adicionales, descuentos sindicales y contribuciones del empleador). Sirve para cualquier convenio; UECARA viene como plantilla.
        </p>
        <Steps>
          <Step title="RRHH → Convenios colectivos → “Cargar UECARA (CCT 660/13)” o “➕ Nuevo convenio”.">
            UECARA trae sus 16 categorías, las zonas I a V, la escala de septiembre de 2026 publicada y sus reglas: antigüedad por año (desde el
            mes siguiente), adicionales por zona desfavorable, títulos, fallo de caja, asistencia perfecta, cuota sindical y aportes solidarios.
            <strong> Verificá la escala contra el acuerdo homologado y un recibo del estudio.</strong>
          </Step>
          <Step title="Escala salarial: elegí el mes y usá “Generar escala del mes” con el aumento del acuerdo (por ejemplo, 1,8 %), o pegá la escala desde una planilla.">
            Para pegar: una fila por categoría y zona, con categoría, zona, básico y, si hay, la suma no remunerativa. Si una fila está mal, no
            se carga nada y se indica cuál corregir. Cada valor queda con su fuente.
          </Step>
          <Step title="Reglas: tipo (adicional, descuento o contribución), cálculo (% del básico, % de la remuneración, monto fijo, por año de antigüedad), a quién aplica (todos, afiliados, no afiliados), zonas, grupos, marca del colaborador y vigencia.">
            Cuando un monto cambia por paritaria, cargá una regla nueva con el mismo código desde el mes del cambio y cerrá la anterior con
            “hasta”. El aporte solidario de los no afiliados no puede pasar del 2 % (Ley 27.802).
          </Step>
          <Step title="Simulador: elegí categoría, zona, antigüedad, afiliación y marcas, y verificá el resultado contra el recibo del estudio." />
          <Step title="“Editar datos” → Tope indemnizatorio: el que publican las partes del convenio (tres veces el salario promedio, Ley 27.802), con su fuente.">
            Se usa en la liquidación final para limitar la base del art. 245. Para los colaboradores fuera de convenio se usa el tope más
            favorable de los convenios de la empresa.
          </Step>
          <Step title="En el legajo (“💼 2. Contrato & Convenio” → “📜 Convenio colectivo”): convenio, categoría, zona y los adicionales que dependen del colaborador (título, fallo de caja)." />
        </Steps>
      </ManualPart>

      <ManualPart id="sueldos" title="10. Liquidación de sueldos">
        <p style={{ margin: 0 }}>
          Cada mes se liquida una vez: se cargan las novedades, se calcula, se revisa, se cierra con los datos del último depósito y se
          entregan los recibos para firmar. Requiere la configuración de sueldos (punto 8) y, para los colaboradores en convenio, el convenio
          con la escala del mes (punto 9).
        </p>
        <Steps>
          <Step title="RRHH → Liquidación de Sueldos → elegí el mes y la fecha de pago → “➕ Nueva liquidación”.">
            Hay una sola liquidación mensual por mes. Entran todos los colaboradores que trabajaron en el mes; los que ingresaron o egresaron
            en el mes, por los días trabajados.
          </Step>
          <Step title="Novedades del mes: colaborador, tipo de novedad y cantidad o importe → “Agregar”.">
            Horas extra al 50 % y al 100 % (en horas), inasistencias injustificadas y licencias sin goce (en días, descuentan el sueldo y hacen
            perder la asistencia perfecta), licencias pagas (en días, no descuentan), “pierde la asistencia perfecta”, adelantos, embargos y
            otros haberes o descuentos (en pesos, con detalle).
          </Step>
          <Step title="“🧮 Calcular”.">
            Calcula cada recibo: básico de la escala y adicionales del convenio (o el sueldo del legajo si está fuera de convenio), horas extra
            sobre el valor hora, inasistencias, aportes (jubilación 11 %, Ley 19.032 3 %, obra social 3 %) con los topes de la base, cuota
            sindical y solidarios, adelantos y embargos. También calcula lo del empleador: contribuciones con la detracción, FAL (desde
            noviembre de 2026), obra social 6 %, ART y seguro de vida. Si falta un parámetro legal del mes, no calcula. Si un colaborador
            tiene un error (sin escala del mes, sin sueldo, neto negativo), lo lista y la liquidación no se puede cerrar hasta corregirlo y
            volver a calcular; los avisos (por ejemplo, un embargo mayor al 20 %) no frenan.
          </Step>
          <Step title="Revisá los recibos y los totales. Si cambiás una novedad, volvé a calcular.">
            El total “a pagar por F.931” es aportes más contribuciones, ART y seguro de vida. Compará el primer mes contra el recibo del estudio.
          </Step>
          <Step title="“Cerrar liquidación” con el período, la fecha y el banco del último depósito de aportes.">
            El art. 140 de la LCT exige ese dato en el recibo. Al cerrar, cada recibo queda fijo con su huella (SHA-256): si alguien lo
            modificara después, el recibo lo avisa.
          </Step>
          <Step title="“Recibo” en cada colaborador → “📥 Descargar PDF” o “🖨️ Imprimir”: sale original y duplicado.">
            Tiene los datos del empleador (de la configuración de la empresa), del trabajador, el período, los haberes con y sin aportes, los
            descuentos, el neto en números y en letras, el último depósito, la fecha y lugar de pago y las firmas.
          </Step>
          <Step title="Cuando el trabajador firma, “Marcar como firmado” con la fecha de la firma." />
          <Step title="Contabilidad → “🔴 ► CONTABILIZAR” con el módulo Sueldos: la liquidación cerrada genera el asiento AM-SUE-01." />
          <Step title="Para corregir una liquidación cerrada: “Reabrir”.">
            Vuelve a borrador, borra las huellas y firmas, y si ya estaba contabilizada genera el contra-asiento. Se corrige, se calcula, se
            cierra y se contabiliza de nuevo. Un borrador se puede borrar con sus novedades.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="vacaciones" title="11. Vacaciones">
        <p style={{ margin: 0 }}>
          En <Link to="/rrhh/vacaciones">RRHH → Vacaciones</Link> se registran los tramos de cada colaborador. La liquidación los toma sola:
          no se cargan como novedad.
        </p>
        <Steps>
          <Step title="Elegí el año de las vacaciones: las de 2026 se gozan de octubre de 2026 a abril de 2027.">
            Para cada colaborador se ven los días que corresponden, los tomados y los que quedan. Los días salen de la antigüedad al 31 de
            diciembre (art. 150): hasta 5 años, 14 días corridos; más de 5 y hasta 10, 21; más de 10 y hasta 20, 28; más de 20, 35. Si
            ingresó en el año y no llegó a trabajar la mitad de los días hábiles, corresponde un día cada 20 trabajados (art. 151).
          </Step>
          <Step title="Registrá el tramo: colaborador, fecha de inicio y días corridos. En la nota, la fecha en que se lo notificaste.">
            Se pueden dividir por acuerdo en tramos de al menos 7 días corridos; el último puede ser el saldo (Ley 27.802). Fuera del período
            de octubre a abril se avisa que hace falta acuerdo. El aviso al trabajador es con 30 días de anticipación, por escrito.
          </Step>
          <Step title="La liquidación del mes en que empieza el tramo paga todos sus días por adelantado.">
            Cada día vale el sueldo del mes dividido 25 (art. 155), más el promedio de los variables (horas extra y otros haberes
            remunerativos) de los meses cerrados del último semestre. Cada mes descuenta, a sueldo dividido 30, los días de vacaciones que
            caen en él: si el tramo sigue en el mes siguiente, ese mes descuenta los días que quedan.
          </Step>
          <Step title="Si la liquidación del mes ya está cerrada, el tramo no se carga ni se borra: reabrila primero.">
            Al cargar o borrar un tramo, la liquidación en borrador de esos meses queda para volver a calcular.
          </Step>
        </Steps>
      </ManualPart>

      <ManualPart id="aguinaldo" title="12. Aguinaldo">
        <Steps>
          <Step title="Cerrá primero la liquidación mensual de junio (o de diciembre).">
            El aguinaldo toma la mejor remuneración mensual del semestre de los meses cerrados en el sistema.
          </Step>
          <Step title="Liquidación de Sueldos → tipo “Aguinaldo” → mes junio o diciembre → “➕ Nueva liquidación”.">
            Es una liquidación aparte, con su recibo, la número 2 del mes.
          </Step>
          <Step title="Si algún mes del semestre lo liquidó el estudio, cargá la novedad “Mejor remuneración del semestre liquidada fuera del sistema”.">
            Al calcular, el sistema avisa qué meses del semestre no encontró. En el aguinaldo también se cargan embargos y otros descuentos.
          </Step>
          <Step title="“🧮 Calcular”.">
            Aguinaldo = mejor remuneración / 2 × días trabajados en el semestre / 180, con meses de 30 días y sin las licencias sin goce. Los
            aportes tienen su propio tope (la mitad de la base máxima, proporcional a los días) y no tienen mínimo. Las contribuciones
            detraen la mitad de la detracción mensual, proporcional. La ART va solo con la alícuota y el seguro de vida no se paga. Del
            convenio, solo se aplican los descuentos y contribuciones en porcentaje (cuota sindical, solidarios).
          </Step>
          <Step title="Revisá, cerrá con el último depósito, imprimí los recibos y contabilizá: es el mismo circuito de la liquidación mensual.">
            Con el aguinaldo cerrado, la mensual de ese mes no se reabre: primero se reabre el aguinaldo.
          </Step>
        </Steps>
        <Tip>El aguinaldo proporcional de un egreso va en la liquidación final (próxima etapa).</Tip>
      </ManualPart>

      <ManualPart id="lsd" title="13. Libro de Sueldos Digital y F.931">
        <p style={{ margin: 0 }}>
          Cada liquidación cerrada genera el archivo para importar en el Libro de Sueldos Digital de ARCA. Con ese archivo, ARCA arma el
          libro y la declaración jurada F.931.
        </p>
        <Steps>
          <Step title="Una sola vez: completá los datos que pide ARCA.">
            En Configuración → Empresa, el CUIT. En Configuración de sueldos, el código de actividad. En cada legajo: CUIL, código de
            localidad, código de obra social (6 dígitos), situación de revista, condición, modalidad de contratación, cónyuge, hijos y CBU (sin
            CBU se informa pago en efectivo).
          </Step>
          <Step title="Una sola vez (y cada vez que agregues un concepto): RRHH → Conceptos ARCA → revisá la asociación y descargá “Archivo de conceptos”.">
            Cada concepto del recibo (básico, horas extra, adicionales del convenio, descuentos) se asocia a un concepto de ARCA. El sistema
            propone uno; si tu estudio usa otro, cambialo. En ARCA: Libro de Sueldos Digital → Conceptos → importá ese archivo.
          </Step>
          <Step title="Cada mes: cerrá la liquidación y, en “Libro de Sueldos Digital y F.931”, tocá “🔎 Revisar”.">
            Lista lo que ARCA rechazaría (datos del legajo que faltan, liquidaciones anteriores del período sin cerrar, conceptos sin
            asociar) y muestra los totales para comparar con la F.931. Si hay errores, corregilos y volvé a revisar.
          </Step>
          <Step title="“⬇️ Descargar” el archivo e importalo en ARCA: Liquidaciones y DDJJ → el período (o “Nuevo período”) → Importar.">
            Si en el mes hay mensual y aguinaldo, se importan en orden: primero la 1 (mensual) y después la 2 (aguinaldo). El archivo de la 2
            lleva los datos para la F.931 acumulados de las dos, como pide ARCA.
          </Step>
          <Step title="En ARCA, generá la declaración jurada y compará sus totales con los del sistema antes de presentarla y pagar el VEP." />
        </Steps>
        <Tip>
          Antes de usarlo para presentar, el primer mes se valida importándolo en ARCA y comparándolo con la F.931 que hizo el estudio.
        </Tip>
      </ManualPart>

      <ManualPart id="final" title="14. Liquidación final">
        <Steps>
          <Step title="En el legajo, cargá la fecha de egreso (último día trabajado) y el estado “Desvinculado”.">
            El aguinaldo del semestre ya no lo incluye (cobra el proporcional en la final) y, al crear su liquidación final, la mensual de
            ese mes tampoco: los días del mes van en la final.
          </Step>
          <Step title="Liquidación de Sueldos → tipo “Liquidación final” → colaborador, causa del egreso y fecha de pago → “➕ Nueva liquidación”.">
            Causas: despido sin causa, renuncia, despido con justa causa, mutuo acuerdo (con la gratificación pactada), fin del período de
            prueba, vencimiento del plazo fijo, jubilación y fallecimiento. En el despido sin causa marcá si se otorgó el preaviso. Si
            algún mes del último año lo liquidó el estudio y fue mayor, cargá ese sueldo en “Mejor sueldo del año liquidado afuera”.
          </Step>
          <Step title="Novedades: horas extra, inasistencias, embargos u otros conceptos de los días del mes, como en la mensual." />
          <Step title="“🧮 Calcular”. El recibo final trae, según corresponda:">
            <ul style={{ margin: "4px 0 0" }}>
              <li><strong>Días trabajados del mes</strong> y <strong>SAC proporcional</strong> del semestre, con aportes (si la mensual del mes ya lo liquidó, no repite los días).</li>
              <li><strong>Vacaciones no gozadas</strong> (art. 156): los días del año proporcionales a lo trabajado, menos los ya gozados, a sueldo / 25, con su SAC.</li>
              <li><strong>Indemnización por antigüedad</strong> (art. 245, Ley 27.802): un sueldo por año o fracción de más de 3 meses. La base es la mejor remuneración mensual del último año sin aguinaldo, vacaciones ni premios no mensuales; las horas extra y otros variables entran promediados si se cobraron al menos 6 meses. Con el tope del convenio, sin bajar del 67 % de esa base. La mitad por fallecimiento y por fin de un plazo fijo de más de un año.</li>
              <li><strong>Preaviso</strong> no otorgado: 1 mes (hasta 5 años de antigüedad) o 2 meses, con su SAC; nada en el período de prueba (6 meses).</li>
              <li><strong>Integración del mes de despido</strong>: los días que faltan hasta fin de mes, con su SAC.</li>
            </ul>
            Las indemnizaciones, el preaviso, la integración y las vacaciones no gozadas no llevan aportes. Los avisos indican, por
            ejemplo, si el convenio no tiene tope cargado o si el egreso fue en el período de prueba.
          </Step>
          <Step title="Revisá contra el cálculo del estudio, cerrá, imprimí el recibo y contabilizá: es el mismo circuito que la mensual." />
          <Step title="Con la liquidación cerrada, “📄 Certificado de trabajo (art. 80)”: datos de la relación, función y remuneraciones y aportes liquidados en el sistema.">
            Se entrega dentro de los 45 días hábiles del egreso. Completá a mano las capacitaciones realizadas.
          </Step>
          <Step title="Importá la liquidación final en el Libro de Sueldos Digital como las demás: es una liquidación más del período." />
        </Steps>
        <Tip>
          No calcula las indemnizaciones agravadas ni las de casos especiales (embarazo, matrimonio, representantes gremiales,
          incapacidad, fuerza mayor): esos casos se liquidan con el estudio.
        </Tip>
      </ManualPart>
    </HelpManual>
  );
}
