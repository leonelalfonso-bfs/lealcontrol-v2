export type CustomerSummary = {
  id: string;
  legalName: string;
  tradeName?: string | null;
  documentType: string;
  documentNumber: string;
  taxCondition: string;
  status: string;
  isCustomer: boolean;
  isSupplier: boolean;
  email?: string | null;
  phone?: string | null;
  addedAutomatically?: boolean;
};

export type Address = {
  street: string;
  city: string;
  province: string;
  postalCode: string;
};

export type Location = {
  id: string;
  name: string;
  address: Address;
  phone?: string | null;
  notes?: string | null;
};

export type Contact = {
  id: string;
  name: string;
  role: string;
  position?: string | null;
  locationId?: string | null;
  email?: string | null;
  phone?: string | null;
  whatsApp?: string | null;
  isPrimary: boolean;
  notes?: string | null;
  addedAutomatically?: boolean;
};

export type FiscalRate = {
  jurisdiction: string;
  perceptionRate: number;
  retentionRate: number;
  hasPerceptionExclusion: boolean;
  perceptionExclusionExpiresOn?: string | null;
  hasRetentionExclusion: boolean;
  retentionExclusionExpiresOn?: string | null;
  exclusionCertificateNumber?: string | null;
};

export type Equipment = {
  id: string;
  internalCode: string;
  equipmentType: string;
  brand?: string | null;
  model?: string | null;
  serialNumber?: string | null;
  maxCapacity?: string | null;
  divisionScale?: string | null;
  locationId?: string | null;
  status: string;
  lastCalibrationDate?: string | null;
  nextCalibrationDueDate?: string | null;
  calibrationIntervalMonths?: number | null;
  notes?: string | null;
  customAttributes?: Record<string, string> | null;
};

export type EquipmentWrite = {
  internalCode: string;
  equipmentType: string;
  brand?: string | null;
  model?: string | null;
  serialNumber?: string | null;
  maxCapacity?: string | null;
  divisionScale?: string | null;
  locationId?: string | null;
  status: string;
  lastCalibrationDate?: string | null;
  nextCalibrationDueDate?: string | null;
  calibrationIntervalMonths?: number | null;
  notes?: string | null;
  customAttributes?: Record<string, string> | null;
};

export type CustomerDetail = {
  id: string;
  legalName: string;
  tradeName?: string | null;
  documentType: string;
  documentNumber: string;
  taxCondition: string;
  addedAutomatically?: boolean;
  iibbRegime: string;
  iibbNumber?: string | null;
  status: string;
  isCustomer: boolean;
  isSupplier: boolean;
  email?: string | null;
  phone?: string | null;
  whatsApp?: string | null;
  website?: string | null;
  notes?: string | null;
  creditLimit?: number | null;
  paymentTermsDays?: number | null;
  creditRating?: "A" | "B" | "C" | "D" | null;
  bcraWorstSituation?: number | null;
  bcraTotalDebt?: number | null;
  bcraRejectedChequesCount?: number | null;
  bcraLastCheckedAtUtc?: string | null;
  creditRecommendation?: string | null;
  fiscalAddress?: Address | null;
  locations: Location[];
  contacts: Contact[];
  fiscalRates: FiscalRate[];
  equipments: Equipment[];
};

export type CustomerWrite = {
  legalName: string;
  tradeName?: string | null;
  documentType: string;
  documentNumber: string;
  taxCondition: string;
  iibbRegime: string;
  iibbNumber?: string | null;
  status?: string | null;
  isCustomer: boolean;
  isSupplier: boolean;
  email?: string | null;
  phone?: string | null;
  whatsApp?: string | null;
  website?: string | null;
  notes?: string | null;
  creditLimit?: number | null;
  paymentTermsDays?: number | null;
  creditRating?: "A" | "B" | "C" | "D" | null;
  bcraWorstSituation?: number | null;
  bcraTotalDebt?: number | null;
  bcraRejectedChequesCount?: number | null;
  creditRecommendation?: string | null;
  fiscalAddress?: Address | null;
  fiscalStreet?: string | null;
  fiscalCity?: string | null;
  fiscalProvince?: string | null;
  fiscalPostalCode?: string | null;
};

export type Paged<T> = {
  items: T[];
  totalCount: number;
  total?: number;
  page: number;
  pageSize: number;
};

export type ArcaCuitResult = {
  cuit: string;
  legalName: string;
  tradeName?: string | null;
  taxCondition: string;
  iibbRegime: string;
  iibbNumber?: string | null;
  fiscalAddress?: Address | null;
  fiscalStreet?: string | null;
  fiscalCity?: string | null;
  fiscalProvince?: string | null;
  fiscalPostalCode?: string | null;
  isMonotributo: boolean;
  isExento: boolean;
};

export type Activity = {
  id: string;
  type: string;
  description: string;
  customerId?: string | null;
  leadId?: string | null;
  opportunityId?: string | null;
  occurredAtUtc: string;
  nextFollowUpOn?: string | null;
};

export type PipelineReport = {
  openCount: number;
  openAmount: number;
  wonCount: number;
  wonAmount: number;
  lostCount: number;
  lostAmount: number;
  winRate: number;
  byStage: { stage: string; count: number; amount: number }[];
  byOwner: {
    ownerName: string;
    openCount: number;
    openAmount: number;
    wonCount: number;
    wonAmount: number;
    lostCount: number;
    lostAmount: number;
  }[];
  lostReasons: { reason: string; count: number; amount: number }[];
};

export type QuoteLine = {
  id: string;
  productId?: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  discountPercent: number;
  taxRate: number;
  isOptional: boolean;
  lineSubtotal: number;
  technicalDetail?: string | null;
};

export type QuoteRevisionSummary = {
  revision: number;
  revisionDateUtc: string;
  total: number;
  currency: string;
  replacedAtUtc: string;
};

export type Quote = {
  id: string;
  quoteNumber: string;
  revision: number;
  /** Fecha de la revisión vigente: es la fecha del presupuesto y desde ella corre la validez. */
  revisionDateUtc?: string | null;
  customerId: string;
  locationId?: string | null;
  contactId?: string | null;
  opportunityId?: string | null;
  status: "Draft" | "Sent" | "Accepted" | "Ordered" | "Rejected" | "Expired" | "Cancelled";
  currency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  exchangeRateUsdBillete: number;
  exchangeRateUsdDivisa: number;
  discountPercent: number;
  subtotal: number;
  total: number;
  validDays: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryTimeDays?: number | null;
  deliveryTimeText?: string | null;
  transportation?: string | null;
  warranty?: string | null;
  notes?: string | null;
  ownerName?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  lines: QuoteLine[];
};

export type HistoricalQuote = {
  id: string;
  sourceSystem: string;
  legacyId: number;
  legacyParentId: number | null;
  quoteNumber: string;
  revision: number;
  customerId: string;
  customerName: string;
  quoteDate: string;
  currency: string;
  status: string;
  netTotal: number;
};

export type HistoricalQuoteLine = {
  id: number;
  description: string;
  detailed_description: string | null;
  quantity: number;
  unit_price: number;
  tax_rate: number;
  discount_percent: number;
  total: number;
  is_optional: boolean;
};

export type HistoricalQuoteDetail = HistoricalQuote & {
  source: Record<string, unknown>;
  lines: HistoricalQuoteLine[];
};

export type QuoteLineWrite = {
  productId?: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  discountPercent: number;
  taxRate: number;
  isOptional: boolean;
  technicalDetail?: string | null;
};

export type QuoteWrite = {
  customerId: string;
  locationId?: string | null;
  contactId?: string | null;
  opportunityId?: string | null;
  currency: string;
  exchangeRateUsdBillete: number;
  exchangeRateUsdDivisa: number;
  discountPercent: number;
  validDays: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryTimeDays?: number | null;
  deliveryTimeText?: string | null;
  transportation?: string | null;
  warranty?: string | null;
  notes?: string | null;
  ownerName?: string | null;
  lines: QuoteLineWrite[];
};

export type OrderStatus = "Draft" | "Confirmed" | "InPreparation" | "Dispatched" | "Delivered" | "Invoiced" | "Cancelled";

export type OrderLine = {
  id: string;
  productId?: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  currencyCode: string;
  discountPercent: number;
  taxRate: number;
  isOptional: boolean;
  lineSubtotal: number;
  /** En remitos vigentes, menos lo devuelto. */
  remittedQuantity: number;
  /** En facturas vigentes (borradores incluidos) o entregado sin cargo. */
  invoicedQuantity: number;
};

export type Order = {
  id: string;
  orderNumber: string;
  quoteId?: string | null;
  quoteNumber?: string | null;
  customerId: string;
  locationId?: string | null;
  contactId?: string | null;
  opportunityId?: string | null;
  status: OrderStatus;
  currency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  exchangeRateUsdBillete: number;
  exchangeRateUsdDivisa: number;
  discountPercent: number;
  subtotal: number;
  total: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryTimeDays?: number | null;
  deliveryTimeText?: string | null;
  transportation?: string | null;
  warranty?: string | null;
  notes?: string | null;
  ownerName?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  lines: OrderLine[];
};

export type OrderLineWrite = {
  /** Renglón existente al editar; sin id es nuevo. */
  id?: string;
  productId?: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  currencyCode: string;
  discountPercent: number;
  taxRate: number;
  isOptional: boolean;
};

export type OrderWrite = {
  customerId: string;
  locationId?: string | null;
  contactId?: string | null;
  opportunityId?: string | null;
  quoteId?: string | null;
  quoteNumber?: string | null;
  currency: string;
  exchangeRateUsdBillete: number;
  exchangeRateUsdDivisa: number;
  discountPercent: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryTimeDays?: number | null;
  deliveryTimeText?: string | null;
  transportation?: string | null;
  warranty?: string | null;
  notes?: string | null;
  ownerName?: string | null;
  lines: OrderLineWrite[];
};

export type ProductCategory = {
  id: string;
  name: string;
  description?: string | null;
  parentCategoryId?: string | null;
};

export type Product = {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  detailedDescription?: string | null;
  type: "DirectSale" | "Product" | "Service" | "Kit" | "Manufactured" | "Consumable" | "SparePart" | "RawMaterial" | string;
  categoryId?: string | null;
  categoryName?: string | null;
  /** En listados viene vacía: la foto se pide aparte con api.withProductImages. */
  imagePath?: string | null;
  hasImage?: boolean;
  saleCurrency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  basePrice: number;
  purchaseCurrency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  costPrice: number;
  taxRate: number;
  salesAccountingCode?: string | null;
  purchaseAccountingCode?: string | null;
  trackStock: boolean;
  stock: number;
  minStock: number;
  baseUnit: string;
  hasSerialNumber: boolean;
  trackLot: boolean;
  isActive: boolean;
  customAttributes?: Record<string, string> | null;
  createdAtUtc: string;
  updatedAtUtc: string;
};
export type ProductionBomLine = { id: string; productionBomId: string; componentProductId: string; quantity: number; unit: string; scrapPercent: number; appliesToVariant?: string | null; isOptional: boolean; sortOrder: number };
export type ProductionBom = { id: string; tenantId: string; productId: string; version: string; name: string; description?: string | null; outputQuantity: number; outputUnit: string; isActive: boolean; validFromUtc?: string | null; validToUtc?: string | null; lines: ProductionBomLine[] };
export type ProductionWorkCenter = { id: string; tenantId: string; code: string; name: string; description?: string | null; capacityHoursPerDay: number; isActive: boolean; createdAtUtc: string; updatedAtUtc: string };
export type ProductionOperation = { id: string; productionRouteId: string; workCenterId: string; sequence: number; code: string; name: string; setupMinutes: number; runMinutesPerUnit: number; isQualityCheckpoint: boolean };
export type ProductionRoute = { id: string; tenantId: string; productId: string; version: string; name: string; isActive: boolean; operations: ProductionOperation[] };
export type ProductionOrderStatus = "Draft" | "Planned" | "Released" | "InProgress" | "Paused" | "Completed" | "Cancelled";
export type ProductionExecutionType = "Consumption" | "Return" | "Scrap" | "Output";
export type ProductionOrder = { id: string; tenantId: string; number: string; productId: string; bomId?: string | null; plannedQuantity: number; producedQuantity: number; scrappedQuantity: number; unit: string; status: ProductionOrderStatus; plannedStartUtc?: string | null; plannedEndUtc?: string | null; notes?: string | null; createdAtUtc: string; updatedAtUtc: string };
export type ProductionExecutionEntry = { id: string; tenantId: string; productionOrderId: string; productId: string; quantity: number; unit: string; type: ProductionExecutionType; lotNumber?: string | null; serialNumbers?: string | null; notes?: string | null; createdAtUtc: string };
export type ProductionVariant = { id: string; tenantId: string; productId: string; code: string; name: string; attributesJson?: string | null; isActive: boolean; createdAtUtc: string; updatedAtUtc: string };

export type ProductWrite = {
  code: string;
  name: string;
  description?: string | null;
  detailedDescription?: string | null;
  type: "DirectSale" | "Product" | "Service" | "Kit" | "Manufactured" | "SparePart" | "RawMaterial";
  categoryId?: string | null;
  imagePath?: string | null;
  saleCurrency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  basePrice: number;
  purchaseCurrency: "ARS" | "USD_BILLETE" | "USD_DIVISA";
  costPrice: number;
  taxRate: number;
  salesAccountingCode?: string | null;
  purchaseAccountingCode?: string | null;
  trackStock: boolean;
  minStock: number;
  baseUnit: string;
  hasSerialNumber: boolean;
  trackLot: boolean;
  customAttributes?: Record<string, string> | null;
};

export type CurrencyRate = {
  code: string;
  name: string;
  source: string;
  compra: number;
  venta: number;
  updatedAtUtc: string;
};

export type ExchangeRates = {
  usdBillete: CurrencyRate;
  usdDivisa: CurrencyRate;
  fetchedAtUtc: string;
  usdBilleteSell: number;
  usdDivisaSell: number;
};

export type Lead = {
  id: string;
  companyName: string;
  contactName?: string | null;
  name?: string | null;
  description?: string | null;
  email?: string | null;
  phone?: string | null;
  source: string;
  status: string;
  notes?: string | null;
  createdAtUtc: string;
};

export type Opportunity = {
  id: string;
  title: string;
  customerId?: string | null;
  leadId?: string | null;
  customerName?: string | null;
  amount?: number | null;
  currency: string;
  stage: string;
  priority: string;
  ownerName?: string | null;
  probability: number;
  expectedCloseDate?: string | null;
  lossReason?: string | null;
  lostReason?: string | null;
  tags: string[];
  lastActivityOn?: string | null;
  activityStatus?: "Green" | "Yellow" | "Red" | "Gray";
  activityBadgeStatus?: "Green" | "Yellow" | "Red" | "Gray";
  isRotting?: boolean;
  customFields?: Record<string, string>;
  createdAtUtc: string;
  updatedAtUtc: string;
};

export const provinces = [
  "BuenosAires", "CapitalFederal", "Catamarca", "Chaco", "Chubut",
  "Cordoba", "Corrientes", "EntreRios", "Formosa", "Jujuy",
  "LaPampa", "LaRioja", "Mendoza", "Misiones", "Neuquen",
  "RioNegro", "Salta", "SanJuan", "SanLuis", "SantaCruz", "SantaFe",
  "SantiagoDelEstero", "TierraDelFuego", "Tucuman"
] as const;

export const provinceLabels: Record<(typeof provinces)[number], string> = {
  BuenosAires: "Buenos Aires", CapitalFederal: "Capital Federal", Catamarca: "Catamarca",
  Chaco: "Chaco", Chubut: "Chubut", Cordoba: "Córdoba", Corrientes: "Corrientes",
  EntreRios: "Entre Ríos", Formosa: "Formosa", Jujuy: "Jujuy", LaPampa: "La Pampa",
  LaRioja: "La Rioja", Mendoza: "Mendoza", Misiones: "Misiones", Neuquen: "Neuquén",
  RioNegro: "Río Negro", Salta: "Salta", SanJuan: "San Juan", SanLuis: "San Luis",
  SantaCruz: "Santa Cruz", SantaFe: "Santa Fe", SantiagoDelEstero: "Santiago del Estero",
  TierraDelFuego: "Tierra del Fuego", Tucuman: "Tucumán"
};

export const provinceLabel = (code: string) =>
  provinceLabels[code as keyof typeof provinceLabels] ?? code;

export const currencyLabels: Record<string, string> = {
  ARS: "ARS $",
  USD_BILLETE: "U$D Billete",
  USD_DIVISA: "U$D Divisa"
};

export const currencyMeta: Record<string, { label: string; detail: string; symbol: string }> = {
  ARS: { label: "ARS", detail: "Pesos argentinos", symbol: "$" },
  USD_BILLETE: { label: "USD Billete", detail: "Dólar billete", symbol: "U$D" },
  USD_DIVISA: { label: "USD Divisa", detail: "Dólar divisa", symbol: "U$D" }
};

export const productTypeLabels: Record<string, string> = {
  DirectSale: "Venta Directa",
  Product: "Venta Directa",
  Service: "Servicio Intangible",
  Kit: "Producto Ensamblado",
  Manufactured: "Producto Fabricado",
  Consumable: "Producto Fabricado",
  SparePart: "Repuesto Técnico",
  RawMaterial: "Materia Prima"
};

export const productTypeMeta: Record<string, { label: string; icon: string; badgeClass: string; movesStock: boolean; description: string }> = {
  DirectSale: { label: "Venta Directa", icon: "🛍️", badgeClass: "ok", movesStock: true, description: "Mercadería de reventa que se compra y vende sin transformación" },
  Product: { label: "Venta Directa", icon: "🛍️", badgeClass: "ok", movesStock: true, description: "Mercadería de reventa que se compra y vende sin transformación" },
  Service: { label: "Servicio Intangible", icon: "🛠️", badgeClass: "off", movesStock: false, description: "Horas de mano de obra, calibraciones y fletes sin control de stock" },
  Kit: { label: "Producto Ensamblado", icon: "🧩", badgeClass: "warn", movesStock: true, description: "Producto armado a partir de componentes o kits comerciales" },
  Manufactured: { label: "Producto Fabricado", icon: "🏭", badgeClass: "ok", movesStock: true, description: "Elaborado mediante orden de producción y lista de materiales" },
  Consumable: { label: "Producto Fabricado", icon: "🏭", badgeClass: "ok", movesStock: true, description: "Elaborado mediante orden de producción y lista de materiales" },
  SparePart: { label: "Repuesto Técnico", icon: "🔧", badgeClass: "warn", movesStock: true, description: "Piezas e insumos utilizados en reparaciones y órdenes de trabajo" },
  RawMaterial: { label: "Materia Prima", icon: "🧱", badgeClass: "off", movesStock: true, description: "Insumos base consumidos en el proceso de fabricación" }
};

export const labels: Record<string, string> = {
  ResponsableInscripto: "Responsable Inscripto",
  Monotributo: "Monotributo",
  Exento: "Exento",
  ConsumidorFinal: "Consumidor Final",
  ConvenioMultilateral: "Convenio multilateral",
  Local: "Local",
  NoInscripto: "No inscripto",
  Active: "Activo",
  Inactive: "Inactivo",
  Open: "Abierto",
  Converted: "Convertido",
  Archived: "Archivado",
  Cuit: "CUIT",
  Dni: "DNI",
  Commercial: "Comercial",
  Technical: "Técnico",
  Administrative: "Administrativo",
  Manual: "Manual",
  Phone: "Teléfono",
  WhatsApp: "WhatsApp",
  Email: "Email",
  WalkIn: "Visita",
  Catalog: "Catálogo",
  Other: "Otro",
  Low: "Baja",
  Normal: "Normal",
  High: "Alta",
  Urgent: "Urgente",
  Lead: "Por cotizar",
  Qualified: "Por cotizar",
  Discovery: "Por cotizar",
  Proposal: "Presupuestado",
  Negotiation: "En negociación",
  Won: "Ganada",
  Lost: "Perdida",
  Draft: "Borrador",
  Sent: "Enviado",
  Accepted: "Aceptado",
  Ordered: "Pedido de Venta",
  Rejected: "Rechazado",
  Expired: "Vencido",
  Confirmed: "Confirmado",
  InPreparation: "En Preparación",
  Dispatched: "Despachado",
  Delivered: "Entregado",
  InService: "En servicio",
  Returned: "Devuelto",
  Invoiced: "Facturado",
  Cancelled: "Cancelado",
  Note: "Nota",
  Call: "Llamada",
  Meeting: "Reunión",
  Visit: "Visita",
  Arba: "ARBA",
  Agip: "AGIP"
};

export const label = (value?: string | null) => (value ? labels[value] ?? value : "—");

export type CompanySettings = {
  legalName: string;
  tradeName?: string | null;
  documentType: string;
  documentNumber: string;
  taxCondition: string;
  iibbRegime: string;
  iibbNumber?: string | null;
  activityStartDate?: string | null;
  email?: string | null;
  phone?: string | null;
  whatsApp?: string | null;
  website?: string | null;
  fiscalStreet?: string | null;
  fiscalCity?: string | null;
  fiscalProvince?: string | null;
  fiscalPostalCode?: string | null;
  logoUrl?: string | null;
  hasArcaCertificate: boolean;
  arcaCertificateCrt?: string | null;
  arcaCertificateKey?: string | null;
  hasArcaCertificateCrt?: boolean;
  hasArcaCertificateKey?: boolean;
  arcaEnvironment: string;
  arcaSignerCuit?: string | null;
  /** Punto de venta fijo para emitir desde este sistema. */
  arcaPointOfSale?: number | null;
  bankName?: string | null;
  bankCbu?: string | null;
  bankAlias?: string | null;
  defaultQuoteValidDays: number;
  defaultDeliveryDays: number;
  defaultWarranty?: string | null;
  defaultPaymentTerms?: string | null;
};

export type PermissionLevel = "None" | "View" | "Edit" | "Approve" | "Admin";

export type PermissionOverrides = {
  modules?: Record<string, PermissionLevel> | null;
  amounts?: boolean | null;
  costs?: boolean | null;
  salaries?: boolean | null;
};

export type SensitivePermissions = { amounts: boolean; costs: boolean; salaries: boolean };

/** Persona de la empresa: la misma en todos los módulos. Puede tener usuario, legajo, las dos cosas o ninguna. */
export type PersonUser = { id: string; username?: string | null; email: string; isActive: boolean; lastLoginUtc: string | null };
export type PersonEmployee = { id: string; fileNumber: string; jobTitle: string; status: string; hireDate: string; terminationDate: string | null };
export type Person = {
  id: string;
  displayName: string;
  firstName: string;
  lastName: string;
  documentNumber: string;
  cuil: string;
  email: string;
  phone: string;
  user: PersonUser | null;
  employee: PersonEmployee | null;
  pastEmployments: PersonEmployee[];
};
export type PeopleSuggestion = { a: Person; b: Person; reason: string };

export type TenantUser = {
  id: string;
  /** Persona a la que pertenece el acceso (la misma en todos los módulos). */
  personId?: string | null;
  fullName: string;
  /** Con lo que entra. Los usuarios de antes pueden no tenerlo: entran con el correo. */
  username?: string | null;
  /** Bloqueado por intentos fallidos hasta esa hora. */
  lockedUntilUtc?: string | null;
  email: string;
  role: string;
  isActive: boolean;
  createdAtUtc: string;
  allowedModulesJson?: string | null;
  isTechnicalDirector?: boolean;
  profileId?: string | null;
  profileName?: string | null;
  overrides?: PermissionOverrides | null;
  effectiveModules?: Record<string, PermissionLevel> | null;
  effectiveSensitive?: SensitivePermissions | null;
};

/** Lo que un recibo u orden de pago dejó a cuenta, y lo que ya se aplicó de eso. */
export type AdvanceDocument = {
  id: string;
  side: "payments" | "collections";
  number: string;
  date: string;
  currency: string;
  amount: number;
  available: number;
  exchangeRate: number | null;
  applied: { imputationId: string; invoiceNumber: string; amount: number; appliedBy: string; atUtc: string }[];
};
export type OpenInvoice = { id: string; invoiceType: string; number: string; currency: string; exchangeRate: number; total: number; pending: number };
export type PartyAdvances = { documents: AdvanceDocument[]; receivables: OpenInvoice[]; payables: OpenInvoice[] };

export type PermissionModule = { key: string; label: string; description: string };

export type PermissionProfile = {
  id: string;
  name: string;
  description?: string | null;
  systemKey?: string | null;
  isLocked: boolean;
  matrix: Record<string, PermissionLevel>;
  seeAmounts: boolean;
  seeCosts: boolean;
  seeSalaries: boolean;
  userCount: number;
};

export type PermissionProfileWrite = {
  name: string;
  description?: string;
  matrix: Record<string, PermissionLevel>;
  seeAmounts: boolean;
  seeCosts: boolean;
  seeSalaries: boolean;
  copyFromId?: string;
};

export type ProductSummary = Product;

export type Supplier = {
  id: string;
  legalName: string;
  tradeName?: string | null;
  documentType: string;
  documentNumber: string;
  taxCondition: string;
  email?: string | null;
  phone?: string | null;
  contactName?: string | null;
  fiscalStreet?: string | null;
  fiscalCity?: string | null;
  fiscalProvince?: string | null;
  fiscalPostalCode?: string | null;
  address?: Address | null;
  paymentTerms?: string | null;
  paymentTermsDays?: number | null;
  notes?: string | null;
  createdAtUtc: string;
};

export type SupplierWrite = Omit<Supplier, "id" | "createdAtUtc">;

export type Warehouse = {
  id: string;
  code: string;
  name: string;
  type: "MainWarehouse" | "Workshop" | "MobileUnit" | "Scrap";
  address?: string | null;
  assignedTechnicianName?: string | null;
  isActive: boolean;
  createdAtUtc: string;
};

export type StockItem = {
  id: string;
  productId: string;
  productCode: string;
  productName: string;
  warehouseId?: string | null;
  warehouseName: string;
  physicalStock: number;
  reservedStock: number;
  availableStock: number;
  incomingStock: number;
  inTransitStock: number;
  forecastedStock: number;
  minimumStock: number;
  reorderPoint: number;
  warehouseLocation?: string | null;
  status: "StockOK" | "LowStock" | "OutStock";
  unitCostArs: number;
  unitCostUsd: number;
  priceArs: number;
  priceUsd: number;
  updatedAtUtc: string;
};

export type StockTransferItem = {
  id: string;
  productId: string;
  productCode: string;
  productName: string;
  quantity: number;
  serialNumbers?: string | null;
  lotNumber?: string | null;
};

export type StockTransfer = {
  id: string;
  transferNumber: string;
  originWarehouseId: string;
  originWarehouseName: string;
  destinationWarehouseId: string;
  destinationWarehouseName: string;
  status: "Draft" | "InTransit" | "Received" | "Cancelled";
  operatorName?: string | null;
  dispatchedAtUtc?: string | null;
  receivedAtUtc?: string | null;
  notes?: string | null;
  items: StockTransferItem[];
  createdAtUtc: string;
};

export type StockTraceKind = "Purchase" | "Sale" | "Service" | "Warranty" | "Courtesy" | "Internal"
  | "Initial" | "Count" | "Breakage" | "Loss" | "LoadError" | "Production" | "Transfer" | "Other";

/** Un movimiento de stock con la fecha de su comprobante, para quién fue y lo que quedó después. */
export type StockTraceRow = {
  id: string;
  day: string;
  loadedAtUtc: string;
  productId: string;
  productCode: string;
  productName: string;
  kind: StockTraceKind;
  movementType: string;
  quantity: number;
  balance: number;
  partyKind?: "Customer" | "Supplier" | null;
  partyId?: string | null;
  partyName?: string | null;
  warehouseName: string;
  documentType?: string | null;
  documentId?: string | null;
  documentNumber?: string | null;
  serviceOrderId?: string | null;
  serviceOrderNumber?: number | null;
  remitoId?: string | null;
  remitoNumber?: string | null;
  invoiceId?: string | null;
  invoiceNumber?: string | null;
  serialNumbers?: string | null;
  lotNumber?: string | null;
  operatorName?: string | null;
  notes?: string | null;
};

export type StockReportProduct = {
  productId: string;
  code: string;
  name: string;
  unit: string;
  openingQuantity: number;
  openingValue: number;
  moves: { kind: StockTraceKind; quantity: number; value: number }[];
  priceDifference: number;
  closingQuantity: number;
  closingUnitCost: number;
  closingValue: number;
  costSource: "LastPurchase" | "ProductCost" | "Missing";
};

/** Informe anual de stock para la contadora. */
export type StockReport = { from: string; to: string; products: StockReportProduct[]; movements: { row: StockTraceRow; unitCost: number; value: number }[] };

export type StockTraceResult = { rows: StockTraceRow[]; totals: { kind: StockTraceKind; quantity: number }[]; truncated: boolean };

export type ProductSupplier = {
  id: string;
  productId: string;
  supplierId: string;
  supplierName: string;
  supplierProductCode?: string | null;
  purchasePrice: number;
  currency: string;
  leadTimeDays: number;
  minimumOrderQuantity: number;
  isPreferred: boolean;
  createdAtUtc: string;
};

export type RemitoItem = {
  id: string;
  productId?: string | null;
  code: string;
  description: string;
  quantity: number;
  unitMeasure: string;
  /** Falso en lo entregado sin cargo: no va a la factura. */
  billable: boolean;
  /** Facturado antes, directo desde el pedido: no se vuelve a facturar. */
  alreadyInvoiced?: boolean;
  /** Repuesto cargado al cerrar la orden de servicio, con su precio. */
  usedInService: boolean;
  unitPrice?: number | null;
  discountPercent: number;
  taxRate?: number | null;
};

export type Remito = {
  id: string;
  remitoNumber: string;
  orderId?: string | null;
  invoiceId?: string | null;
  invoiceNumber?: string | null;
  customerId: string;
  customerName: string;
  customerDocument: string;
  deliveryAddress?: string | null;
  issueDate: string;
  deliveryDate: string;
  carrierName?: string | null;
  driverLicense?: string | null;
  status: string;
  notes?: string | null;
  items: RemitoItem[];
  createdAtUtc: string;
  cancelReason?: string | null;
  cancelledBy?: string | null;
  cancelledAtUtc?: string | null;
};

export type RemitoReturnItem = {
  id: string;
  remitoItemId: string;
  code: string;
  description: string;
  productId?: string | null;
  quantity: number;
};

export type RemitoReturn = {
  id: string;
  remitoId: string;
  returnNumber: string;
  warehouseId?: string | null;
  warehouseName: string;
  reason: string;
  notes?: string | null;
  receivedAtUtc: string;
  items: RemitoReturnItem[];
};

export type RemitoReturnWrite = {
  warehouseId?: string | null;
  reason: string;
  notes?: string | null;
  items: Array<{ remitoItemId: string; quantity: number }>;
};

export type RemitoWrite = {
  orderId?: string | null;
  customerId: string;
  customerName: string;
  customerDocument: string;
  deliveryAddress?: string | null;
  deliveryDate: string;
  carrierName?: string | null;
  driverLicense?: string | null;
  notes?: string | null;
  items: Array<{
    productId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitMeasure: string;
  }>;
};

export type InvoiceItem = {
  id: string;
  remitoItemId?: string | null;
  orderLineId?: string | null;
  productId?: string | null;
  code: string;
  description: string;
  quantity: number;
  unitPrice: number;
  vatRate: number;
  netSubtotal: number;
  vatAmount: number;
  total: number;
};

export type Invoice = {
  id: string;
  invoiceType: string;
  pointOfSale: number;
  invoiceNumber: number;
  formattedNumber: string;
  orderId?: string | null;
  remitoId?: string | null;
  /** Todos sus remitos; solo viene al abrir una factura. */
  remitoIds?: string[] | null;
  customerId: string;
  customerName: string;
  customerDocument: string;
  customerTaxCondition: string;
  customerAddress?: string | null;
  issueDate: string;
  dueDate: string;
  fiscalConcept: number;
  serviceFrom?: string | null;
  serviceTo?: string | null;
  associatedInvoiceId?: string | null;
  paidInForeignCurrency?: boolean;
  exchangeRateType?: "Divisa" | "Billete" | null;
  exchangeDifferenceImputationId?: string | null;
  fceCbu?: string | null;
  fceAlias?: string | null;
  fceTransferMode?: "SCA" | "ADC" | null;
  fceCancellation?: boolean | null;
  /** Saldo calculado por el servidor, en la moneda del comprobante. */
  collected?: number | null;
  credited?: number | null;
  pending?: number | null;
  currency: string;
  exchangeRate: number;
  subtotal: number;
  iva21: number;
  iva105: number;
  iva27: number;
  exemptAmount: number;
  iibbPerception: number;
  total: number;
  cae?: string | null;
  caeDueDate?: string | null;
  qrUrl?: string | null;
  status: string;
  afipRawResponse?: string | null;
  notes?: string | null;
  items: InvoiceItem[];
  createdAtUtc: string;
  /** Borrador que espera el CAE: todavía no es deuda. */
  awaitsAuthorization?: boolean;
  cancelReason?: string | null;
  cancelledBy?: string | null;
  cancelledAtUtc?: string | null;
};

export type InvoiceWrite = {
  invoiceType: string;
  pointOfSale: number;
  issueDate?: string | null;
  orderId?: string | null;
  remitoIds?: string[];
  customerId: string;
  customerName: string;
  customerDocument: string;
  customerTaxCondition: string;
  customerAddress?: string | null;
  dueDate: string;
  fiscalConcept: number;
  serviceFrom?: string | null;
  serviceTo?: string | null;
  associatedInvoiceId?: string | null;
  restockItems?: boolean;
  paidInForeignCurrency?: boolean;
  exchangeRateType?: "Divisa" | "Billete" | null;
  exchangeDifferenceImputationId?: string | null;
  fceCbu?: string;
  fceAlias?: string;
  fceTransferMode?: "SCA" | "ADC";
  fceCancellation?: boolean;
  replacesInvoiceId?: string;
  currency: string;
  exchangeRate: number;
  notes?: string | null;
  items: Array<{
    productId?: string | null;
    remitoItemId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitPrice: number;
    vatRate: number;
  }>;
};

// Purchases Types
export type PurchaseOrderItem = {
  id: string;
  productId?: string | null;
  code: string;
  description: string;
  quantity: number;
  receivedQuantity: number;
  unitPrice: number;
  discountPercent: number;
  taxRate: number;
  netSubtotal: number;
  total: number;
};

export type PurchaseOrder = {
  id: string;
  orderNumber: string;
  supplierId: string;
  supplierName: string;
  supplierDocument: string;
  issueDate: string;
  expectedDeliveryDate?: string | null;
  currency: string;
  exchangeRate: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryAddress?: string | null;
  subtotal: number;
  taxAmount: number;
  total: number;
  status: "Draft" | "Sent" | "PartiallyReceived" | "Received" | "Cancelled";
  notes?: string | null;
  createdAtUtc: string;
  items: PurchaseOrderItem[];
};

export type PurchaseOrderWrite = {
  supplierId: string;
  supplierName: string;
  supplierDocument: string;
  expectedDeliveryDate?: string | null;
  currency: string;
  exchangeRate: number;
  paymentTerms?: string | null;
  paymentMethod?: string | null;
  deliveryAddress?: string | null;
  notes?: string | null;
  items: Array<{
    productId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitPrice: number;
    discountPercent: number;
    taxRate: number;
  }>;
};

export type PurchaseReceptionItem = {
  id: string;
  productId?: string | null;
  code: string;
  description: string;
  quantity: number;
  unitMeasure: string;
  serialNumber?: string | null;
};

export type PurchaseDocumentRef = { id: string; number: string };

export type PurchaseReception = {
  id: string;
  receptionNumber: string;
  purchaseOrderId?: string | null;
  supplierId: string;
  supplierName: string;
  supplierRemitoNumber?: string | null;
  receptionDate: string;
  warehouseLocation: string;
  receivedBy?: string | null;
  notes?: string | null;
  status: string;
  createdAtUtc: string;
  items: PurchaseReceptionItem[];
  /** Facturas vigentes que la incluyen (vacío: sin factura). */
  invoices?: PurchaseDocumentRef[];
};

export type PurchaseReceptionWrite = {
  purchaseOrderId?: string | null;
  purchaseInvoiceId?: string | null;
  supplierId: string;
  supplierName: string;
  supplierRemitoNumber?: string | null;
  receptionDate: string;
  warehouseLocation: string;
  receivedBy?: string | null;
  notes?: string | null;
  /** Confirmado: llegó más de lo pedido o facturado. */
  allowExcess?: boolean;
  items: Array<{
    purchaseOrderItemId?: string | null;
    productId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitMeasure: string;
    serialNumber?: string | null;
  }>;
};

export type PurchaseInvoiceItem = {
  id: string;
  productId?: string | null;
  /** El producto lleva stock: este renglón se recibe con remito. */
  tracksStock?: boolean;
  receivedQuantity?: number;
  code: string;
  description: string;
  quantity: number;
  unitPrice: number;
  vatRate: number;
  netSubtotal: number;
  vatAmount: number;
  total: number;
  expenseCategoryId?: string | null;
};

/** Rubro de compra o gasto (Producto/Gasto del Libro IVA Compras). */
export type ExpenseCategory = { id: string; code: string; name: string; isActive: boolean };

export type PurchaseInvoice = {
  id: string;
  /** Tiene al menos un renglón con un producto que lleva stock: espera una recepción (remito). */
  requiresReception?: boolean;
  receptionStatus?: "None" | "Pending" | "Partial" | "Complete";
  receptions?: PurchaseDocumentRef[];
  invoiceType: string;
  pointOfSale: number;
  invoiceNumber: number;
  formattedNumber: string;
  purchaseOrderId?: string | null;
  purchaseReceptionId?: string | null;
  supplierId: string;
  supplierName: string;
  supplierDocument: string;
  supplierTaxCondition: string;
  issueDate: string;
  dueDate: string;
  currency: string;
  exchangeRate: number;
  subtotal: number;
  iva21: number;
  iva105: number;
  iva27: number;
  exemptAmount: number;
  iibbPerception: number;
  ivaPerception: number;
  otherTaxes: number;
  total: number;
  cae?: string | null;
  caeDueDate?: string | null;
  status: string;
  notes?: string | null;
  /** Mes al que se imputa (Libro IVA Compras y asiento), primer día del mes. */
  imputationPeriod?: string | null;
  supplierProvince?: string | null;
  internalTaxes?: number;
  gananciasPerception?: number;
  municipalTaxes?: number;
  /** Rastro de la anulación (vacíos en las anuladas antes de registrarlo). */
  cancelledAtUtc?: string | null;
  cancelledBy?: string | null;
  cancellationReason?: string | null;
  createdAtUtc: string;
  items: PurchaseInvoiceItem[];
};

export type PurchaseInvoiceWrite = {
  /** Vacío: el mes de la factura o, si está cerrado, el primer mes abierto. */
  imputationPeriod?: string | null;
  invoiceType: string;
  pointOfSale: number;
  invoiceNumber: number;
  purchaseOrderId?: string | null;
  purchaseReceptionIds?: string[];
  supplierId: string;
  supplierName: string;
  supplierDocument: string;
  supplierTaxCondition: string;
  issueDate: string;
  dueDate: string;
  currency: string;
  exchangeRate: number;
  iibbPerception: number;
  ivaPerception: number;
  otherTaxes: number;
  internalTaxes: number;
  gananciasPerception: number;
  municipalTaxes: number;
  supplierProvince?: string | null;
  cae?: string | null;
  caeDueDate?: string | null;
  notes?: string | null;
  arcaVoucherId?: string | null;
  items: Array<{
    productId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitPrice: number;
    vatRate: number;
    expenseCategoryId?: string | null;
  }>;
};

export type PurchaseArcaVoucher = {
  id: string;
  issueDate: string;
  voucherType: string;
  voucherTypeCode: number;
  invoiceLetter: string;
  pointOfSale: number;
  voucherNumber: number;
  formattedNumber: string;
  cae?: string | null;
  issuerDocType: string;
  issuerCuit: string;
  issuerName: string;
  currencyCode: string;
  exchangeRate: number;
  netAmount: number;
  exemptAmount: number;
  vatAmount: number;
  otherTaxes: number;
  totalAmount: number;
  supplierId?: string | null;
  purchaseInvoiceId?: string | null;
  importBatch: string;
  status: "Pending" | "Registered" | "Ignored";
  createdAtUtc: string;
  /** Un renglón por alícuota (0 = exento / no gravado), como lo trae ARCA. */
  vatLines: { rate: number; net: number; vat: number }[];
};

/** Orden de pago vigente que paga una factura de compra. */
export type PurchasePaymentOrderRef = { id: string; number: string; amount: number; otherInvoices: number };

export type ImportArcaCsvResult = {
  batchId: string;
  totalProcessed: number;
  imported: number;
  skipped: number;
  linked: number;
  message: string;
};

export type PurchaseRequestItem = {
  id: string;
  productId?: string | null;
  code: string;
  description: string;
  quantity: number;
  unitMeasure: string;
  estimatedUnitPrice: number;
  notes?: string | null;
};

export type PurchaseQuotation = {
  id: string;
  purchaseRequestId: string;
  supplierId: string;
  supplierName: string;
  supplierQuoteRef?: string | null;
  issueDate: string;
  currency: string;
  exchangeRate: number;
  netAmount: number;
  taxPercent: number;
  taxAmount: number;
  totalAmount: number;
  deliveryTime?: string | null;
  paymentTerms?: string | null;
  notes?: string | null;
  attachmentBase64?: string | null;
  attachmentFileName?: string | null;
  isSelected: boolean;
  createdAtUtc: string;
};

export type PurchaseQuotationWrite = {
  supplierId: string;
  supplierName: string;
  supplierQuoteRef?: string | null;
  issueDate: string;
  currency: string;
  exchangeRate: number;
  netAmount: number;
  taxPercent: number;
  taxAmount: number;
  totalAmount: number;
  deliveryTime?: string | null;
  paymentTerms?: string | null;
  notes?: string | null;
  attachmentBase64?: string | null;
  attachmentFileName?: string | null;
};

export type PurchaseRequest = {
  id: string;
  requestNumber: string;
  requestedBy: string;
  department: string;
  priority: "Low" | "Normal" | "High" | "Urgent";
  requiredDate?: string | null;
  reason: string;
  status: "Pending" | "Approved" | "Ordered" | "Rejected" | "Cancelled";
  rejectionReason?: string | null;
  purchaseOrderId?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  items: PurchaseRequestItem[];
  quotations: PurchaseQuotation[];
};

export type PurchaseRequestWrite = {
  requestedBy: string;
  department: string;
  priority: string;
  requiredDate?: string | null;
  reason: string;
  items: Array<{
    productId?: string | null;
    code: string;
    description: string;
    quantity: number;
    unitMeasure: string;
    estimatedUnitPrice: number;
    notes?: string | null;
  }>;
};


export type MailUse = "Commercial" | "Service" | "Administration" | "Metrology" | "HumanResources" | "Management";

export type MailAccount = {
  use: MailUse;
  id: string; displayName: string; emailAddress: string; provider: string; authMode: string;
  imapHost: string; imapPort: number; imapUseSsl: boolean; smtpHost: string; smtpPort: number; smtpUseSsl: boolean;
  username: string; isActive: boolean; autoSyncEnabled: boolean; globalAutoSyncEnabled: boolean; isDefaultSender: boolean;
  lastSyncAtUtc?: string | null; lastError?: string | null; hasSecret: boolean;
  signature?: string | null;
  signatureLogoUrl?: string | null;
  incomingFolders?: string;
  sentFolder?: string | null;
  oauthConnected?: boolean;
  oauthConnectedAtUtc?: string | null;
  /** Personas elegidas para leerla; vacío = según el área. */
  readerUserIds?: string[] | null;
  readersChangedBy?: string | null;
  readersChangedAtUtc?: string | null;
};

/** Casilla desde la que se puede escribir. canRead = false: la respuesta la ve otra área. */
export type SendingAccount = Pick<MailAccount, "id" | "displayName" | "emailAddress" | "signature" | "signatureLogoUrl"> & { canRead: boolean };
export type DocumentSender = { documentType: string; label: string; mailAccountId?: string | null; defaultUse: MailUse; current?: string | null };
export type EmailDelivery = { id: string; occurredAtUtc: string; fromAddress: string; toAddresses: string; sentByName?: string | null };

export type MailOAuthProvider = {
  provider: string;
  configured: boolean;
  label: string;
};
export type EmailMessage = { id:string; mailAccountId:string; conversationId?:string|null; internetMessageId:string; inReplyTo?:string|null; threadKey:string; channelType?:string; direction:"Incoming"|"Outgoing"; subject:string; fromAddress:string; toAddresses:string; bodyPreview:string; bodyHtml?:string|null; occurredAtUtc:string; relatedEntityType?:string|null; relatedEntityId?:string|null; attachments?: EmailAttachmentMeta[] };

export type ConversationNote = { id: string; body: string; authorUserId: string; createdAtUtc: string };
export type ConversationTag = { id: string; name: string };
export type ConversationActivity = {
  id: string; actorUserId: string; kind: "status" | "assignment";
  previousValue?: string | null; currentValue?: string | null; occurredAtUtc: string;
};

export type Conversation = {
  id: string;
  /** Casilla de la conversación; vacío en Instagram y Facebook. */
  mailAccountId?: string | null;
  channelType: string;
  threadKey: string;
  participantId: string;
  participantName: string;
  participantEmail?: string | null;
  participantPhone?: string | null;
  lastMessagePreview?: string | null;
  lastMessageAtUtc: string;
  unreadCount: number;
  relatedLeadId?: string | null;
  relatedCustomerId?: string | null;
  relatedQuoteId?: string | null;
  relatedOrderId?: string | null;
  relatedInvoiceId?: string | null;
  relatedOpportunityId?: string | null;
  status?: string;
  assignedToUserId?: string | null;
  suggestionDismissed?: boolean;
  lastIncomingAtUtc?: string | null;
  aiCategory?: string | null;
  aiUrgency?: number | null;
  aiSummary?: string | null;
  needsResponse?: boolean;
  hasIncoming?: boolean;
  hasOutgoing?: boolean;
  tags?: string[];
};

export type MessageReplyTemplate = {
  id: string;
  name: string;
  body: string;
  channelType?: string | null;
};

export type CustomerMatch = {
  id: string;
  legalName: string;
  tradeName?: string | null;
  email?: string | null;
  phone?: string | null;
  whatsApp?: string | null;
};

export type EmailAttachmentMeta = {
  id: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  isInline: boolean;
};

// ==========================================
// HUMAN RESOURCES (RRHH & LIQUIDACIÓN)
// ==========================================
export type Employee = {
  id: string;
  /** Persona (la misma en todos los módulos). La asigna el sistema. */
  personId?: string | null;
  /** "Dependencia" o "Contratado" (monotributo o autónomo: no cobra sueldo por el sistema). */
  engagementType?: "Dependencia" | "Contratado";
  /** Socio empleado que además aporta como autónomo. */
  alsoSelfEmployed?: boolean;
  /** Puesto del organigrama: define qué documentos se le piden. */
  positionId?: string | null;
  fileNumber: string;
  firstName: string;
  lastName: string;
  documentNumber: string;
  cuil: string;
  birthDate?: string | null;
  gender: string;
  nationality: string;
  civilStatus: string;
  address: string;
  city: string;
  province: string;
  postalCode: string;
  phone: string;
  email: string;
  emergencyContactName?: string | null;
  emergencyContactPhone?: string | null;
  hireDate: string;
  seniorityRecognitionDate?: string | null;
  terminationDate?: string | null;
  contractType: number; // 0=Indefinite, 1=FixedTerm, 2=Eventual, 3=TrialPeriod, 4=Internship
  jobTitle: string;
  department: string;
  costCenter: string;
  workplaceLocation: string;
  unionCct: string;
  unionCategory: string;
  healthInsurance: string;
  baseSalary: number;
  hourlyRate: number;
  bankName: string;
  cbu: string;
  bankAlias: string;
  status: number; // 0=Active, 1=Leave, 2=Terminated
  photoPath?: string | null;
  notes?: string | null;
  createdAtUtc: string;
} & EmployeeSocialSecurity;

/** Datos del legajo que pide ARCA (Libro de Sueldos Digital y F.931). */
export type EmployeeSocialSecurity = {
  isUnionMember: boolean;
  socialSecuritySituation: number;
  socialSecurityCondition: number;
  socialSecurityActivity: number | null;
  contractModalityCode: number;
  casualtyCode: number;
  localityCode: string | null;
  healthInsuranceCode: string | null;
  healthInsuranceAdherents: number;
  hasSpouse: boolean;
  childrenCount: number;
  partTime: boolean;
  weeklyHours: number | null;
  agreementId: string | null;
  agreementCategoryId: string | null;
  agreementZone: string | null;
  agreementFlags: string | null;
};

/** Entrega de elementos de protección. "Reemplazado": hay una entrega posterior de lo mismo. */
export type EppDelivery = {
  id: string;
  itemName: string;
  brandModel?: string | null;
  certificateNumber?: string | null;
  quantity: number;
  deliveryDate: string;
  replaceBy?: string | null;
  state: "Entregado" | "Vigente" | "PorVencer" | "Vencido" | "Reemplazado";
  notes?: string | null;
  /** Constancia firmada. */
  fileName?: string | null;
};
export type EppDeliveryWrite = Omit<EppDelivery, "id" | "state" | "fileName">;

/** Capacitaciones: una fila por persona y una celda por curso. `state` vacío: no se le pide y no la hizo. */
export type TrainingGrid = {
  types: { code: string; name: string; validityMonths?: number | null; requiresFile: boolean }[];
  rows: {
    employeeId: string;
    name: string;
    positionTitle?: string | null;
    cells: { code: string; required: boolean; state?: DossierRequirement["state"] | null; expiry?: string | null; documentId?: string | null; hasFile: boolean }[];
  }[];
};

export type OrganizationPosition = {
  id: string;
  title: string;
  department: string;
  reportsToPositionId?: string | null;
  assignedEmployeeId?: string | null;
  mission: string;
  responsibilities: string;
  requiredQualifications: string;
  competencies: string;
  kpis: string;
  level: number; // 1: Dirección, 2: Gerencia, 3: Jefatura, 4: Operativo
  createdAtUtc: string;
};

/** Tipo de documento del legajo (catálogo por empresa). */
export type HrDocumentType = {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  category: "Ingreso" | "Periodico" | "Capacitacion" | "Egreso";
  expires: boolean;
  validityMonths?: number | null;
  warnDays: number;
  /** Se presenta todos los meses, hasta este día; vacío, no es mensual. */
  monthlyDueDay?: number | null;
  /** A mes vencido: el día límite cae en el mes siguiente. */
  monthlyArrears: boolean;
  /** Primer mes que se pide (día 1). */
  monthlyFrom?: string | null;
  /** Los que llevan dos archivos (recibo y acreditación): cómo se llama cada uno. */
  fileLabel?: string | null;
  secondFileLabel?: string | null;
  requiresFile: boolean;
  requiredForAll: boolean;
  appliesTo: "Todos" | "Dependencia" | "Contratado";
  isActive: boolean;
  sortOrder: number;
};

/** Estado calculado por fecha: nunca se carga a mano. */
export type DossierState = "Falta" | "Vencido" | "PorVencer" | "SinFecha" | "SinArchivo" | "Vigente";

export type DossierDocument = {
  id: string;
  documentType: string;
  typeName: string;
  category: string;
  fileName: string;
  hasFile: boolean;
  issueDate?: string | null;
  expiryDate?: string | null;
  effectiveExpiry?: string | null;
  state: DossierState;
  daysRemaining?: number | null;
  notes?: string | null;
  uploadedAtUtc: string;
  /** Categoría de la licencia (B1, C, E1…) u otro detalle. */
  detail?: string | null;
  number?: string | null;
  issuer?: string | null;
  /** Días de aviso propios; vacío, los del tipo. */
  warnDays?: number | null;
  /** Mes que cubre (día 1), en los que se presentan todos los meses. */
  period?: string | null;
  secondFileName?: string | null;
  extraFileName?: string | null;
  /** De los que llevan dos archivos, cuál falta. */
  missingFile?: string | null;
};

/** Datos de un documento del legajo, sin el archivo. */
export type DossierDocumentWrite = Pick<DossierDocument, "issueDate" | "expiryDate" | "notes" | "detail" | "number" | "issuer" | "warnDays" | "period">;

export type DossierRequirement = {
  code: string;
  name: string;
  category: string;
  /** De dónde sale el pedido: "Todos", "Puesto", "Rol", "Vinculación" o "Agregado". */
  source: string;
  state: DossierState;
  documentId?: string | null;
  expiryDate?: string | null;
  daysRemaining?: number | null;
  /** En los mensuales, el mes (día 1) que hay que presentar. */
  period?: string | null;
  missingFile?: string | null;
};

/** Ingresos a planta (plan 71, L2.3). Las claves dicen qué documento es: "company:Art", "person:DNI", "vehicle:1". */
export type PlantAccessMode = "Nada" | "Mail" | "Portal";
export type PlantAccessRule = {
  customerId: string;
  customerName: string;
  mode: PlantAccessMode;
  contactName?: string | null;
  contactEmails?: string | null;
  extras: string[];
  notes?: string | null;
};
export type PlantAccessConfig = {
  options: { key: string; group: string; label: string }[];
  basics: string[];
  /** Casilla desde la que sale; vacía si falta configurarla. */
  sender?: string | null;
  senders: string[];
  rules: PlantAccessRule[];
};
export type PlantAccessOrderRow = {
  id: string;
  code: string;
  customerId?: string | null;
  customerName: string;
  start?: string | null;
  people: number;
  vehicles: number;
  mode: PlantAccessMode | "SinDefinir";
  pending: boolean;
  lastDoneAtUtc?: string | null;
};
export type PlantAccessItem = {
  source: string;
  id: string;
  ownerId: string;
  ownerType: "Company" | "Person" | "Vehicle";
  ownerName: string;
  label: string;
  expirationDate?: string | null;
  state: "Vigente" | "Por vencer" | "Vencido";
  hasFile: boolean;
  /** Lo pide esta planta. */
  required: boolean;
  /** Vence antes de que termine el trabajo. */
  expiresBefore: boolean;
};
export type PlantAccessOrder = {
  id: string;
  code: string;
  customerId?: string | null;
  customerName: string;
  start?: string | null;
  end?: string | null;
  employeeIds: string[];
  vehicleIds: string[];
  isOpen: boolean;
  mode: PlantAccessMode | "SinDefinir";
  contactName?: string | null;
  contactEmails?: string | null;
  notes?: string | null;
  sender?: string | null;
  pending: boolean;
  items: PlantAccessItem[];
  missing: string[];
  subject: string;
  body: string;
  deliveries: { id: string; mode: PlantAccessMode; recipients?: string | null; subject?: string | null; documents: string[]; doneBy: string; doneAtUtc: string }[];
};

/** Contratados y autónomos, o recibos de sueldo: qué meses presentó cada uno. */
export type MonthlyControlRow = {
  employeeId: string;
  name: string;
  engagement: "Dependencia" | "Contratado";
  code: string;
  typeName: string;
  months: { month: string; state: "Presentado" | "SinArchivo" | "Falta" | "Pendiente" | "NoCorresponde"; documentId?: string | null; hasFile: boolean; missingFile?: string | null }[];
  /** Seguro de accidentes personales; vacío si no se le pide. */
  insurance?: DossierRequirement | null;
};

export type DossierOverride = { id: string; code: string; name: string; mode: "Agregar" | "Eximir"; reason?: string | null };

export type Dossier = {
  employeeId: string;
  engagement: "Dependencia" | "Contratado";
  alsoSelfEmployed: boolean;
  positionId?: string | null;
  positionTitle?: string | null;
  completion: number;
  required: number;
  missing: number;
  expired: number;
  dueSoon: number;
  requirements: DossierRequirement[];
  overrides: DossierOverride[];
  documents: DossierDocument[];
};

export type DossierSummary = { employeeId: string; completion: number; required: number; missing: number; expired: number; dueSoon: number };

export type ProcedureManual = {
  id: string;
  code: string;
  title: string;
  area: string;
  version: string;
  effectiveDate: string;
  status: "Vigente" | "EnRevisión" | "Obsoleto" | string;
  description: string;
  documentUrl?: string | null;
  /** Nombre del archivo subido, si tiene. */
  fileName?: string | null;
  createdAtUtc: string;
};

/** Un documento del legajo que hay que atender. expires: es de los que vencen; los otros solo pueden faltar. */
export type HrDueItem = {
  employeeId: string;
  employeeName: string;
  code: string;
  name: string;
  expires: boolean;
  monthly: boolean;
  state: Exclude<DossierState, "Vigente">;
  expiryDate?: string | null;
  daysRemaining?: number | null;
};

/** Con qué está vinculado un movimiento del banco. onAccount: lo que ese pago o cobro no aplicó a ninguna factura. */
/** Con qué está vinculado un cheque: recibo, orden de pago y renglón del banco. */
export type ChequeLinks = { chequeId: string; documents: MovementLink[]; bank?: { accountId: string; accountName: string; date: string } | null };
export type MovementLink = {
  type: "PaymentOrder" | "CollectionReceipt" | "Cheque" | "Transfer" | "ExpenseReport" | "Missing";
  id?: string | null;
  number: string;
  partyId?: string | null;
  partyName?: string | null;
  currency: string;
  onAccount: number;
  invoices: { id: string; number: string; amount: number }[];
};

export type HrDashboardSummary = {
  totalEmployees: number;
  activeEmployees: number;
  leaveEmployees: number;
  terminatedEmployees: number;
  positionsCount: number;
  coveredPositions: number;
  manualsCount: number;
  expiringDocsCount: number;
  due: HrDueItem[];
  departmentDistribution: Array<{ department: string; count: number }>;
};

// ==========================================
// FLEET (GESTIÓN DE FLOTA VEHICULAR)
// ==========================================
export type VehicleType = "Pickup" | "Van" | "Truck" | "Car" | "Forklift" | "SemiTrailer" | "TractorUnit" | "Trailer" | "Other";
export type VehicleStatus = "Active" | "InMaintenance" | "OutOfService" | "Sold";
export type MeterType = "Kilometers" | "Hours" | "Both" | "None";
export type FleetDocType = "VtvRto" | "InsurancePolicy" | "GreenCard" | "GncCard" | "Senasa" | "Ruta" | "Other" | "FireExtinguisher" | "ForkliftCertification";
export type ExpirationState = "Ok" | "DueSoon" | "Expired" | "Missing";

export type Vehicle = {
  id: string;
  plate: string;
  internalCode?: string | null;
  /** Patente o, si no tiene, código interno. */
  label: string;
  brand: string;
  model: string;
  year: number;
  type: VehicleType;
  meterType: MeterType;
  vinChassis: string;
  engineNumber: string;
  currentKilometers: number;
  currentEngineHours: number;
  fuelType: string;
  status: VehicleStatus;
  notes?: string | null;
  createdAtUtc: string;
  expiredCount: number;
  dueSoonCount: number;
  missingCount: number;
  nextExpirationDate?: string | null;
};

export type VehicleWrite = {
  type: VehicleType;
  plate: string;
  internalCode: string;
  brand: string;
  model: string;
  year: number | null;
  meterType: MeterType;
  vinChassis: string;
  engineNumber: string;
  fuelType: string;
  status: VehicleStatus;
  notes: string;
  initialKilometers?: number | null;
  initialHours?: number | null;
};

export type VehicleDocument = {
  id: string;
  /** Nombre del archivo escaneado, si se cargó. */
  fileName?: string | null;
  vehicleId: string;
  documentType: FleetDocType;
  title: string;
  number: string;
  issuer?: string | null;
  issueDate?: string | null;
  expirationDate: string;
  alertDaysBefore: number;
  cost: number;
  isActive: boolean;
  daysRemaining: number;
  state: ExpirationState;
};

export type VehicleDocumentWrite = {
  documentType: FleetDocType;
  expirationDate: string;
  number?: string;
  issuer?: string;
  issueDate?: string;
  alertDaysBefore: number;
  cost?: number;
  title?: string;
};

export type VehicleMeterReading = {
  id: string;
  vehicleId: string;
  readAtUtc: string;
  kilometers?: number | null;
  hours?: number | null;
  isCorrection: boolean;
  note?: string | null;
  createdBy?: string | null;
  createdAtUtc: string;
};

export type FleetExpirationItem = {
  vehicleId: string;
  vehicleLabel: string;
  vehicleName: string;
  vehicleType: VehicleType;
  documentType: FleetDocType;
  documentId?: string | null;
  expirationDate?: string | null;
  daysRemaining?: number | null;
  state: ExpirationState;
};

export type FleetExpirations = { expired: number; dueSoon: number; missing: number; items: FleetExpirationItem[] };

export type CredentialType = "DrivingLicense" | "ForkliftOperator" | "MedicalFitness" | "Other";

export type FleetMember = {
  id: string;
  employeeId: string;
  fullName: string;
  fileNumber: string;
  documentNumber: string;
  jobTitle: string;
  employeeActive: boolean;
  isDriver: boolean;
  isCargoDriver: boolean;
  isForkliftOperator: boolean;
  isTechnician: boolean;
  notes?: string | null;
  expiredCount: number;
  dueSoonCount: number;
  missingCount: number;
  nextExpirationDate?: string | null;
};

export type FleetMemberWrite = {
  employeeId: string;
  isDriver: boolean;
  isCargoDriver: boolean;
  isForkliftOperator: boolean;
  isTechnician: boolean;
  notes?: string;
};

export type PersonExpirationItem = {
  memberId: string;
  employeeId: string;
  fullName: string;
  type: CredentialType;
  credentialId?: string | null;
  expirationDate?: string | null;
  daysRemaining?: number | null;
  state: ExpirationState;
};

export type NoticeSeverity = "Info" | "Warning" | "Critical";
export type NoticeItem = { title: string; detail?: string | null; link?: string | null; severity: NoticeSeverity };
export type NoticeGroup = { code: string; module: string; label: string; items: NoticeItem[] };
export type MyNotices = { total: number; groups: NoticeGroup[] };
export type NoticeSettings = {
  emailDigest: boolean;
  systemMailConfigured: boolean;
  email?: string | null;
  notices: { code: string; module: string; label: string; description: string; enabled: boolean }[];
};

export type MaintenanceType = "Preventive" | "Corrective" | "Urgent" | "Inspection";
export type MaintenanceStatus = "Scheduled" | "InProgress" | "Completed" | "Cancelled";

/** Ítem del plan de mantenimiento con su próximo service. */
export type MaintenancePlan = {
  id: string;
  vehicleId: string;
  title: string;
  intervalKm?: number | null;
  intervalHours?: number | null;
  intervalDays?: number | null;
  alertKm: number;
  alertHours: number;
  alertDays: number;
  lastDoneDate: string;
  lastDoneKm?: number | null;
  lastDoneHours?: number | null;
  /** true si todavía no hay un trabajo cargado: cuenta desde el punto de partida. */
  lastDoneFromBaseline: boolean;
  notes?: string | null;
  nextKm?: number | null;
  kmLeft?: number | null;
  nextHours?: number | null;
  hoursLeft?: number | null;
  nextDate?: string | null;
  daysLeft?: number | null;
  state: ExpirationState;
  dueText: string;
};

export type MaintenancePlanWrite = {
  title: string;
  intervalKm?: number | null;
  intervalHours?: number | null;
  intervalDays?: number | null;
  alertKm: number;
  alertHours: number;
  alertDays: number;
  lastDoneDate?: string;
  lastDoneKm?: number | null;
  lastDoneHours?: number | null;
  notes?: string;
};

export type VehicleMaintenance = {
  id: string;
  vehicleId: string;
  vehicleLabel?: string | null;
  type: MaintenanceType;
  status: MaintenanceStatus;
  title: string;
  description: string;
  date: string;
  km?: number | null;
  hours?: number | null;
  workshop: string;
  invoiceReference?: string | null;
  /** No llega a quien no tiene el permiso de costos. */
  totalCost?: number;
  planIds: string[];
  planTitles: string[];
  createdBy?: string | null;
};

export type VehicleMaintenanceWrite = {
  type: MaintenanceType;
  status: MaintenanceStatus;
  title: string;
  date: string;
  km?: number | null;
  hours?: number | null;
  workshop?: string;
  invoiceReference?: string;
  totalCost?: number;
  description?: string;
  planIds: string[];
};

export type ServiceDueItem = {
  vehicleId: string;
  vehicleLabel: string;
  vehicleName: string;
  vehicleStatus: VehicleStatus;
  planId: string;
  title: string;
  kmLeft?: number | null;
  hoursLeft?: number | null;
  nextDate?: string | null;
  daysLeft?: number | null;
  state: ExpirationState;
  dueText: string;
};

export type FleetMaintenanceOverview = {
  expired: number;
  dueSoon: number;
  services: ServiceDueItem[];
  inShop: VehicleMaintenance[];
  scheduled: VehicleMaintenance[];
  recent: VehicleMaintenance[];
};

export type VehicleFuelLog = {
  id: string;
  vehicleId: string;
  vehicleLabel: string;
  date: string;
  employeeId?: string | null;
  personName?: string | null;
  km?: number | null;
  hours?: number | null;
  liters: number;
  /** Importes: no llegan a quien no tiene el permiso de costos. */
  pricePerLiter?: number;
  totalCost?: number;
  station: string;
  paymentMethod: string;
  kmPerLiter?: number | null;
  litersPerHour?: number | null;
  notes?: string | null;
  createdBy?: string | null;
};

export type VehicleFuelLogWrite = {
  vehicleId: string;
  date: string;
  liters: number;
  pricePerLiter?: number | null;
  totalCost?: number | null;
  km?: number | null;
  hours?: number | null;
  employeeId?: string | null;
  station?: string;
  paymentMethod?: string;
  notes?: string;
};

export type VehicleCostRow = {
  vehicleId: string;
  vehicleLabel: string;
  vehicleName: string;
  vehicleType: VehicleType;
  km: number;
  hours: number;
  liters: number;
  fuelCost: number;
  maintenanceCost: number;
  documentsCost: number;
  totalCost: number;
  costPerKm?: number | null;
  costPerHour?: number | null;
  kmPerLiter?: number | null;
  litersPerHour?: number | null;
};

export type FleetCosts = {
  from: string;
  to: string;
  totals: { liters: number; fuelCost: number; maintenanceCost: number; documentsCost: number; totalCost: number };
  rows: VehicleCostRow[];
};

export type ServiceOrderStatus = "Pending" | "Scheduled" | "InProgress" | "Completed" | "Cancelled";
export type ResourceRef = { id: string; label: string };
export type ResourceStatus = { id: string; label: string; detail?: string | null; blockers: string[]; warnings: string[] };

export type NoSalesOrderReason = "Warranty" | "Visit" | "Courtesy" | "Internal";
export type RemitoOption = { id: string; number: string; customerId: string; customerName: string; date: string };

export type ServiceOrder = {
  id: string;
  number: number;
  code: string;
  status: ServiceOrderStatus;
  customerId?: string | null;
  customerName: string;
  salesOrderId?: string | null;
  salesOrderNumber?: string | null;
  /** Sin pedido: el motivo (vacío en las órdenes anteriores a pedirlo). */
  noOrderReason?: NoSalesOrderReason | null;
  location?: string | null;
  description: string;
  start?: string | null;
  end?: string | null;
  people: ResourceRef[];
  vehicles: ResourceRef[];
  workPerformed?: string | null;
  observations?: string | null;
  completedAt?: string | null;
  createdBy?: string | null;
  problems: string[];
  remitoId?: string | null;
  remitoNumber?: string | null;
  stockAppliedAt?: string | null;
  /** El remito salió de esta orden (falso si es uno vinculado a una garantía). */
  remitoGenerated: boolean;
  closedBy?: string | null;
  signedFileName?: string | null;
};

export type ServiceOrderItem = { id: string; productId?: string | null; code: string; description: string; quantity: number; unit: string; serialNumbers?: string | null; billable: boolean };
export type ServiceOrderItemWrite = { productId?: string | null; code?: string; description?: string; quantity: number; unit?: string; serialNumbers?: string;
  billable?: boolean; unitPrice?: number | null; discountPercent?: number; taxRate?: number | null; quoted?: boolean };
/** Repuestos con precios (solo Ventas) y el neto del pedido, para avisar si se pasa. */
export type ServiceOrderClosing = {
  currency: string;
  orderNet?: number | null;
  customerPurchaseOrder?: string | null;
  partsEditable: boolean;
  items: (ServiceOrderItem & { unitPrice?: number | null; discountPercent: number; taxRate?: number | null; quoted: boolean; agreedPrice?: number | null })[];
};
export type ServiceOrderEvent = { id: string; at: string; by: string; text: string };
export type ServiceOrderProduct = { id: string; code: string; name: string; unit: string; type: string; trackStock: boolean; hasSerialNumber: boolean; stock: number; taxRate: number };
export type ServiceOrderRemitoPreview = {
  ready: boolean;
  problem?: string | null;
  salesOrderId?: string | null;
  salesOrderNumber?: string | null;
  orderLines: { id: string; productId?: string | null; description: string; ordered: number; delivered: number; pending: number }[];
};

export type ServiceOrderWrite = {
  description: string;
  customerId?: string | null;
  customerName?: string;
  salesOrderId?: string | null;
  noOrderReason?: NoSalesOrderReason | null;
  remitoId?: string | null;
  location?: string;
  start?: string | null;
  end?: string | null;
  employeeIds: string[];
  vehicleIds: string[];
};

export type SalesOrderToCoordinate = { id: string; orderNumber: string; customerId: string; customerName: string; status: string; createdAtUtc: string; serviceOrders: number; services: number };
export type AgendaEvent = { date: string; kind: "expiration" | "shop"; title: string; detail?: string | null; link: string };
export type ServiceAgenda = {
  from: string;
  to: string;
  orders: ServiceOrder[];
  events: AgendaEvent[];
  unscheduled: ServiceOrder[];
  toCoordinate: SalesOrderToCoordinate[];
};

export type UserInfo = {
  id: string;
  fullName: string;
  email: string;
  role: string;
  allowedModulesJson?: string | null;
  isTechnicalDirector?: boolean;
};

export type TenantInfo = {
  id: string;
  legalName: string;
  tradeName?: string | null;
  documentNumber: string;
};

export type AuthResponse = {
  token?: string;
  user?: UserInfo;
  tenant?: TenantInfo;
  availableTenants: TenantInfo[];
  requiresTenantSelection?: boolean;
};

export type GrainContract = {
  id: string;
  tenantId: string;
  contractNumber: string;
  contractType: string;
  grainType: string;
  harvest: string;
  pricingMode: string;
  pricePerTon: number;
  currency: string;
  pricingReference?: string | null;
  totalTons: number;
  deliveredTons: number;
  fixedTons: number;
  liquidatedTons: number;
  sellerCustomerId?: string | null;
  sellerName: string;
  buyerCustomerId?: string | null;
  buyerName: string;
  brokerCommissionPercentage: number;
  brokerCommissionAmount: number;
  deliveryPort?: string | null;
  deliveryStartDate?: string | null;
  deliveryEndDate?: string | null;
  status: string;
  notes?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
};

export type GrainPriceFixation = {
  id: string;
  tenantId: string;
  contractId: string;
  fixationNumber: string;
  fixationDateUtc: string;
  fixedTons: number;
  pricePerTon: number;
  currency: string;
  marketReference?: string | null;
  brokerageAmount: number;
  notes?: string | null;
  status: string;
  createdAtUtc: string;
};

export type GrainDelivery = {
  id: string;
  tenantId: string;
  contractId: string;
  deliveryNumber: string;
  cpeNumber?: string | null;
  ctgNumber?: string | null;
  truckPlate?: string | null;
  trailerPlate?: string | null;
  driverName?: string | null;
  grossWeightKg: number;
  tareWeightKg: number;
  netWeightKg: number;
  humidityPercentage: number;
  foreignMatterPercentage: number;
  damagedPercentage: number;
  commercialNetWeightTons: number;
  qualityGrade: string;
  destinationSiloOrPort?: string | null;
  receivedAtUtc: string;
  status: string;
};

export type GrainMarketPrice = {
  id: string;
  tenantId: string;
  priceDate: string;
  grainType: string;
  market: string;
  currency: string;
  settlementPrice: number;
  minPrice?: number | null;
  maxPrice?: number | null;
  dailyVariationPercentage: number;
  createdAtUtc: string;
};

export type GrainDashboardData = {
  totalContractedTons: number;
  totalDeliveredTons: number;
  totalFixedTons: number;
  totalPendingTons: number;
  totalBrokerageEarnedUsd: number;
  activeContractsCount: number;
  positionSummary: Array<{
    grainType: string;
    totalTons: number;
    buyTons: number;
    sellTons: number;
    deliveredTons: number;
    openFixationTons: number;
    netPositionTons: number;
  }>;
  recentContracts: GrainContract[];
  recentDeliveries: GrainDelivery[];
  marketPrices: GrainMarketPrice[];
};

// ==========================================
// Metrology & Quality Professional Types
// ==========================================
export type MetrologyEquipment = {
  id: string;
  tenantId: string;
  code: string;
  description: string;
  brand: string;
  model: string;
  serialNumber: string;
  customerId?: string | null;
  customerName?: string | null;
  location?: string | null;
  applicableStandard: "Res25_2025" | "Res2307_80";
  approvalCode?: string | null;
  platformType: "TruckScale" | "Platform" | "Hopper" | "Suspended" | "Counter";
  platformApprovalCode?: string | null;
  platformApprovalNumber?: string | null;
  platformApprovalDate?: string | null;
  platformDimensions?: string | null;
  indicator1Brand?: string | null;
  indicator1Model?: string | null;
  indicator1SerialNumber?: string | null;
  indicator1ApprovalCode?: string | null;
  indicator1ApprovalNumber?: string | null;
  indicator1ApprovalDate?: string | null;
  indicator1Type?: string | null;
  hasSecondaryIndicator?: boolean;
  indicator2Brand?: string | null;
  indicator2Model?: string | null;
  indicator2SerialNumber?: string | null;
  indicator2ApprovalCode?: string | null;
  indicator2ApprovalNumber?: string | null;
  indicator2ApprovalDate?: string | null;
  indicator2Type?: string | null;
  maxCapacity: number;
  maximumOperationalLoad?: number;
  minCapacity: number;
  divisionD: number;
  verificationIntervalE: number;
  unit: string;
  accuracyClass: string;
  indicationType: string;
  loadCellsCount: number;
  hasTare: boolean;
  status: "Active" | "Inactive" | "Maintenance" | "OutOfService";
  lastCalibrationDate?: string | null;
  nextCalibrationDate?: string | null;
  notes?: string | null;
  createdAtUtc: string;
};

export type StandardWeight = {
  id: string;
  tenantId: string;
  code: string;
  /** Número interno de PG14 (EQ-0001), común a pesas, termómetros y equipos auxiliares. */
  internalCode?: string;
  normalizedId?: string;
  serialNumber?: string | null;
  manufacturer?: string | null;
  lotName?: string | null;
  nominalValue: number;
  unit: string;
  accuracyClass: string;
  material: string;
  errorAsFound?: number | null;
  conventionalMassCorrection?: number | null;
  uncertainty?: number | null;
  unitEc?: string | null;
  factorK?: number | null;
  certificateNumber: string;
  traceabilityLab: string;
  calibrationDate?: string | null;
  expirationDate?: string | null;
  status: "Valid" | "Expired" | "InCalibration" | "OutOfService";
  notes?: string | null;
  createdAtUtc: string;
};

export type CalibrationReport = {
  id: string;
  /** Generic o TruckScale (informe de camionera con su propia carga). */
  reportKind?: string;
  tenantId: string;
  reportNumber: string;
  certificateType: string;
  normativeApplied: string;
  equipmentId: string;
  equipmentCode: string;
  equipmentDescription: string;
  customerId?: string | null;
  customerName?: string | null;
  customerAddress?: string | null;
  customerCuit?: string | null;
  location?: string | null;
  calibrationDate: string;
  nextCalibrationDate?: string | null;
  performedBy: string;
  ambientTemperature: number;
  ambientHumidity: number;
  atmosphericPressure: number;
  initialInspectionPassed: boolean;
  inspectionNotes?: string | null;
  repeatabilityDataJson: string;
  eccentricityDataJson: string;
  linearityDataJson: string;
  uncertaintyDataJson: string;
  weightsUsedJson: string;
  expandedUncertainty: number;
  result: "Apto" | "Apto con Observaciones" | "No Apto";
  observations?: string | null;
  status: "Draft" | "Issued" | "Cancelled" | "Superseded";
  sealsPlaced?: string | null;
  visualInspectionJson?: string | null;
  standardApplied?: string | null;
  regulatoryProfile?: string | null;
  operationType?: string | null;
  documentTitle?: string | null;
  regulatoryStatus?: string | null;
  regulatoryNotice?: string | null;
  testPlanVersion?: string | null;
  reportStatus?: string | null;
  certificateNumber?: string | null;
  verdict?: string | null;
  expandedUncertaintyK2?: number | null;
  approvedBy?: string | null;
  procedureSnapshotJson?: string | null;
  externalDocumentCodesJson?: string | null;
  instructionCode?: string | null;
  thermometerInstrumentId?: string | null;
  /** Temperatura final al cierre del dictamen (°C) */
  finalTemperatureCelsius?: number | null;
  /** Hora final local del dictamen (HH:mm) */
  finalTimeLocal?: string | null;
  /** PG09 R2 — informe emitido que esta enmienda reemplaza */
  supersedesReportId?: string | null;
  /** PG09 R2 — motivo de la modificación */
  amendmentReason?: string | null;
  createdAtUtc: string;
};

export type MetrologyActivityMode = "Laboratory" | "Repairer";

export type MetrologyAssayOption = {
  code: string;
  label: string;
};

export type MetrologyTenantSettings = {
  activityMode: MetrologyActivityMode;
  assays?: MetrologyAssayOption[];
};

export type MetrologyInstrument = {
  id: string;
  tenantId: string;
  code: string;
  /** Número interno de PG14 (EQ-0001), común a pesas, termómetros y equipos auxiliares. */
  internalCode?: string;
  kind: string;
  description?: string | null;
  brand?: string | null;
  model?: string | null;
  serialNumber?: string | null;
  measurementRange?: string | null;
  resolution?: string | null;
  certificateNumber?: string | null;
  traceabilityLab?: string | null;
  calibrationDate?: string | null;
  expirationDate?: string | null;
  status: string;
  notes?: string | null;
  createdAtUtc: string;
};

export type MetrologyTestPoint = {
  step: number;
  targetLoad: number;
  emt: number;
  minAllowed: number;
  maxAllowed: number;
};

export type EccentricityConfig = {
  testLoad: number;
  positionsCount: number;
  emt: number;
  description: string;
  calculatedTestLoad?: number;
  suggestedTestLoad?: number;
};

// ====================================================================
// TIPOS PARA CONTABILIDAD: ASIENTOS MODELOS & CONTABILIZACIÓN EN LOTE
// ====================================================================

export type Account = {
  id: string;
  code: string;
  name: string;
  accountType: string;
  level: number;
  parentCode?: string | null;
  isDirectPosting: boolean;
  currency: string;
  adjustsForInflation: boolean;
  isActive: boolean;
};

export type JournalTemplateLine = {
  id?: string;
  orderIndex: number;
  accountId?: string | null;
  accountCode: string;
  accountName: string;
  debitCredit: "Debit" | "Credit";
  amountSource: string;
  condition: string;
  isInvertedSign: boolean;
  memoTemplate?: string | null;
};

export type JournalTemplate = {
  id: string;
  code: string;
  name: string;
  sourceModule: "Sales" | "Purchases" | "Finance" | "Inventory" | "Payroll" | "Fleet" | string;
  documentType: string;
  description: string;
  status: "Active" | "Inactive";
  entrySeries: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  lines: JournalTemplateLine[];
};

export type AmountSourceVariableInfo = {
  key: string;
  label: string;
  description: string;
  category: string;
  applicableModules: string[];
};

export type UnpostedDocumentsSummary = {
  totalPendingCount: number;
  salesPendingCount: number;
  purchasesPendingCount: number;
  financePendingCount: number;
  inventoryPendingCount: number;
  oldestPendingDate?: string | null;
  newestPendingDate?: string | null;
};

export type JournalEntryLinePreview = {
  accountCode: string;
  accountName: string;
  debit: number;
  credit: number;
  memo: string;
};

export type BatchPostingPreviewItem = {
  documentId: string;
  documentNumber: string;
  documentType: string;
  sourceModule: string;
  date: string;
  counterpartyName: string;
  documentAmount: number;
  templateCode: string;
  templateName: string;
  lines: JournalEntryLinePreview[];
};

export type AccountBalanceSummary = {
  accountCode: string;
  accountName: string;
  totalDebit: number;
  totalCredit: number;
};

export type BatchPostingPreview = {
  documentsCount: number;
  estimatedEntriesCount: number;
  totalLinesCount: number;
  totalDebit: number;
  totalCredit: number;
  isBalanced: boolean;
  accountsAffected: AccountBalanceSummary[];
  previewItems: BatchPostingPreviewItem[];
  warnings: string[];
  unmappedDocuments: string[];
};

export type BatchPostingRun = {
  id: string;
  batchNumber: string;
  executedAtUtc: string;
  executedBy: string;
  periodStart: string;
  periodEnd: string;
  modulesIncluded: string;
  documentsProcessedCount: number;
  entriesGeneratedCount: number;
  errorsCount: number;
  status: "Completed" | "CompletedWithWarnings" | "Failed" | "Reverted";
  durationSeconds: number;
  summaryJson: string;
  logDetailsJson: string;
  filtersAppliedJson: string;
};

export type BatchPostingExecuteResponse = {
  batchRunId: string;
  batchNumber: string;
  documentsProcessed: number;
  entriesGenerated: number;
  errorsCount: number;
  totalDebit: number;
  totalCredit: number;
  status: string;
  durationSeconds: number;
  entryNumbers: string[];
  exceptions: string[];
};

export type PaymentOrderLine = {
  id: string;
  paymentOrderId: string;
  method: "Cash" | "BankTransfer" | "ChequeOwn" | "ChequeThirdParty" | "Retention" | string;
  amount: number;
  currency: string;
  accountId?: string | null;
  bankMovementId?: string | null;
  chequeId?: string | null;
  retentionType?: string | null;
  retentionCertificate?: string | null;
  notes?: string | null;
  createdAtUtc: string;
};

export type PaymentOrderImputation = {
  id: string;
  paymentOrderId: string;
  purchaseInvoiceId: string;
  invoiceNumber: string;
  invoiceTotal: number;
  amountImputed: number;
  amountUsd?: number | null;
  invoiceExchangeRate?: number | null;
  exchangeDifferenceArs?: number | null;
  createdAtUtc: string;
};

export type PaymentOrder = {
  id: string;
  supplierId?: string | null;
  supplierName: string;
  supplierTaxId?: string | null;
  orderNumber: string;
  amount: number;
  currency: string;
  paymentDateUtc: string;
  notes?: string | null;
  status: string;
  voidReason?: string | null;
  voidedAtUtc?: string | null;
  voidedBy?: string | null;
  advanceAmount?: number;
  paymentExchangeRate?: number | null;
  createdAtUtc: string;
  linesCount?: number;
  invoicesCount?: number;
  invoicesSummary?: string;
  lines?: PaymentOrderLine[];
  imputations?: PaymentOrderImputation[];
};

export type PaymentOrderWriteRequest = {
  paymentExchangeRate?: number | null;
  supplierId?: string | null;
  supplierName: string;
  supplierTaxId?: string | null;
  paymentDateUtc: string;
  currency: string;
  amount: number;
  notes?: string | null;
  lines: Array<{
    method: string;
    amount: number;
    currency: string;
    accountId?: string | null;
    bankMovementId?: string | null;
    chequeId?: string | null;
    retentionType?: string | null;
    retentionCertificate?: string | null;
    notes?: string | null;
  }>;
  imputations: Array<{
    purchaseInvoiceId: string;
    invoiceNumber: string;
    invoiceTotal: number;
    amountImputed: number;
    amountUsd?: number | null;
  }>;
};

/** Una línea del Libro IVA en pesos (las notas de crédito, en negativo). */
export type VatBookRow = {
  date: string;
  voucher: string;
  counterpartyDocument: string;
  counterpartyName: string;
  currency: string;
  exchangeRate: number;
  net21: number;
  vat21: number;
  net105: number;
  vat105: number;
  net27: number;
  vat27: number;
  netOther: number;
  vatOther: number;
  exempt: number;
  perceptionVat: number;
  perceptionIibb: number;
  otherTaxes: number;
  total: number;
  /** Lo que lee el estudio (Compras): imputación, documento, condición, jurisdicción y rubros. */
  accountingDate?: string | null;
  documentType: string;
  taxCondition: string;
  jurisdiction: string;
  categories: string;
  /** Compras: el nombre con que se cargó cada renglón. */
  products: string;
  net25: number;
  vat25: number;
  perceptionGanancias: number;
  internalTaxes: number;
  municipalTaxes: number;
};

export type VatBook = { rows: VatBookRow[]; totals: VatBookRow };

export type VatBooks = { year: number; month: number; sales: VatBook; purchases: VatBook; problems: string[] };

export type FxRevaluationRow = {
  accountId: string;
  accountCode: string;
  accountName: string;
  currency: string;
  foreignBalance: number;
  bookBalance: number;
  revaluedBalance: number;
  difference: number;
};

export type FxRevaluationPreview = {
  date: string;
  rate: number;
  rows: FxRevaluationRow[];
  netDifference: number;
  existingEntryNumber: number | null;
};

export type FiscalYearStatus = {
  start: string;
  end: string;
  label: string;
  status: "Open" | "Closed";
  closingEntryNumbers: number[];
  result: number;
  pendingDocuments: number;
};

export type FiscalYears = { fiscalYearEndMonth: number; years: FiscalYearStatus[] };

export type JournalBookEntry = {
  order: number;
  fiscalYear: string;
  id: string;
  entryNumber: number;
  date: string;
  concept: string;
  entryType: string;
  sourceModule: string;
  totalDebit: number;
  totalCredit: number;
  lines: { accountCode: string; accountName: string; debit: number; credit: number; memo?: string | null; currency: string; originalAmount?: number | null }[];
};

export type JournalBook = { from: string; to: string; entries: JournalBookEntry[]; totalDebit: number; totalCredit: number };

export type InventoryValuationLine = {
  productId: string;
  code: string;
  name: string;
  quantity: number;
  unitCostArs: number;
  valueArs: number;
  costSource: "LastPurchase" | "ProductCost" | "Missing";
};

export type InventoryValuationPreview = {
  date: string;
  lines: InventoryValuationLine[];
  inventoryValue: number;
  bookBalance: number;
  difference: number;
  withoutCost: number;
  existingEntryNumber: number | null;
};

export type FixedAssetInput = {
  code: string;
  name: string;
  acquisitionDate: string;
  cost: number;
  residualValue: number;
  usefulLifeMonths: number;
  assetAccountCode: string;
  accumulatedAccountCode: string;
  expenseAccountCode?: string;
  notes?: string;
};

export type FixedAsset = FixedAssetInput & {
  id: string;
  accumulatedDepreciation: number;
  depreciatedThrough: string | null;
  status: "Active" | "Disposed";
  disposedAt: string | null;
  monthlyDepreciation: number;
  bookValue: number;
};

export type DepreciationPreview = {
  date: string;
  rows: { assetId: string; code: string; name: string; expenseAccountCode: string; accumulatedAccountCode: string; amount: number }[];
  total: number;
  existingEntryNumber: number | null;
};

export type InflationPreview = {
  date: string;
  fiscalYear: string;
  closingIndex: number;
  markedAccounts: number;
  rows: { accountCode: string; accountName: string; historical: number; restated: number; adjustment: number }[];
  recpam: number;
  missingIndices: string[];
  existingEntryNumber: number | null;
};

export type PayrollEmployerSettings = {
  isMiPyme: boolean;
  isCommerceOrServices: boolean;
  activityCode: number | null;
  artInsurer: string | null;
  artContractNumber: string | null;
  artVariablePercent: number;
  artFixedAmount: number;
  lifeInsurancePremium: number;
  falId: string | null;
};

export type PayrollParameters = {
  month: string;
  resolved: { key: string; name: string; value: number | null; validFrom: string | null; norm: string | null; fromCompany: boolean; warning: string | null }[];
  history: { id: string; key: string; validFrom: string; value: number; norm: string; fromCompany: boolean }[];
};

export type AgreementInput = {
  code: string; name: string; union: string; hourDivisor: number; zones: string; notes?: string | null;
  severanceCap?: number | null; severanceCapSource?: string | null;
};
export type Agreement = AgreementInput & { id: string; createdAtUtc: string };
export type AgreementSummary = Agreement & { employees: number };
export type AgreementCategory = { id: string; agreementId: string; group: string; name: string; sortOrder: number };
export type AgreementRuleInput = {
  type: "Addition" | "EmployeeDeduction" | "EmployerContribution";
  code: string;
  name: string;
  basis: "PercentOfBasic" | "PercentOfGross" | "Fixed" | "FixedPerSeniorityYear" | "PercentOfBasicPerSeniorityYear";
  value: number;
  remunerative: boolean;
  appliesTo: "All" | "UnionMembers" | "NonMembers";
  zones: string;
  groups: string;
  requiresFlag: string | null;
  seniorityFromNextMonth: boolean;
  validFrom: string;
  validTo: string | null;
};
export type AgreementRule = Omit<AgreementRuleInput, "validFrom" | "validTo"> & { id: string; validFrom: string; validTo: string | null };
export type AgreementDetail = { agreement: Agreement; categories: AgreementCategory[]; rules: AgreementRule[]; scaleMonths: string[] };
export type AgreementScaleRow = { categoryId: string; zone: string; basic: number; nonRemunerative: number; validFrom: string; source: string; isCurrentMonth: boolean };
export type AgreementSimulation = {
  basic: number;
  seniorityYears: number;
  lines: { code: string; name: string; type: string; remunerative: boolean; amount: number; detail: string }[];
  remunerative: number;
  nonRemunerative: number;
  employeeDeductions: number;
  employerContributions: number;
  warnings: string[];
};

export type PayrollRun = {
  id: string; year: number; month: number; number: number; kind: string; paymentDate: string; status: "Draft" | "Closed";
  lastDepositPeriod: string | null; lastDepositDate: string | null; lastDepositBank: string | null;
  calculatedAtUtc: string | null; closedAtUtc: string | null; closedBy: string | null;
  employeeId: string | null; terminationCause: string | null; noticeGiven: boolean; agreedAmount: number; priorBestSalary: number;
};
export type FinalSettings = { terminationCause: string; noticeGiven: boolean; agreedAmount: number; priorBestSalary: number };
export type WorkCertificate = {
  run: PayrollRun;
  employee: {
    name: string; cuil: string; documentNumber: string; fileNumber: string; hireDate: string; terminationDate: string | null; jobTitle: string;
    category: string | null; agreement: string | null; contractModalityCode: number; partTime: boolean; weeklyHours: number | null;
  };
  periods: { year: number; month: number; kind: string; remunerative: number; nonRemunerative: number; employeeSocialSecurity: number; employer: number }[];
};
export type PayrollRunSummary = Pick<PayrollRun, "id" | "year" | "month" | "number" | "kind" | "paymentDate" | "status" | "closedAtUtc" | "terminationCause"> & {
  payslips: number; net: number; gross: number; employeeName: string | null;
};
export type PayrollNovelty = { id: string; employeeId: string; kind: string; quantity: number; amount: number; description: string | null };
export type PayrollRunDetail = {
  run: PayrollRun;
  novelties: PayrollNovelty[];
  payslips: { id: string; employeeId: string; employeeName: string; category: string; daysWorked: number; remunerative: number; nonRemunerative: number; deductions: number; net: number; employerCost: number; warnings: string | null; signedAtUtc: string | null }[];
  totals: { remunerative: number; nonRemunerative: number; deductions: number; net: number; employerCost: number; f931: number };
};
export type PayslipLine = { id: string; order: number; code: string; name: string; kind: "Remunerative" | "NonRemunerative" | "Deduction" | "Employer"; quantity: number; amount: number; detail: string | null };
export type Payslip = {
  id: string; employeeId: string; employeeName: string; cuil: string; fileNumber: string; agreement: string; category: string; hireDate: string;
  assignedSalary: number; daysWorked: number; remunerative: number; nonRemunerative: number; deductions: number; net: number;
  contributionsBase: number; employeeContributionsBase: number; warnings: string | null; contentHash: string | null; signedAtUtc: string | null;
  lines: PayslipLine[];
};
export type LsdConcept = { code: string; name: string; kind: "Remunerative" | "NonRemunerative" | "Deduction"; arcaCode: string; defaultArcaCode: string; repeats: boolean };
export type LsdCheck = {
  fileName: string; errors: string[]; warnings: string[];
  summary: {
    workers: number; liquidations: number[]; remunerative: number; pensionContributions: number; pamiContributions: number; healthContributions: number;
    employerSocialSecurity: number; fal: number; employerHealth: number; art: number; lifeInsurance: number; total: number; detraction: number;
  };
};
export type VacationRow = {
  employeeId: string; employeeName: string; fileNumber: string; entitled: number; detail: string; taken: number; remaining: number;
  leaves: { id: string; startDate: string; endDate: string; days: number; notes: string | null }[];
};
export type PayslipDetail = { run: PayrollRun; payslip: Payslip; intact: boolean };

/** Configuración de la IA (lectura de mails). La clave nunca vuelve: solo si hay una y sus últimos 4 caracteres. */
export type AiSettings = {
  provider: string;
  readerModel: string;
  hasKey: boolean;
  keyHint?: string | null;
  monthlyBudgetUsd: number;
  mailReadingEnabled: boolean;
  autoOpportunities: boolean;
  webCuitLookupEnabled?: boolean;
  supervisorEnabled: boolean;
  supervisorModel: string;
  businessDescription: string;
  enabledAtUtc?: string | null;
  lastError?: string | null;
  monthSpentUsd: number;
  monthCalls: number;
  recentUsage?: Array<{
    atUtc: string;
    feature: string;
    model: string;
    ok: boolean;
    error?: string | null;
    costUsd: number;
  }>;
};

export type CommercialCircuitReport = {
  customer?: {
    id: string;
    name: string;
    documentNumber: string;
    taxCondition: string;
    addedAutomatically: boolean;
    hasFiscalAddress: boolean;
  } | null;
  contact?: {
    saved: boolean;
    name?: string | null;
    position?: string | null;
    hasPhone: boolean;
  } | null;
  lead?: { id: string; name: string; status: string } | null;
  opportunity?: {
    id: string;
    title: string;
    stage: string;
    stageLabel: string;
    amount?: number | null;
    currency?: string | null;
    ownerName?: string | null;
    hasNextAction: boolean;
    nextFollowUpUtc?: string | null;
  } | null;
  quotes: Array<{
    id: string;
    number: string;
    revision: number;
    status: string;
    statusLabel: string;
    sentAtUtc?: string | null;
    daysSinceSent?: number | null;
    validUntilUtc: string;
    isExpired: boolean;
    total?: number | null;
    currency: string;
  }>;
  missingItems: Array<{
    code: string;
    severity: "ok" | "warn" | "danger" | "info";
    text: string;
    link?: string | null;
  }>;
  isComplete: boolean;
  aiLastTrace?: string | null;
  aiMissingInfo?: string | null;
  aiQuoteDeadlineUtc?: string | null;
  customerHistory?: {
    totalQuotes: number;
    acceptedQuotes: number;
    overdueInvoicesCount: number;
    overdueAmountArs?: number | null;
    overdueAmountUsd?: number | null;
  } | null;
  purchaseConfirmation?: {
    quoteId: string;
    quoteNumber: string;
    purchaseOrderNumber?: string | null;
    isPartial: boolean;
    confirmedCount: number;
    totalLineCount: number;
    confirmedLineIds: string[];
    confirmedDescriptions: string[];
  } | null;
};

export type AiDraftResult = {
  ok: boolean;
  body?: string | null;
  error?: string | null;
  circuit?: CommercialCircuitReport | null;
};

export type CollectionReminderDraftResult = {
  ok: boolean;
  to?: string | null;
  subject?: string | null;
  body?: string | null;
  usedAi: boolean;
  overdueCount: number;
  invoices: Array<{
    id: string;
    number: string;
    dueDate: string;
    daysOverdue: number;
    currency: string;
    pendingAmount: number;
  }>;
  error?: string | null;
};

/** Algo que encontró la revisión del CRM: arreglado solo (Applied), propuesto (Proposed), aprobado, descartado o deshecho. */
export type CrmReviewItem = {
  id: string;
  kind: string;
  status: "Applied" | "Proposed" | "Approved" | "Dismissed" | "Undone";
  title: string;
  reason: string;
  link?: string | null;
  createdAtUtc: string;
  resolvedAtUtc?: string | null;
  /** Datos de la propuesta (por ejemplo, { customerIds: [a, b] } en clientes duplicados). */
  payloadJson?: string;
};

export type CustomerMergePreview = {
  keep: { id: string; name: string; cuit?: string | null };
  remove: { id: string; name: string; cuit?: string | null };
  moves: { table: string; label: string; count: number }[];
  error?: string | null;
};

/** Un dato que cambió: qué decía antes y qué dice ahora. */
export type ChangeField = { field: string; before?: unknown; after?: unknown };

/** Historial de cambios: I = cargó, U = cambió, D = borró. */
export type ChangeEntry = {
  id: number; atUtc: string; userName?: string | null; origin?: string | null; reason?: string | null; action: "I" | "U" | "D";
  entity: string; entityId?: string | null; parentId?: string | null; label?: string | null; changes: ChangeField[];
};

/** Con qué número sigue un documento. */
export interface DocumentNumber {
  kind: string; label: string; usesPointOfSale: boolean; pointOfSale?: string | null; nextNumber: number; example: string;
  lastUsed?: string | null; changedBy?: string | null; changedAtUtc?: string | null;
}

/** Sale más de lo que hay en el depósito principal. */
export interface StockShortage {
  productId: string; code: string; name: string; unit: string; requested: number; available: number; elsewhere: number;
}
