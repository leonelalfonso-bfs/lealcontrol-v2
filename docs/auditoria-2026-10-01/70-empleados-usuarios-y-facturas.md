# Empleados, usuarios y facturas de proveedores: plan (21 de diciembre de 2026)

Para programar con Claude Code. Basado en `main` al 21/12/2026 (PR #256) y revisado contra el código el 22/12/2026. Es un diseño: nada de esto está programado. Valen las reglas de `AGENTS.md` y `GEMINI.md`.

## Resumen

| Etapa | Qué deja funcionando | PRs |
| --- | --- | --- |
| 1. Empleado y usuario vinculados | El sistema sabe qué usuario es qué empleado, sin duplicar personas | 3 |
| 2. Facturas para revisar | Las facturas que llegan a la casilla de administración quedan leídas y listas para confirmar | 5 |

La etapa 2 no depende técnicamente de la 1. La 1 va primero porque es chica y la necesitan los gastos de técnicos y la app del técnico.

**Regla central: la IA lee y propone; una persona confirma.** Nada se carga, se paga ni se envía solo.

## Decisiones del dueño

Cada una trae una propuesta. Si no hay cambios, se programa así.

| # | Decisión | Propuesta |
| --- | --- | --- |
| 1 | Quién vincula empleados con usuarios | Solo quien administra usuarios |
| 2 | Qué pasa con el acceso al dar de baja a un empleado | Se avisa y se ofrece desactivarlo; no se desactiva solo |
| 3 | Quién ve "Facturas para revisar" | Quien tiene Compras en nivel Cargar y permiso de costos |
| 4 | Qué lee la IA en la casilla de administración | Solo mails con PDF o imagen adjuntos; el resto no se manda a la IA. **Confirmado:** administración es una casilla propia (ver "Casillas de la empresa") |
| 5 | Desde cuándo se leen mails | Desde el día en que se activa, sin historial |
| 6 | Factura con diferencia entre la suma y el total | No se puede cargar hasta que cierre. Se tolera la misma diferencia de redondeo que al importar Mis Comprobantes, y se corrige en la misma pantalla |

## Etapa 1: empleado y usuario vinculados

### Cómo está hoy

- `hr."Employees"` y `public.tenant_users` están en la base de cada empresa, sin relación entre sí.
- Flota, RRHH y rendiciones guardan `EmployeeId`. Calidad (`QualityPersonnelAuthorization`) y Metrología (`MetrologySignatory`) guardan `UserId`.
- Dar de baja a un empleado no toca su usuario.
- `DeleteTenantUserCommand` **borra la fila** del usuario. Las autorizaciones y firmas de Calidad y Metrología quedan apuntando a un usuario que ya no existe.

### Diseño

- Columna `"UserId" uuid NULL` en `hr."Employees"`, con índice único parcial por empresa: un usuario corresponde a un solo empleado.
- Columna `"IsExternal" boolean NOT NULL DEFAULT false` en `public.tenant_users`, para el contador, auditores y similares.
- Cada usuario queda en uno de tres estados: vinculado, externo o **sin definir**.
- Cada dato tiene un dueño:
  - **Empleado:** nombre, DNI, CUIL, puesto, teléfono, mail personal.
  - **Usuario:** mail de acceso, contraseña, perfil y permisos.
  - En un usuario vinculado, el nombre se muestra desde el empleado y no se edita en Usuarios.
- Calidad y Metrología **siguen con `UserId`**. No se migran registros históricos: son evidencia de ISO 17025.

### PR 1.1: vínculo y API

- Columnas e índice con SQL idempotente, siguiendo el patrón de cada módulo.
- Endpoints propios para vincular y desvincular. No pasan por `POST` ni `PUT /hr/employees`.
- **Cuidado:** `POST /hr/employees` guarda el `Employee` que recibe. Hay que ignorar ahí el `UserId`, o cualquiera con RRHH podría vincular. `PUT /hr/employees/{id}` hoy copia campo por campo y no lo tomaría, pero se cubre con una prueba para que no se rompa.
- Validar que el usuario exista en la misma empresa, esté activo, no sea externo y no esté vinculado a otro empleado.
- Servicio común para resolver "empleado del usuario actual" y "usuario de este empleado". Interfaz en `BuildingBlocks`, para que Flota y Finanzas no dependan de RRHH.
- **Pruebas:** vínculo duplicado, usuario de otra empresa, usuario externo, sin permiso, y `UserId` enviado en el alta y en la edición de un empleado.

### PR 1.2: pantallas y primera carga

- En la ficha del empleado: bloque "Acceso al sistema", con usuario vinculado, último ingreso y botones Vincular o Quitar.
- En Usuarios y permisos: columna "Persona" (empleado, externo o sin definir) y filtro "Sin definir".
- Página "Ordenar usuarios": propone pares y el administrador confirma uno por uno.
  - Primero, por mail exacto (el empleado ya tiene `Email`).
  - Después, por nombre y apellido sin acentos y sin importar el orden.
  - Con dos candidatos no propone ninguno: se elige a mano.
- Ayuda de RRHH y de Configuración actualizada.

### PR 1.3: bajas y borrado seguro

- Al dar de baja a un empleado vinculado: avisar que conserva acceso y ofrecer **desactivar** el usuario. Respetar la regla del último administrador.
- Aviso nuevo `hr.terminated-with-access`: empleados dados de baja con usuario activo. Sumar el código a `PersonalNoticesApiTests.cs`.
- Eliminar un usuario solo si no está vinculado ni figura en Calidad o Metrología. Si figura, ofrecer desactivarlo.

### Terminada cuando

- [ ] Todos los usuarios activos están vinculados o marcados como externos.
- [ ] Un empleado sin usuario y un usuario externo funcionan igual que antes.
- [ ] Una baja con acceso activo aparece en "Mis avisos".
- [ ] Las autorizaciones y firmas anteriores se ven igual que antes.

## Etapa 2: facturas para revisar

### Lo que ya existe y se reutiliza

| Pieza | Para qué |
| --- | --- |
| `EmailMessage` (`MailAccountId`) y `EmailAttachment` (`Data`) | Saber a qué casilla llegó y tomar el adjunto |
| `CreatePurchaseInvoiceCommand` | Única forma de crear la factura; ya valida repetidas y período contable |
| `FiscalVoucherCodes` | Traducir el tipo de comprobante del QR |
| `ArcaFiscalQrBuilder` | Referencia del formato del QR, para hacer el lector inverso |
| `IArcaFiscalGateway.VerifyReceivedVoucherAsync` | Constatar en ARCA el CAE |
| `PurchaseArcaVoucher` | Cruzar con "Mis Comprobantes" importados |
| `IFileStorage` | Guardar el original |
| `AiSettings`, `AiUsage` | Clave, tope mensual y registro de gasto |

### Lo que falta

- `IAiClient` solo manda texto: no lee fotos ni PDF escaneados.
- `EmailAttachmentTextExtractor` corta en 2.500 caracteres por adjunto. Sirve para clasificar mails, no para leer una factura.
- `AiMailReader` lee **todas** las casillas conectadas. `MailAccount` no dice para qué se usa cada casilla: solo tiene `IsDefaultSender`.
- La factura de compra no guarda el archivo original.

### Circuito

1. Llega un mail con adjuntos a la casilla de administración (directo, WhatsApp reenviado o foto de un papel).
2. Cada PDF o imagen se guarda como comprobante recibido.
3. Se busca el QR de ARCA. Si está, CUIT, tipo, punto de venta, número, fecha, total, moneda y CAE salen de ahí.
4. La IA completa lo que falta: vencimiento, neto, IVA por alícuota, percepciones y detalle.
5. El sistema controla y asigna un estado.
6. Administración revisa, corrige y toca **Cargar**.

**Si el QR y la IA no coinciden, vale el QR** y el campo se marca para revisar.

### Estados

| Estado | Cuándo | Se puede cargar |
| --- | --- | --- |
| Leyendo | Recién llegó | No |
| Lista | Todo leído y sin diferencias | Sí |
| Revisar | Algún campo dudoso o proveedor nuevo | Sí, después de confirmarlo |
| No cierra | La suma no da el total | No |
| Repetida | Ya cargada, o mismo archivo ya recibido | No |
| No es factura | Remito, resumen, recibo u otro | No; se descarta o se corrige |
| Error | No se pudo leer | Sí, con carga a mano |
| Cargada / Descartada | Cerrada | No |

### Casillas de la empresa

La empresa no usa casillas personales: cada área tiene una general. El sistema tiene que saber para qué es cada una.

| Uso | Casilla | Qué hace el sistema con sus mails |
| --- | --- | --- |
| Comercial | ventas@ | La IA comercial los lee (oportunidades, contactos, propuestas). Es el valor por defecto de una casilla nueva |
| Servicios | servicios@ | Órdenes de servicio, remitos, trámites con organismos de certificación. Sin IA comercial |
| Administración | admin@ | Facturas para revisar (esta etapa). Pagos y cobranzas, más adelante. Sin IA comercial |
| Metrología | metrologia@ | Informes de calibración y pedidos de fecha. Sin IA comercial |
| RRHH | rrhh@ | Avisos de ingreso a planta con la documentación del personal, y temas del personal ([plan 71](71-legajo-del-personal.md)). Sin IA comercial |
| Gerencia | gerencia@ | Sin ninguna IA |

- **Hecho (22/12/2026):** el uso se elige en Configuración → Comunicaciones. Decide qué lee la IA (solo lo comercial) y quién ve la casilla: Comercial y Servicios, todos los que usan Comunicaciones; Administración, Finanzas o Compras; Metrología, Metrología o Calidad; RRHH, solo RRHH; Gerencia, quien administra la empresa.
- Un mail recibido en dos casillas de distinto uso queda en las dos, en conversaciones separadas. Solo Comercial y Servicios avisan "sin atender".
- Fuera de este plan, y para más adelante: con qué casilla sale cada documento (presupuestos desde ventas@, órdenes de pago desde admin@, certificados desde metrologia@).

### PR 2.1: recepción, sin IA

- (Hecho) Uso de cada casilla en `MailAccount` (Comercial, Servicios, Administración, Metrología, RRHH, Gerencia), elegido en la configuración de la casilla. `AiMailReader` lee **solo** las comerciales.
- Tabla `purchases.invoice_inbox`: mail y adjunto de origen, huella SHA-256, archivo, estado, datos leídos, de dónde salió cada dato, factura creada, quién cerró y cuándo.
- Proceso que toma los adjuntos nuevos. Correrlo dos veces no duplica: índice único por empresa y huella.
- Acepta PDF, JPG y PNG. Ignora imágenes incrustadas y firmas. Lo no admitido se muestra con el motivo.
- Subida manual de un archivo, con el mismo circuito.
- El código que une Comunicaciones con Compras va en `src/Host/LealControl.Api`.

### PR 2.2: lectura del QR

**Empezar con una prueba corta.** Hoy no hay ninguna biblioteca para leer QR ni para convertir PDF en imagen. Comparar opciones con las facturas de muestra y mostrarle al dueño el resultado antes de sumar dependencias. Controlar licencia, mantenimiento y que funcione en el contenedor `aspnet:10.0`.

- Probar primero sin renderizar: `PdfPig`, que ya está en el proyecto, saca las imágenes incrustadas del PDF. En la mayoría de las facturas electrónicas el QR es una de ellas, así que alcanzaría con sumar un lector de QR.
- Medir cuántas facturas dibujan el QR como vectores. Solo esas necesitarían un renderizador de PDF, que trae dependencias nativas.

- Lector inverso de `ArcaFiscalQrBuilder`. Aceptar direcciones de `afip.gob.ar` y `arca.gob.ar`.
- Leer los datos desde el texto del QR. **Nunca abrir la dirección.**
- Validar formato, dígito verificador del CUIT, y que el receptor sea la empresa. Si es otro CUIT, marcar "No está a nombre de la empresa".
- Un PDF con varios QR distintos: separar en comprobantes o marcar "Revisar". No quedarse con el primero sin avisar.
- **Pruebas:** QR válido, dañado, ausente, otro receptor y nota de crédito. Todos generados con datos inventados.

### PR 2.3: lectura con IA

- Extender `IAiClient` para mandar imágenes y PDF, sin romper los usos actuales ni los dobles de prueba. El PDF va entero como documento, no como texto recortado por `EmailAttachmentTextExtractor`. Antes, revisar la documentación vigente: <https://platform.claude.com/docs/en/build-with-claude/pdf-support>.
- Empezar con `AiModels.Reader`. Subir de modelo solo si la muestra no alcanza.
- Función propia en `AiUsage` (`invoice-reading`), con el mismo tope mensual. Al llegar al tope, los comprobantes esperan y se pueden cargar a mano.
- Respuesta con esquema fijo. Un dato que no se ve vuelve **vacío, nunca inventado**, y cada campo indica si es dudoso.
- **El contenido de la factura es dato, no instrucción.** Un texto dentro del PDF no puede cambiar el estado ni saltear controles.
- **Nunca** tomar CBU, alias o cuenta bancaria de una factura para actualizar un proveedor. Es una vía común de estafa.
- La suma, los estados y las repetidas los calcula el sistema, no la IA.
- **Pruebas** con IA falsa: campos vacíos, suma que no da, respuesta cortada, tope alcanzado y texto malicioso.

### PR 2.4: pantalla y carga

- Página `/compras/para-revisar`, según la muestra aprobada: lista, original y datos lado a lado; en el celular, uno debajo del otro.
- Solo clases y tokens del sistema de diseño, en modo claro y oscuro. La muestra es referencia visual: no copiar sus estilos sueltos.
- "Cargar" usa `CreatePurchaseInvoiceCommand` y vincula el original. Dos toques o dos personas a la vez crean **una** sola factura.
- Buscar repetidas por **CUIT**, tipo, punto de venta y número. Hoy se compara por `SupplierId` y se escaparía si el proveedor está dos veces en el Directorio, cosa posible porque no hay índice único por CUIT.
- Proveedor nuevo: mostrar los datos del padrón de ARCA y crearlo solo al confirmar.
- Si existe un `PurchaseArcaVoucher` del mismo comprobante, vincularlo con `ArcaVoucherId`.
- Sugerir la categoría según las últimas facturas del proveedor.
- La ficha de la factura muestra el original. Las rutas cuelgan de `/api/v1/purchases`, que ya pide permiso de costos.
- Ayuda de Compras actualizada.

### PR 2.5: controles y avisos

- Botón "Constatar en ARCA" en la revisión, con el servicio que ya existe. Si ARCA no responde, se avisa y no bloquea.
- Lista "Figuran en ARCA y no llegaron": comprobantes importados sin factura cargada ni comprobante recibido.
- Aviso `purchases.invoices-to-review`: cantidad pendiente y la más vieja. Sin importes para quien no los ve.

### Prueba con facturas reales

- Juntar 20: 8 PDF por mail, 6 fotos de papel, 3 reenviadas de WhatsApp y 3 difíciles (varias páginas, percepciones, foto torcida).
- **No subirlas a GitHub ni usarlas en las pruebas automáticas: el repositorio es público.** Se prueban en staging.
- Incluir fotos sacadas con iPhone: pueden llegar en formato HEIC, que este plan no lee. Si pasa, decidir entre convertirlas o mandarlas como JPG.
- Anotar por factura: campos bien, campos mal, si avisó la duda y costo.

### Terminada cuando

- [ ] **Ninguna** factura queda "Lista" con un dato fiscal o importe equivocado. Dudar de más es aceptable; equivocarse en silencio, no.
- [ ] Con QR legible, sus datos coinciden en todas.
- [ ] Reenviar el mismo mail no genera otra factura.
- [ ] Los mails sin comprobantes de esa casilla no se mandan a la IA.
- [ ] Administración trabajó una semana en staging y confirma que tarda menos que cargando a mano.

## Fuera de este plan

- Cobranzas, gastos de técnicos con foto y órdenes de compra: siguientes entregas del asistente.
- App del técnico: en espera, con muestra aprobada.
- Pago automático y vinculación automática con órdenes de compra o recepciones.
- Lectura directa de WhatsApp: se reenvía al mail.

## Textos para Claude Code

Un PR por conversación. El siguiente arranca cuando el anterior está fusionado.

**Para empezar la etapa 1:**

```text
Leé AGENTS.md, GEMINI.md, docs/CONTINUIDAD.md y
docs/auditoria-2026-10-01/70-empleados-usuarios-y-facturas.md.
Vamos a hacer solo el PR 1.1. Antes de programar, revisá el código actual,
decime si algo del plan ya no coincide y mostrame el diseño de tablas y
endpoints. Esperá mi OK.
```

**Para cada PR siguiente (cambiar el número):**

```text
Leé AGENTS.md, GEMINI.md y el plan 70. Seguimos con el PR 1.2.
Confirmá que el anterior esté en main, mostrame el diseño y esperá mi OK.
Al terminar: pruebas, Ayuda actualizada, PR con descripción completa,
staging, y explicame qué tengo que probar.
```

**Para el PR 2.2, que empieza con una prueba:**

```text
Leé AGENTS.md y el plan 70. Del PR 2.2 hacé primero la prueba corta de
lectura de QR, sin sumar dependencias al proyecto. Las facturas de muestra
están en una carpeta fuera del repositorio que te voy a indicar: no las
copies al repo ni escribas sus datos en ningún archivo. Mostrame cuántas
lee cada opción y su licencia, y esperá que elija.
```
