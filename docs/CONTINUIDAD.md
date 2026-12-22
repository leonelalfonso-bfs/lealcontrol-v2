# LealControl v2: continuidad

Actualizado el 8 de octubre de 2026. Leer este documento primero. La versión anterior (2 y 3 de octubre) está en [archivo/continuidad-2026-10-03.md](auditoria-2026-10-01/archivo/continuidad-2026-10-03.md).

## Estado

| Entorno | Carpeta del VPS | Versión |
| --- | --- | --- |
| Producción: erp.lealcontrol.com | `/opt/lealcontrol-v2` | `main`, deploy automático tras CI verde |
| Staging: v2.lealcontrol.com | `/opt/lealcontrol-staging` | Lo que se despliegue con "Deploy staging" (input `ref`) |

- **Deploy:**
  - al fusionar a `main` corre el CI y, si da verde, "Deploy production";
  - el deploy entra por SSH (puerto 5280) con una clave restringida a `/usr/local/bin/leal-deploy`;
  - hace backup, levanta, ejecuta el smoke test y vuelve atrás si falla.
  - Staging: `gh workflow run deploy-staging.yml --ref main -f ref=<sha>`.
- **Configuración** (#88 y siguiente): secciones Empresa, Facturación ARCA, Cobros y bancos, Documentos, Comunicaciones (correo, WhatsApp y redes), Usuarios y Respaldo, cada una con su ruta `/configuracion/...`.
  - Los datos bancarios se cargan una sola vez, en Cobros y bancos; de ahí los toman el PDF y la FCE.
  - Las plantillas de documentos se guardan en el servidor, en `tenant_settings."DocumentTemplatesJson"`.
  - Las empresas nuevas arrancan sin datos de ejemplo.
- **Emisión ARCA:** **encendida en producción** desde el 8/10/2026 (punto de venta 6; primera factura A 0006-00000003). Antes: apagada. Procedimiento de encendido: [61](auditoria-2026-10-01/61-encendido-produccion-arca.md). En staging está activa contra homologación.

## Documentos vigentes

| Tema | Documento |
| --- | --- |
| Seguridad y rendimiento | [54](auditoria-2026-10-01/54-seguridad-y-rendimiento.md) |
| Buscadores | [55](auditoria-2026-10-01/55-buscadores-normalizados.md) |
| Estructura Instrumento y ⌘K | [56](auditoria-2026-10-01/56-estructura-instrumento.md) |
| Tablero Hoy | [57](auditoria-2026-10-01/57-tablero-hoy.md) |
| .NET 10 y desarrollo local | [58](auditoria-2026-10-01/58-migracion-dotnet10.md) |
| Facturación electrónica ARCA (A, B, notas, USD, FCE) | [59](auditoria-2026-10-01/59-facturacion-electronica-arca.md) |
| Cobranzas, diferencia de cambio, cuenta corriente, saldos | [60](auditoria-2026-10-01/60-cobranzas-cuenta-corriente-saldos.md) |
| Encendido de la emisión en producción | [61](auditoria-2026-10-01/61-encendido-produccion-arca.md) |
| Diagnóstico general y plan | [62](auditoria-2026-10-01/62-estado-general-y-plan.md) |
| Respaldos y prueba de restauración | [63](auditoria-2026-10-01/63-respaldos.md) |
| Flota y órdenes de servicio: plan y avance | [64](auditoria-2026-10-01/64-flota-plan.md) |
| Permisos personalizados y avisos personales: plan (prioridad actual) | [65](auditoria-2026-10-01/65-permisos-y-avisos-plan.md) |
| Empleados y usuarios vinculados; facturas de proveedores leídas desde la casilla de administración: plan | [70](auditoria-2026-10-01/70-empleados-usuarios-y-facturas.md) |
| Legajo del personal: puestos, requisitos, vencimientos, contratados, ingresos a planta y recibos: plan | [71](auditoria-2026-10-01/71-legajo-del-personal.md) |

## Próximos pasos (en orden)

Hecho el 8/10/2026:
- emisión ARCA encendida en producción;
- respaldos completos, cifrados y con restauración probada, más alertas ([63](auditoria-2026-10-01/63-respaldos.md));
- Configuración reorganizada;
- Comunicaciones etapa 1 (oportunidad, descartar, enviar documentos);
- Flota 1a y 1b.

Hecho del 9 al 13/10/2026:
- permisos personalizados P1 a P3;
- avisos personales A1;
- Flota 2a (personas y licencias), 2b (mantenimiento, combustible y costos) y 3 (órdenes de servicio y agenda; desde el 22/12/2026 están en Ventas).
- Cierre de servicio: remito previo sin repuestos, cierre con lo usado y sus precios, y factura de uno o varios remitos (ver [64](auditoria-2026-10-01/64-flota-plan.md), sección 4a bis).
- WhatsApp por Evolution API dado de baja por completo: código, tabla `whatsapp_connections`, conversaciones y mensajes de WhatsApp, variables `WHATSAPP_*` y red de Docker. El envío de documentos queda por correo. WhatsApp vuelve con la API oficial de Meta (etapa 2).

1. **Casilla del sistema A2** ([65](auditoria-2026-10-01/65-permisos-y-avisos-plan.md)). Espera la cuenta de Brevo y el DNS de lealcontrol.com.
2. **Manuales de Ayuda:** cada módulo que se toque termina con su Ayuda como manual del circuito completo (Flota ya está, con `components/help/HelpManual.tsx`).
3. **Contabilidad** ([67](auditoria-2026-10-01/67-contabilidad-diagnostico.md)): C0 hecho (sin Libro IVA falso, asientos validados, numeración única); C1 hecho (Ventas y Compras se contabilizan por lote, con manual de Ayuda); C2 hecho (Libros IVA desde los comprobantes y exportación al Libro IVA Digital de ARCA); C3 hecho (libro en pesos, diferencias de cambio y revaluación de fin de mes); C4 hecho (cierre y apertura de ejercicio por empresa, Libro Diario imprimible); C5 hecho (CMV por diferencia de inventario, bienes de uso y amortizaciones; conciliación duplicada retirada); C6 hecho (ajuste por inflación con índices FACPCE y RECPAM). Plan contable completo; pendiente aparte: liquidación de sueldos real en RRHH y validar el Libro IVA Digital y el ajuste por inflación con el contador.
3b. **Liquidación de sueldos** ([68](auditoria-2026-10-01/68-sueldos-diagnostico.md)): diagnóstico y plan S0 a S7 (convenios configurables, primero UECARA; empresa MiPyME; validación contra los recibos del estudio).
4. **Comunicaciones etapa 2:** API oficial de Meta con coexistencia, cuando LealControl tenga CUIT y sea Tech Provider; Instagram y Facebook.
5. **Deuda técnica y requisitos para vender** ([62](auditoria-2026-10-01/62-estado-general-y-plan.md)).
6. **App móvil** (firmas del técnico y del cliente, Flota 4b): al final, cuando el resto ande perfecto.

## Reglas de trabajo

- Las fusiones a `main` las hace el usuario.
- Probar en staging (homologación) antes de fusionar.
- Nunca habilitar la emisión en producción sin el punto de venta fijo de cada empresa.
- Ante un envío ARCA incierto: consultar el mismo número, nunca reenviar.
- Secretos: solo en GitHub Secrets o en el `.env` del VPS, nunca en el repositorio ni en el chat. El repositorio es público.
- Desarrollo local:
  - SDK .NET 10 en `~/.dotnet10` (ver [58](auditoria-2026-10-01/58-migracion-dotnet10.md));
  - las pruebas de integración usan Testcontainers (Docker) y el reloj fiscal fijo del 2/10/2026.
