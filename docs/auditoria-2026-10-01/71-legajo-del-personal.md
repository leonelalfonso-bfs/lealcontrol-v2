# Legajo del personal: plan (22 de diciembre de 2026)

Para programar con Claude Code. Basado en `main` al 22/12/2026 y en la revisión de la carpeta de RRHH de la empresa (estructura y nombres de archivo, sin abrir documentos de personas) y del pedido escrito de administración. Es un diseño: nada de esto está programado. Valen las reglas de `AGENTS.md` y `GEMINI.md`.

Va junto con la etapa 1 del [plan 70](70-empleados-usuarios-y-facturas.md) (empleado y usuario vinculados), que es su base.

## Resumen

| Etapa | Qué deja funcionando | PRs |
| --- | --- | --- |
| L1. Legajo único | Una ficha por persona con su vinculación, su puesto, lo que le falta y lo que vence, con avisos | 3 |
| L2. Contratados, capacitaciones e ingresos a planta | Control mensual de contratados, capacitaciones con vencimiento, y aviso de ingreso preparado desde la orden de servicio | 3 |
| L3. Recibos | Acreditaciones adjuntas y firma del empleado desde su usuario | 2 |

Orden: etapa 1 del plan 70, después L1, L2 y L3. Vehículos (fotos y cuotas del seguro) va aparte, en el plan de Flota.

**Regla central: el sistema prepara y avisa; una persona envía.** Ningún mail con documentación personal sale solo.

## Decisiones del dueño

| # | Decisión | Resuelto |
| --- | --- | --- |
| 1 | Cómo se cargan los autónomos | Dos casos: socios que son empleados y además aportan como autónomos (se manejan como empleados) y contratados monotributistas o autónomos (sin sueldo por el sistema) |
| 2 | Requisitos por puesto o por empleado | Por puesto, con agregados y eximiciones por persona |
| 3 | Ingresos a planta | Son muchas plantas y no todas piden lo mismo. Las que tienen portal propio (Certronic, SICOP u otros) se manejan aparte. Al resto se le manda un aviso con lo básico al asignar personal, y lo que el cliente pida se agrega a esa planta |
| 4 | Desde qué casilla salen los avisos de ingreso | rrhh@, así los ingresos quedan separados de servicios@ |

## Cómo está hoy

- `EmployeeDocument` guarda tipo, categoría (ingreso o egreso), fechas y el archivo **como data URL en una columna de texto** (`FileUrl`). Flota, los manuales y los documentos de empresa usan `IFileStorage`.
- El estado del documento ("Presentado", "Pendiente", "Vencido") **se carga a mano**. No hay aviso de vencimientos del legajo en "Mis avisos": solo una cuenta en el tablero de RRHH. `CompanyDocumentNotices` y los avisos de Flota sí existen.
- Licencia, LINTI, carnet de autoelevador y apto médico están en Flota como credenciales (`CredentialType`). DNI, licencia y preocupacional están en el legajo de RRHH. `PlantAccessPacket` junta las dos fuentes.
- `ContractType` no contempla contratados. No hay control mensual de pagos de autónomos o monotributo.
- `OrganizationPosition` tiene un solo ocupante (`AssignedEmployeeId`) y el puesto del empleado es texto libre (`JobTitle`).
- Faltan: aptitud del examen médico, antecedentes penales, IERIC, capacitaciones con certificado y vencimiento, credenciales por planta, reposición de EPP, seguro de accidentes personales de contratados.
- `Payslip` ya tiene no remunerativo, descuentos sindicales y `SignedAtUtc`. No tiene adjuntos de acreditación ni firma del empleado.
- Las pruebas cubren sueldos, áreas, manuales e ingreso a planta. **No hay pruebas de alta, edición, documentos ni EPP.**

## Etapa L1: legajo único

### Diseño

- **Vinculación** de la persona: `Dependencia` o `Contratado`. Los contratados no entran en la liquidación de sueldos ni en el Libro de Sueldos.
- Marca **"También aporta como autónomo"** para socios que son empleados: el legajo pide la constancia mensual de autónomos.
- **Puesto**: el empleado apunta a un `OrganizationPosition`; un puesto admite varias personas. El organigrama sigue funcionando con el ocupante principal.
- **Catálogo de tipos de documento**, por empresa, con: nombre, si vence y cada cuánto, si lleva archivo, si es de ingreso, egreso o periódico. Viene precargado con los tipos actuales más los que faltan (ver arriba). Los de Flota (`CredentialType`) pasan al catálogo; Flota los lee del legajo.
- **Requisitos por puesto**: lista de tipos obligatorios. Por persona se puede **agregar** o **eximir** un requisito, con motivo.
- **Estado calculado**: vigente, por vencer (según días de aviso del tipo), vencido o faltante. Nunca se carga a mano.
- **Legajo completo**: porcentaje de requisitos vigentes, visible en la lista y la ficha.

### Estado (22/12/2026)

L1 hecha en un solo PR: vinculación, puesto, catálogo, requisitos por puesto y por persona, estado calculado, porcentaje, aviso `hr.documents-expiring`, archivos nuevos a `IFileStorage` y Ayuda. Los archivos viejos (data URL) no hizo falta moverlos: el 22/12/2026 se contaron en producción y no había ninguno en las seis empresas.

Hecho después: licencia, LINTI, autoelevador y apto de choferes y técnicos se cargan en el legajo y Flota los lee de ahí. Los de la tabla vieja (`fleet."PersonCredentials"`) se copian solos una vez; esa tabla queda de respaldo.

### PR L1.1: datos y migración

- Columnas y tablas con SQL idempotente, siguiendo el patrón del módulo.
- Archivos del legajo y de EPP a `IFileStorage`. Migración de los data URL existentes con un proceso que se puede correr dos veces sin duplicar; en producción, por script con prueba en seco y respaldo previo.
- Credenciales de Flota al legajo: sin perder fechas ni archivos. Flota lee del legajo.
- `UserId` del empleado no se toca acá (es del plan 70).
- **Pruebas:** alta, edición y baja del empleado; documentos con y sin vencimiento; estado calculado; migración repetida; Flota sigue mostrando las credenciales.

### PR L1.2: puestos y requisitos

- Requisitos en la ficha del puesto. Agregados y eximiciones en la ficha de la persona.
- Ficha del empleado con "Qué le falta" y "Qué vence", y botón para subir cada uno.
- Lista de personal con legajo completo en porcentaje y filtro "con faltantes o vencidos".
- **Pruebas:** cambio de requisito del puesto se refleja en todos; eximición con motivo; persona sin puesto.

### PR L1.3: avisos

- Aviso `hr.documents-expiring`: vencidos y por vencer del legajo, para quien tiene RRHH. Sumar el código a `PersonalNoticesApiTests.cs`.
- Ayuda de RRHH reescrita como manual del circuito: alta, legajo, vencimientos, baja.

### Terminada cuando

- [ ] Cada persona activa tiene puesto y vinculación.
- [ ] Ningún documento tiene el estado cargado a mano.
- [ ] Los documentos de una persona están en un solo lugar.
- [ ] Un vencimiento próximo aparece en "Mis avisos".

## Etapa L2: contratados, capacitaciones e ingresos a planta

### PR L2.1: contratados y autónomos

Hecho: el pago se controla por mes (`DocumentTypes.MonthlyDueDay`, `EmployeeDocuments.Period`), con plazo el día 20 editable por empresa; pantalla RRHH → Contratados y autónomos (`GET /hr/monthly-control`); y "Mis avisos" muestra el pago del mes o el seguro que falta, aunque nunca se haya cargado.

- Requisito mensual "Pago de monotributo o autónomos" para contratados y para quienes aportan como autónomos. Falta el del mes: aparece en "Qué le falta" y en el aviso.
- Seguro de accidentes personales obligatorio para contratados (no tienen ART), con vencimiento.

### PR L2.2: capacitaciones y EPP

Hecho: categoría "Capacitacion" en el catálogo; RRHH → Capacitaciones (`/hr/trainings`) con la grilla por persona y la carga grupal con un solo archivo; EPP con reposición, constancia firmada y aviso `hr.epp-replacement`. Calidad no registra quién hizo cada curso: PG06-R01 es el programa anual (texto libre) y sigue ahí. El certificado y su vigencia están solo en el legajo. La carga de EPP nunca había funcionado (la pantalla llamaba a rutas inexistentes).

- Capacitación como tipo del catálogo con fecha, certificado y vigencia (por ejemplo, manejo defensivo o la anual de higiene y seguridad). Se pueden exigir por puesto.
- Revisar antes si Calidad ya registra capacitaciones (`QualityEntities.cs`) para no duplicar: una sola fuente.
- EPP con fecha de reposición y aviso.

### PR L2.3: ingresos a planta

Hecho: RRHH → Ingresos a planta (`/hr/plant-access`), con lo básico de la empresa, lo que pide cada cliente y las órdenes de Flota que faltan avisar. El mail se arma en el servidor, sale solo desde rrhh@ (o la casilla que se elija) y solo al contacto de ingresos (`IOutgoingMail`, implementado por Comunicaciones); la bandeja guarda el mensaje sin los archivos. Constancia en `hr.PlantAccessDeliveries` y aviso `hr.plant-access`. El apto médico no va entre lo básico de arranque por ser un dato de salud: se tilda si hace falta.

Cada cliente con planta tiene un **modo de ingreso**:

| Modo | Qué hace el sistema |
| --- | --- |
| No pide nada | Nada |
| Aviso por mail | Al asignar personal o vehículos a una orden de servicio de ese cliente, prepara el mail **desde rrhh@** con la documentación básica de la empresa y de cada persona. Una persona lo revisa y lo envía |
| Portal propio | No se toca el portal. La orden muestra "Cargar en el portal" con los archivos listos para bajar y una tilde de hecho |

- Documentación básica: la define la empresa una vez (por ejemplo, certificado de cobertura de ART con nómina, seguro de vida obligatorio, DNI y apto médico de cada persona).
- **Lo que pide esta planta**: tipos adicionales por cliente. Si el cliente responde pidiendo algo, se agrega ahí y va incluido la próxima vez.
- Antes de enviar, avisa si alguien asignado tiene algo vencido o que vence antes de la fecha del trabajo.
- La documentación personal solo va al **contacto de ingresos** configurado en el cliente. Sin contacto, no se prepara el mail.
- El ZIP de `PlantAccessPacket` usa las mismas reglas.
- **Pruebas:** cliente sin aviso, con aviso, con portal; persona con documento vencido; cliente sin contacto de ingresos; pedido adicional de la planta.

### Terminada cuando

- [ ] Un contratado sin el pago del mes aparece en "Mis avisos".
- [ ] Asignar técnicos a una orden de un cliente con aviso deja el mail listo en rrhh@ sin enviarlo.
- [ ] Ningún documento personal sale a un contacto que no sea el de ingresos del cliente.

## Etapa L3: recibos

Depende de la etapa 1 del plan 70.

### PR L3.1: acreditaciones

- Adjuntar al recibo, o a la liquidación del mes, el comprobante de acreditación bancaria y los anticipos.
- Verificar en el recibo impreso el no remunerativo y los descuentos sindicales, que ya calcula la liquidación.

### PR L3.2: firma del empleado

- Antes de programar, revisar la normativa vigente sobre recibo de sueldo digital y firma del empleado, y mostrarle al dueño qué exige.
- El empleado entra con su usuario a una parte mínima del sistema (sus recibos), ve el recibo y lo firma. Queda registrado quién, cuándo y la huella del recibo (`ContentHash`).
- Alternativa sin portal: subir el recibo firmado en papel.

## Fuera de este plan

- Vehículos: fotos de frente, laterales y atrás; vencimiento mensual de las cuotas del seguro; dos seguros para el autoelevador (responsabilidad civil y técnico). Va en el plan de Flota.
- Carga en portales de ingreso de terceros: no se automatiza.

## Datos reales

**No subir documentos ni nombres del personal a GitHub ni usarlos en las pruebas: el repositorio es público.** Las pruebas usan personas inventadas. La revisión con datos reales se hace en staging.
