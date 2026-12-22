# Auditoría de LealControl v2

Punto de entrada vigente: [CONTINUIDAD](../CONTINUIDAD.md). Contiene el estado publicado, los pendientes y la evidencia de pruebas y despliegues.

## Vigente (octubre de 2026)

- [54 Seguridad y rendimiento](54-seguridad-y-rendimiento.md) · [55 Buscadores](55-buscadores-normalizados.md) · [56 Estructura Instrumento](56-estructura-instrumento.md) · [57 Tablero Hoy](57-tablero-hoy.md) · [58 .NET 10](58-migracion-dotnet10.md)
- [59 Facturación electrónica ARCA](59-facturacion-electronica-arca.md): A, B, notas, dólares, FCE MiPyMEs, rechazos y punto de venta fijo.
- [60 Cobranzas, diferencia de cambio, cuenta corriente y saldos en el servidor](60-cobranzas-cuenta-corriente-saldos.md).
- [61 Encendido de la emisión en producción](61-encendido-produccion-arca.md).
- [62 Diagnóstico general y plan](62-estado-general-y-plan.md).
- [67 Contabilidad: diagnóstico y plan](67-contabilidad-diagnostico.md): las facturas no se contabilizan y el Libro IVA Digital es falso; entregas C0 a C6, todas hechas.
- [68 Sueldos: diagnóstico y plan](68-sueldos-diagnostico.md): la liquidación de RRHH es una maqueta (sueldos inventados, Libro de Sueldos falso); marco legal 2026 (Ley 27.802, FAL) y entregas S0 a S7, con convenios configurables (primero UECARA).
- [71 Legajo del personal: plan](71-legajo-del-personal.md): un solo legajo por persona, requisitos por puesto, vencimientos con aviso, contratados, capacitaciones, aviso de ingreso a planta desde rrhh@ y firma de recibos.
- [70 Empleados, usuarios y facturas de proveedores: plan](70-empleados-usuarios-y-facturas.md): vincular cada usuario con su empleado, uso de cada casilla de la empresa y facturas que llegan a admin@ leídas por QR e IA para confirmar.
- [66 Padrón: errores de negocio cuando faltan datos](66-padron-errores-de-negocio.md): muestra el motivo que informa ARCA en lugar de "sin razón social".

Los informes 09 a 53 documentan cómo se construyó ARCA; su estado actual está resumido en el 59.

## Trabajo activo (histórico, octubre 2 y 3)

- CRM: [primera tanda y recorridos pendientes](02-cierre-crm.md). El fallo de historial señalado en la versión inicial ya fue corregido y publicado.
- ARCA: conservar informes de preparación y consultar la rama local antes de integrar. No equiparar componentes probados con emisión fiscal conectada.
- Otros módulos: conservar sus informes de hallazgos y validar cuáles siguen abiertos antes de archivarlos.

## Trabajo publicado y archivado

- [Bloque CRM publicado el 2 de octubre de 2026](archivo/crm-publicado-2026-10-02/README.md): informes 34–38.

Los informes históricos conservan su texto original. Las menciones de pruebas o publicación pendientes describen su fecha de creación; el estado actual se mantiene en CONTINUIDAD.
