import type { ChangeEntry, ChangeField } from "../../api/types";

/** Tablas que se pueden elegir en el filtro, con el nombre que usa la gente. */
export const ENTITIES: Record<string, string> = {
  "sales.quotes": "Presupuesto", "sales.quote_lines": "Renglón de presupuesto", "sales.orders": "Pedido", "sales.order_lines": "Renglón de pedido",
  "sales.remitos": "Remito", "sales.remito_items": "Renglón de remito", "sales.remito_returns": "Devolución de remito", "sales.invoices": "Factura de venta",
  "sales.invoice_items": "Renglón de factura", "sales.products": "Producto", "sales.StockMovements": "Movimiento de stock", "sales.StockTransfers": "Transferencia de stock",
  "sales.ProductionOrders": "Orden de producción", "crm.customers": "Cliente / proveedor", "crm.customer_contacts": "Contacto", "crm.customer_locations": "Domicilio",
  "crm.customer_equipments": "Equipo del cliente", "crm.opportunities": "Oportunidad", "crm.leads": "Consulta", "crm.activities": "Actividad",
  "purchases.purchase_invoices": "Factura de compra", "purchases.purchase_invoice_items": "Renglón de factura de compra", "purchases.purchase_orders": "Orden de compra",
  "purchases.purchase_order_items": "Renglón de orden de compra", "purchases.purchase_receptions": "Recepción", "purchases.purchase_requests": "Pedido de compra",
  "finance.CollectionReceipts": "Recibo de cobro", "finance.CollectionReceiptLines": "Medio de cobro", "finance.CollectionReceiptImputations": "Aplicación de cobro",
  "finance.PaymentOrders": "Orden de pago", "finance.PaymentOrderLines": "Medio de pago", "finance.PaymentOrderImputations": "Aplicación de pago",
  "finance.ReceivedCheques": "Cheque", "finance.FinancialMovements": "Movimiento de caja o banco", "finance.FinancialAccounts": "Caja o banco",
  "finance.BankStatementImports": "Extracto bancario", "finance.SupplierBankAccounts": "Cuenta bancaria de proveedor", "finance.CustomerAdvances": "Anticipo",
  "finance.Withholdings": "Retención", "finance.ExpenseReports": "Rendición de gastos", "accounting.journal_entries": "Asiento", "accounting.journal_entry_lines": "Renglón de asiento",
  "accounting.accounts": "Cuenta contable", "accounting.periods": "Mes contable", "hr.Employees": "Legajo", "hr.EmployeeDocuments": "Documento de legajo",
  "hr.EppDeliveries": "Entrega de ropa / EPP", "hr.PayrollRuns": "Liquidación", "hr.PayrollNovelties": "Novedad de sueldo", "hr.Payslips": "Recibo de sueldo",
  "hr.VacationLeaves": "Vacaciones", "fleet.Vehicles": "Vehículo", "fleet.VehicleDocuments": "Vencimiento de vehículo", "fleet.VehicleFuelLogs": "Carga de combustible",
  "fleet.VehicleMaintenances": "Trabajo de taller", "fleet.VehicleMeterReadings": "Lectura de km / horas", "fleet.ServiceOrders": "Orden de servicio",
  "fleet.ServiceOrderItems": "Renglón de orden de servicio", "metrology.calibration_reports": "Informe de calibración", "metrology.standard_weights": "Pesa patrón",
  "metrology.instruments": "Instrumento", "metrology.equipments": "Balanza", "communications.email_messages": "Correo", "communications.conversations": "Conversación",
  "communications.mail_accounts": "Casilla de correo", "public.tenant_users": "Usuario", "public.permission_profiles": "Perfil de permisos", "public.tenant_settings": "Configuración de la empresa",
  "public.people": "Persona", "sales.document_number_changes": "Numeración"
};

const FIELDS: Record<string, string> = {
  status: "Estado", state: "Estado", fullname: "Nombre", name: "Nombre", legalname: "Razón social", tradename: "Nombre comercial", documentnumber: "CUIT / documento",
  description: "Descripción", notes: "Observaciones", observations: "Observaciones", reason: "Motivo", quantity: "Cantidad", unitprice: "Precio unitario",
  baseprice: "Precio de venta", costprice: "Costo", purchaseprice: "Precio de compra", total: "Total", totalamount: "Total", subtotal: "Subtotal", netamount: "Neto", amount: "Importe",
  balance: "Saldo", currency: "Moneda", exchangerate: "Cotización", taxrate: "IVA %", vatrate: "IVA %", discount: "Descuento", discountpercent: "Descuento %",
  issuedate: "Fecha", date: "Fecha", duedate: "Vencimiento", expirationdate: "Vencimiento", expirationdateutc: "Vencimiento", customername: "Cliente", suppliername: "Proveedor",
  email: "Correo", emailaddress: "Correo", phone: "Teléfono", username: "Usuario", role: "Rol", isactive: "Activo", code: "Código", title: "Título", number: "Número",
  ordernumber: "Número", quotenumber: "Número", remitonumber: "Número", receiptnumber: "Número", formattednumber: "Número", stock: "Stock", minstock: "Stock mínimo",
  passwordhash: "Contraseña", permissionoverridesjson: "Permisos propios", permissionsjson: "Permisos", cae: "CAE", liters: "Litros", km: "Km", currentkilometers: "Km",
  cbu: "CBU", alias: "Alias", invoicedquantity: "Facturado", deliveredquantity: "Entregado", basesalary: "Sueldo básico", filename: "Archivo", licenseplate: "Patente", plate: "Patente",
  subject: "Asunto", itemname: "Artículo", unit: "Unidad", category: "Categoría", address: "Domicilio", firstname: "Nombre", lastname: "Apellido", cancelreason: "Motivo de anulación",
  exchangerateusdbillete: "Dólar billete", exchangerateusddivisa: "Dólar divisa", revision: "Revisión", revisiondateutc: "Fecha de revisión", validdays: "Días de validez",
  validuntil: "Válido hasta", deliverydate: "Fecha de entrega", paymentterms: "Forma de pago", currencycode: "Moneda", hiredate: "Fecha de ingreso", terminationdate: "Fecha de baja",
  uncertainty: "Incertidumbre", certificatenumber: "Certificado", calibrationdate: "Fecha de calibración", nominalvalue: "Valor nominal", odometer: "Km", priceperliter: "Precio por litro"
};

const VALUES: Record<string, string> = {
  Draft: "Borrador", Sent: "Enviado", Accepted: "Aceptado", Approved: "Aprobado", Rejected: "Rechazado", Cancelled: "Anulado", Confirmed: "Confirmado", Dispatched: "Despachado",
  Delivered: "Entregado", Invoiced: "Facturado", Authorized: "Autorizada", Paid: "Pagado", Pending: "Pendiente", Posted: "Contabilizado", Closed: "Cerrado", Open: "Abierto",
  Locked: "Cerrado", Active: "Activo", Completed: "Terminado", InProgress: "En curso", Available: "En cartera", Deposited: "Depositado", Terminated: "Baja", Leave: "Licencia"
};

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export const entityLabel = (entity: string) => ENTITIES[entity] ?? words(entity.split(".")[1] ?? entity);
export const actionLabel = (action: ChangeEntry["action"]) => ({ I: "Cargó", U: "Cambió", D: "Borró" })[action];
export const fieldLabel = (field: string) => FIELDS[field.replace(/_/g, "").toLowerCase()] ?? words(field);

/** Datos internos que no le dicen nada a la persona: identificadores y fechas de sistema. */
export const isTechnical = ({ field, before, after }: ChangeField) =>
  /^(id|tenant_?id|created_?at.*|updated_?at.*|normalized.*|xmin)$/i.test(field) || [before, after].some((v) => typeof v === "string" && UUID.test(v));

/** Lo que no vino de una pantalla se dice claro: puede ser una tarea automática o alguien en el servidor. */
export const originLabel = (origin?: string | null) =>
  !origin ? "Sin pantalla (tarea automática o base de datos)" : /^(POST|PUT|PATCH|DELETE) /.test(origin) ? "" : origin === "psql" ? "Directo en la base de datos" : origin;

export function valueText(value: unknown): string {
  if (value === null || value === undefined || value === "") return "(vacío)";
  if (typeof value === "boolean") return value ? "Sí" : "No";
  if (typeof value === "number") return value.toLocaleString("es-AR", { maximumFractionDigits: 6 });
  if (typeof value !== "string") return JSON.stringify(value);
  const day = /^(\d{4})-(\d{2})-(\d{2})(T|$)/.exec(value);
  return day ? `${day[3]}/${day[2]}/${day[1]}` : VALUES[value] ?? value;
}

function words(text: string) {
  const spaced = text.replace(/_/g, " ").replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}
