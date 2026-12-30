import type {
  Activity,
  CustomerDetail,
  CustomerSummary,
  CustomerWrite,
  ExchangeRates,
  HistoricalQuote,
  HistoricalQuoteDetail,
  Lead,
  Opportunity,
  Order,
  OrderStatus,
  OrderWrite,
  Paged,
  Product,
  ProductCategory,
  PipelineReport,
  Quote,
  QuoteRevisionSummary,
  QuoteWrite
} from "./types";
import type {
  AccountingMapping,
  CostCenter,
  FiscalPeriod,
  GeneralLedgerRow,
  JournalEntry,
  JournalEntryLineWrite,
  LedgerAccount,
  PnlStatement,
  TrialBalance
} from "./types/accounting";
import type {
  BankImportPreviewResult,
  BankImportProfile,
  BankColumnMap,
  CollectionReceiptDetail,
  CollectionReceiptImputationWrite,
  CollectionReceiptLineWrite,
  FinanceAccount,
  FinanceAvailableMovement,
  FinanceConcept,
  FinanceConceptRule,
  FinanceMovementReview,
  FinanceReconciliationResult,
  ReceivedCheque
} from "./types/finance";

const API_BASE = "";

/** Cuerpo de una respuesta con error. Si contestó el servidor web y no el sistema (por ejemplo, durante una actualización), un aviso claro en lugar de HTML. */
async function errorBody(response: Response): Promise<string> {
  const text = await response.text();
  if ([502, 503, 504].includes(response.status) && !text.trimStart().startsWith("{"))
    return "El sistema se está actualizando o no responde. Esperá un minuto y volvé a intentar: lo que cargaste sigue en la pantalla.";
  if (response.status === 413) return "El archivo es demasiado grande.";
  return /^\s*<(!doctype|html)/i.test(text) ? `El servidor contestó con un error (${response.status}).` : text;
}

async function request<T>(path: string, options?: RequestInit): Promise<T> {
  const normalToken = typeof window !== "undefined" ? localStorage.getItem("leal_token") : null;
  const superToken = typeof window !== "undefined" ? localStorage.getItem("leal_superadmin_token") : null;
  const isSuperAdminApi = path.startsWith("/api/v1/superadmin");
  const token = isSuperAdminApi ? superToken : (normalToken || superToken);
  const tenantId = typeof window !== "undefined" ? localStorage.getItem("leal_tenant_id") : null;

  const headers: Record<string, string> = {
    "Content-Type": "application/json",
    ...(options?.headers ? (options.headers as Record<string, string>) : {})
  };

  if (token) {
    headers["Authorization"] = `Bearer ${token}`;
  }
  if (tenantId) {
    headers["X-Tenant-Id"] = tenantId;
  }
  if (typeof window !== "undefined" && localStorage.getItem("leal_presentation_mode") === "1") {
    headers["X-Presentation-Mode"] = "1";
  }
  const userStr = typeof window !== "undefined" ? localStorage.getItem("leal_user") : null;
  if (userStr) {
    try {
      const u = JSON.parse(userStr);
      if (u?.id) headers["X-User-Id"] = u.id;
    } catch {}
  }

  const response = await fetch(`${API_BASE}${path}`, {
    ...options,
    headers
  });

  if (!response.ok) {
    const errorText = await errorBody(response);
    let message = `Error (${response.status})`;
    let code: string | undefined;
    try {
      const parsed = JSON.parse(errorText);
      code = parsed?.title;
      if (typeof parsed === "string") {
        message = parsed;
      } else {
        message = parsed.error || parsed.detail || parsed.description || parsed.title || parsed.message || message;
      }
    } catch {
      message = errorText || message;
    }
    // El código del error, para las pantallas que ofrecen confirmar y seguir.
    throw Object.assign(new Error(message), { code });
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return response.json() as Promise<T>;
}

type SharedEntry = { at: number; promise: Promise<unknown> };
const sharedRequests = new Map<string, SharedEntry>();

/**
 * Comparte una misma lectura entre varios componentes que la consultan periódicamente
 * (campana, contador del menú, notificaciones del navegador): una sola llamada por ventana
 * de tiempo, y con la pestaña oculta se reutiliza el último resultado sin ir al servidor.
 */
function sharedRequest<T>(path: string, ttlMs: number): Promise<T> {
  const cached = sharedRequests.get(path);
  const now = Date.now();
  const hidden = typeof document !== "undefined" && document.visibilityState === "hidden";
  if (cached && (hidden || now - cached.at < ttlMs)) {
    return cached.promise as Promise<T>;
  }
  const promise = request<T>(path).catch((error) => {
    sharedRequests.delete(path);
    throw error;
  });
  sharedRequests.set(path, { at: now, promise });
  return promise;
}

/** Todo el directorio en un solo pedido (role "" = clientes y proveedores), sin cortes de página. */
async function requestAllDirectory(role: string, search = ""): Promise<CustomerSummary[]> {
  const page = await request<Paged<CustomerSummary>>(
    `/api/v1/crm/customers?all=true&role=${encodeURIComponent(role)}&search=${encodeURIComponent(search)}`
  );
  return page.items;
}

const EMPLOYEE_STATUS = ["Active", "Leave", "Terminated"];
const CONTRACT_TYPES = ["Indefinite", "FixedTerm", "Eventual", "TrialPeriod", "Internship"];

/** La API manda los enums como texto ("Active"); las pantallas de RRHH trabajan con el número (0 = Activo). */
function employeeCodes(e: import("./types").Employee): import("./types").Employee {
  const code = (value: unknown, names: string[]) => typeof value === "string" ? Math.max(0, names.indexOf(value)) : Number(value ?? 0);
  return { ...e, status: code(e.status, EMPLOYEE_STATUS), contractType: code(e.contractType, CONTRACT_TYPES) };
}

async function requestBlob(path: string, body?: object): Promise<Blob> {
  const normalToken = typeof window !== "undefined" ? localStorage.getItem("leal_token") : null;
  const superToken = typeof window !== "undefined" ? localStorage.getItem("leal_superadmin_token") : null;
  const token = normalToken || superToken;
  const tenantId = typeof window !== "undefined" ? localStorage.getItem("leal_tenant_id") : null;
  const headers: Record<string, string> = {};
  if (token) headers["Authorization"] = `Bearer ${token}`;
  if (tenantId) headers["X-Tenant-Id"] = tenantId;
  if (body) headers["Content-Type"] = "application/json";
  const response = await fetch(`${API_BASE}${path}`, body ? { method: "POST", headers, body: JSON.stringify(body) } : { headers });
  if (!response.ok) {
    const detail = await response.json().then((j: { error?: string }) => j?.error).catch(() => undefined);
    throw new Error(detail ?? `Error al descargar (${response.status})`);
  }
  return response.blob();
}

/** Último resultado de constatar una factura de compra en ARCA (wscdc). */
export type PurchaseArcaCheck = { purchaseInvoiceId: string; outcome: "Approved" | "Rejected" | "NotCheckable" | "Unavailable"; detail: string; checkedAt: string };

/** Responsable técnico que firma informes de Metrología. */
export type MetrologySignatory = { userId: string; fullName: string; title?: string | null; license?: string | null; hasSignature: boolean; updatedAtUtc: string };

/** Documento que puede ir en el legajo para ingreso a planta. */
export type PlantPacketItem = {
  source: "HrDocument" | "HrDocumentSecond" | "VehicleDocument" | "CompanyDocument"; id: string; ownerType: "Person" | "Vehicle" | "Company"; ownerId: string; ownerName: string;
  label: string; number?: string | null; expirationDate?: string | null; state: "Vigente" | "Por vencer" | "Vencido"; hasFile: boolean; key?: string;
};

/** Documentación de la empresa para ingreso a planta (ART, seguros, procedimientos, capacitaciones). */
export type CompanyDocument = {
  id: string; category: string; categoryLabel: string; title: string; number: string; issuer?: string | null; issueDate?: string | null; expirationDate?: string | null;
  alertDaysBefore: number; isActive: boolean; daysRemaining?: number | null; state: "Ok" | "DueSoon" | "Expired"; fileName?: string | null; period?: string | null;
};
export type CompanyDocumentWrite = { category: string; title?: string; number?: string; issuer?: string; issueDate?: string | null; expirationDate?: string | null; alertDaysBefore: number; period?: string | null };

/** Área de la empresa en RRHH, con cuántos puestos y manuales la usan. */
export type HrArea = { id: string; name: string; sortOrder: number; positions: number; manuals: number };

/** Borrar pide un motivo, que queda en el historial de cambios. */
const remove = <T = void>(path: string, reason: string) =>
  request<T>(path, { method: "DELETE", headers: { "X-Reason": encodeURIComponent(reason) } });

export const api = {
  documentNumbers: () => request<import("./types").DocumentNumber[]>("/api/v1/document-numbers"),
  updateDocumentNumber: (kind: string, body: { pointOfSale: string | null; nextNumber: number }) =>
    request<import("./types").DocumentNumber>(`/api/v1/document-numbers/${kind}`, { method: "PUT", body: JSON.stringify(body) }),
  changeHistory: (params: { entityId?: string; entity?: string; action?: string; search?: string; from?: string; to?: string; before?: number }) => {
    const query = new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== "").map(([k, v]) => [k, String(v)]));
    return request<{ items: import("./types").ChangeEntry[]; next?: number | null }>(`/api/v1/change-history?${query}`);
  },
  getTreasuryReset: () => request<{ accounts: number; movements: number; imports: number; cheques: number; receipts: number; paymentOrders: number; withholdings: number; advances: number; paymentBatches: number; fundOperations: number; expenseReports: number; transfers: number; openingBalances: number }>("/api/v1/finance/treasury-reset"),
  resetTreasury: (confirm: string) => request<unknown>("/api/v1/finance/treasury-reset", { method: "POST", body: JSON.stringify({ confirm }) }),
  getPurchasesReset: () => request<{ purchaseInvoices: number; purchaseOrders: number; receptions: number; requests: number; quotations: number; arcaVouchers: number; salesDrafts: number; protectedPurchaseInvoices: number; protectedSalesInvoices: number }>("/api/v1/purchases/operational-reset"),
  resetPurchases: (confirm: string) => request<unknown>("/api/v1/purchases/operational-reset", { method: "POST", body: JSON.stringify({ confirm }) }),
  deleteFinanceAccount: (accountId: string) => request<void>(`/api/v1/finance/accounts/${accountId}`, { method: "DELETE" }),
  getStatementResetPlan: (accountId: string) =>
    request<{ accountName: string; openingBalance: number; imported: number; deleted: number; keptAsPending: number; systemBackToPending: number; imports: number; from?: string | null; to?: string | null }>(
      `/api/v1/finance/accounts/${accountId}/reset-statement`),
  resetStatement: (accountId: string, confirmName: string, openingBalance: number | null) =>
    request<unknown>(`/api/v1/finance/accounts/${accountId}/reset-statement`, { method: "POST", body: JSON.stringify({ confirmName, openingBalance }) }),
  listFinanceAccounts: () => request<FinanceAccount[]>("/api/v1/finance/accounts"),
  listFinanceConcepts: () => request<FinanceConcept[]>("/api/v1/finance/concepts"),
  createFinanceConcept: (body: object) => request("/api/v1/finance/concepts", { method: "POST", body: JSON.stringify(body) }),
  updateFinanceConcept: (id: string, body: object) => request(`/api/v1/finance/concepts/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listFinanceConceptRules: () => request<FinanceConceptRule[]>("/api/v1/finance/concept-rules"),
  createFinanceConceptRule: (body: object) => request("/api/v1/finance/concept-rules", { method: "POST", body: JSON.stringify(body) }),
  applyFinanceConceptRules: () => request<{ processed: number; suggested: number; pending: number }>("/api/v1/finance/concept-rules/apply", { method: "POST" }),
  listFinanceMovementsForReview: () => request<FinanceMovementReview[]>("/api/v1/finance/movements/review"),
  classifyFinanceMovement: (id: string, body: object) => request(`/api/v1/finance/movements/${id}/classification`, { method: "POST", body: JSON.stringify(body) }),
  createFinanceAccount: (body: { name: string; currency: string; type: string; openingBalance: number; bookingMode?: "Statement" | "Manual" }) => request("/api/v1/finance/accounts", { method: "POST", body: JSON.stringify(body) }),
  createFinanceMovement: (body: { accountId: string; kind: "Credit" | "Debit"; amount: number; currency: string; operationDateUtc: string; description: string; externalReference?: string | null }) =>
    request("/api/v1/finance/movements", { method: "POST", body: JSON.stringify(body) }),
  downloadFinanceBankTemplate: () =>
    requestBlob("/api/v1/finance/imports/bank/template").then(async (blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = "lealcontrol-extracto-plantilla.csv";
      a.click();
      URL.revokeObjectURL(url);
    }),
  getFinanceBankImportProfile: (accountId: string) =>
    request<BankImportProfile>(`/api/v1/finance/imports/bank/profiles/${accountId}`),
  saveFinanceBankImportProfile: (body: {
    accountId: string;
    name?: string;
    columnMap: BankColumnMap;
    delimiter?: string;
    dateFormat?: string;
  }) => request<BankImportProfile>("/api/v1/finance/imports/bank/profiles", { method: "PUT", body: JSON.stringify(body) }),
  /** El archivo va tal como lo baja el banco (CSV o Excel): el servidor reconoce Galicia, Santander y BBVA. */
  previewFinanceBankImport: (accountId: string, source: import("./types/finance").BankImportSource, profileId?: string) =>
    request<BankImportPreviewResult>("/api/v1/finance/imports/bank/preview", {
      method: "POST",
      body: JSON.stringify({ accountId, ...source, profileId: profileId || null })
    }),
  confirmFinanceBankImport: (accountId: string, source: import("./types/finance").BankImportSource, profileId?: string) =>
    request<{
      imported: number;
      updated?: number;
      duplicates: number;
      rejected: number;
      matchedSystem?: number;
      suggestedMatches?: unknown[];
    }>("/api/v1/finance/imports/bank/confirm", {
      method: "POST",
      body: JSON.stringify({ accountId, ...source, profileId: profileId || null })
    }),
  listFinanceMovements: (accountId: string) => request<{ id: string; operationDateUtc: string; kind: string; amount: number; currency: string; description: string; externalReference?: string; transferId?: string; reconciliationStatus: number; linkedEntityType?: string; linkedEntityId?: string }[]>(`/api/v1/finance/accounts/${accountId}/movements`),
    listCollectionAvailableMovements: (accountId?: string, conceptId?: string) => {
    const params = new URLSearchParams();
    if (accountId) params.set("accountId", accountId);
    if (conceptId) params.set("conceptId", conceptId);
    return request<FinanceAvailableMovement[]>(`/api/v1/finance/collections/available-movements?${params.toString()}`);
  },
  listPaymentAvailableMovements: (accountId?: string, conceptId?: string) => {
    const params = new URLSearchParams();
    if (accountId) params.set("accountId", accountId);
    if (conceptId) params.set("conceptId", conceptId);
    return request<FinanceAvailableMovement[]>(`/api/v1/finance/payments/available-movements?${params.toString()}`);
  },
  previewPendingMatches: (accountId: string) =>
    request<{ importedId: string; importedDateUtc: string; importedDescription: string; amount: number; systemDescription: string }[]>(`/api/v1/finance/reconciliation/pending-matches?accountId=${accountId}`),
  applyPendingMatches: (accountId: string) =>
    request<{ joined: number }>(`/api/v1/finance/reconciliation/pending-matches?accountId=${accountId}`, { method: "POST" }),
  listPendingForBankRow: (accountId: string, importedId: string) =>
    request<{
      pending: { id: string; operationDateUtc: string; description: string; amount: number; externalReference?: string | null }[];
      cheques: { id: string; checkNumber: string; dueDateUtc?: string | null; amount: number; party?: string | null; orderNumber?: string | null; blocked?: string | null }[];
    }>(`/api/v1/finance/reconciliation/pending-for/${importedId}?accountId=${accountId}`),
  linkPendingToBankRow: (accountId: string, importedId: string, systemIds: string[]) =>
    request<{ joined: boolean }>("/api/v1/finance/reconciliation/link-pending", { method: "POST", body: JSON.stringify({ accountId, importedId, systemIds }) }),
  linkChequeToBankRow: (chequeId: string, accountId: string, movementId: string) =>
    request<unknown>(`/api/v1/finance/echeqs/${chequeId}/link-movement`, { method: "POST", body: JSON.stringify({ accountId, movementId }) }),
  /** Saca un renglón del extracto que entró dos veces. */
  removeBankDuplicate: (movementId: string, reason: string) => remove(`/api/v1/finance/movements/${movementId}/bank-duplicate`, reason),
  unlinkChequeFromBank: (chequeId: string) => request<unknown>(`/api/v1/finance/echeqs/${chequeId}/unlink-movement`, { method: "POST" }),
  listFinanceMovementDetails: (accountId: string) => request<{ id: string; operationDateUtc: string; description: string; externalReference?: string; kind: string; amount: number; currency: string; reportedBalance?: number; systemBalance: number; difference?: number; reconciliationStatus: string; stage?: string; origin?: string; linkedEntityId?: string | null; transferId?: string | null; links: import("./types").MovementLink[] }[]>(`/api/v1/finance/accounts/${accountId}/movements-detail`),
  reconcileFinanceMovement: (movementId: string, body: { entityType: string; entityId: string }) => request(`/api/v1/finance/movements/${movementId}/reconcile`, { method: "POST", body: JSON.stringify(body) }),
  getWithholdingSettings: () => request<import("./types/finance").WithholdingSettings>("/api/v1/finance/withholdings/settings"),
  saveWithholdingSettings: (body: { isAgent: boolean; agentSince?: string | null }) =>
    request<unknown>("/api/v1/finance/withholdings/settings", { method: "PUT", body: JSON.stringify(body) }),
  saveWithholdingRegime: (body: Omit<import("./types/finance").WithholdingRegime, "id">) =>
    request<import("./types/finance").WithholdingRegime>("/api/v1/finance/withholdings/regimes", { method: "PUT", body: JSON.stringify(body) }),
  saveSupplierWithholdingProfile: (supplierId: string, body: { condition: string; regimeCode: string; excludedUntil?: string | null }) =>
    request<unknown>(`/api/v1/finance/withholdings/suppliers/${supplierId}`, { method: "PUT", body: JSON.stringify(body) }),
  previewWithholding: (body: { supplierId: string; date: string; amount: number; imputations: { purchaseInvoiceId: string; amountImputed: number }[] }) =>
    request<import("./types/finance").WithholdingPreview>("/api/v1/finance/withholdings/preview", { method: "POST", body: JSON.stringify(body) }),
  listWithholdings: (from: string, to: string) => request<import("./types/finance").Withholding[]>(`/api/v1/finance/withholdings?from=${from}&to=${to}`),
  getWithholding: (id: string) => request<import("./types/finance").Withholding>(`/api/v1/finance/withholdings/${id}`),
  downloadSicore: (from: string, to: string) =>
    requestBlob(`/api/v1/finance/withholdings/sicore?from=${from}&to=${to}`).then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `sicore-retenciones-${from}-${to}.txt`;
      a.click();
      URL.revokeObjectURL(url);
    }),
  getSufferedTaxes: (from: string, to: string) => request<import("./types/finance").SufferedTaxes>(`/api/v1/finance/suffered?from=${from}&to=${to}`),
  saveSufferedSettings: (defaultJurisdiction: string | null) =>
    request<unknown>("/api/v1/finance/suffered/settings", { method: "PUT", body: JSON.stringify({ defaultJurisdiction }) }),
  setSufferedJurisdiction: (sourceType: string, sourceId: string, jurisdiction: string) =>
    request<unknown>("/api/v1/finance/suffered/jurisdiction", { method: "PUT", body: JSON.stringify({ sourceType, sourceId, jurisdiction }) }),
  downloadSifere: (kind: "retenciones" | "percepciones", from: string, to: string) =>
    requestBlob(`/api/v1/finance/suffered/sifere/${kind}?from=${from}&to=${to}`).then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `sifere-${kind}-${from}-${to}.txt`;
      a.click();
      URL.revokeObjectURL(url);
    }),
  listSupplierBankAccounts: () => request<{ supplierId: string; cbu: string; alias?: string | null }[]>("/api/v1/finance/payment-batches/suppliers"),
  saveSupplierBankAccount: (supplierId: string, body: { cbu: string; alias?: string | null }) =>
    request<unknown>(`/api/v1/finance/payment-batches/suppliers/${supplierId}`, { method: "PUT", body: JSON.stringify(body) }),
  saveAccountCbu: (accountId: string, cbu: string | null) =>
    request<unknown>(`/api/v1/finance/payment-batches/accounts/${accountId}`, { method: "PUT", body: JSON.stringify({ cbu }) }),
  listPaymentBatchCandidates: (accountId: string) =>
    request<import("./types/finance").PaymentBatchCandidate[]>(`/api/v1/finance/payment-batches/candidates?accountId=${accountId}`),
  listPaymentBatches: () => request<import("./types/finance").PaymentBatch[]>("/api/v1/finance/payment-batches"),
  createPaymentBatch: (body: { accountId: string; movementIds: string[]; requestDate: string; consolidated: boolean }) =>
    request<import("./types/finance").PaymentBatch>("/api/v1/finance/payment-batches", { method: "POST", body: JSON.stringify(body) }),
  cancelPaymentBatch: (id: string) => request<unknown>(`/api/v1/finance/payment-batches/${id}/cancel`, { method: "POST" }),
  downloadInterbanking: (batch: { id: string; number: number }) =>
    requestBlob(`/api/v1/finance/payment-batches/${batch.id}/interbanking`).then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `interbanking-lote-${String(batch.number).padStart(4, "0")}.txt`;
      a.click();
      URL.revokeObjectURL(url);
    }),
  listInvestmentFunds: () => request<import("./types/finance").InvestmentFund[]>("/api/v1/finance/funds"),
  importInvestmentFunds: (body: { fileBase64: string; fileName: string }) =>
    request<{ rows: number; created: number; updated: number; unchanged: number }>("/api/v1/finance/funds/import", { method: "POST", body: JSON.stringify(body) }),
  saveInvestmentFund: (id: string, body: { accountId: string | null; openingUnits: number; openingDate: string | null; openingCost: number; lastUnitValue: number | null; lastUnitValueDate: string | null }) =>
    request<unknown>(`/api/v1/finance/funds/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listExpenseWallets: () => request<import("./types/finance").ExpenseWallet[]>("/api/v1/finance/expense-reports/wallets"),
  createExpenseWallet: (body: { employeeId: string; openingBalance: number }) =>
    request<{ id: string; name: string }>("/api/v1/finance/expense-reports/wallets", { method: "POST", body: JSON.stringify(body) }),
  setWalletOpeningBalance: (id: string, body: { amount: number; reason?: string }) =>
    request<void>(`/api/v1/finance/expense-reports/wallets/${id}/opening-balance`, { method: "PUT", body: JSON.stringify(body) }),
  getExpensePolicy: () => request<import("./types/finance").ExpensePolicy>("/api/v1/finance/expense-reports/policy"),
  saveExpensePolicy: (body: import("./types/finance").ExpensePolicy) =>
    request<unknown>("/api/v1/finance/expense-reports/policy", { method: "PUT", body: JSON.stringify(body) }),
  listExpenseReports: (employeeId?: string) =>
    request<import("./types/finance").ExpenseReportSummary[]>(`/api/v1/finance/expense-reports${employeeId ? `?employeeId=${employeeId}` : ""}`),
  getExpenseReport: (id: string) => request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${id}`),
  createExpenseReport: (body: { employeeId: string; weekStart: string; vehicleId?: string | null; serviceOrderId?: string | null; notes?: string | null }) =>
    request<import("./types/finance").ExpenseReport>("/api/v1/finance/expense-reports", { method: "POST", body: JSON.stringify(body) }),
  updateExpenseReport: (id: string, body: { employeeId: string; weekStart: string; vehicleId?: string | null; serviceOrderId?: string | null; notes?: string | null }) =>
    request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  saveExpenseLine: (reportId: string, lineId: string | null, body: import("./types/finance").ExpenseLineInput) =>
    request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${reportId}/lines${lineId ? `/${lineId}` : ""}`, { method: lineId ? "PUT" : "POST", body: JSON.stringify(body) }),
  deleteExpenseLine: (reportId: string, lineId: string) =>
    request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${reportId}/lines/${lineId}`, { method: "DELETE" }),
  listExpensePurchaseCandidates: (supplierTaxId?: string | null, search?: string) =>
    request<{ id: string; supplierName: string; supplierDocument: string; formattedNumber: string; total: number; invoiceType: string }[]>(
      `/api/v1/finance/expense-reports/purchase-candidates?supplierTaxId=${encodeURIComponent(supplierTaxId ?? "")}&search=${encodeURIComponent(search ?? "")}`),
  approveExpenseReport: (id: string, usdRate: number | null) =>
    request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${id}/approve`, { method: "POST", body: JSON.stringify({ usdRate }) }),
  reopenExpenseReport: (id: string) => request<import("./types/finance").ExpenseReport>(`/api/v1/finance/expense-reports/${id}/reopen`, { method: "POST" }),
  getReconciliationTray: (accountId: string) =>
    request<import("./types/finance").ReconciliationTray>(`/api/v1/finance/reconciliation/tray?accountId=${accountId}`),
  confirmReconciliationTray: (body: { accountId: string; matches: { importedId: string; systemId: string }[]; matchesMany: { importedId: string; systemIds: string[] }[]; cheques: { importedId: string; chequeId: string }[]; transfers: { importedId: string; otherAccountId: string }[]; classify: string[] }) =>
    request<{ matched: number; cheques: number; transfers: number; classified: number; errors: string[] }>("/api/v1/finance/reconciliation/tray/confirm", { method: "POST", body: JSON.stringify(body) }),
  listChequeLinks: () => request<import("./types").ChequeLinks[]>("/api/v1/finance/echeqs/links"),
  listReceivedCheques: () => request<ReceivedCheque[]>("/api/v1/finance/echeqs"),
  importReceivedCheques: (csvContent: string) => request<{ imported: number; duplicates: number }>("/api/v1/finance/echeqs/import", { method: "POST", body: JSON.stringify({ csvContent }) }),
  importIssuedCheques: (csvContent: string) => request<{ imported: number; duplicates: number }>("/api/v1/finance/echeqs/import-issued", { method: "POST", body: JSON.stringify({ csvContent }) }),
  createReceivedCheque: (body: object) => request<import("./types/finance").ReceivedCheque>("/api/v1/finance/echeqs", { method: "POST", body: JSON.stringify(body) }),
  listCollectionReceipts: () => request<{ id: string; customerId?: string; accountId?: string; invoiceId?: string; receiptNumber: string; amount: number; currency: string; receiptDateUtc: string; description: string; status: string; voidReason?: string | null; voidedAtUtc?: string | null; linesCount?: number; invoicesCount?: number; invoicesSummary?: string; imputations?: Array<{ id: string; invoiceId: string; amount: number; amountUsd?: number | null; invoiceExchangeRate?: number | null; paymentExchangeRate?: number | null; exchangeDifferenceArs?: number | null }> }[]>("/api/v1/finance/collections"),
  getCollectionReceipt: (id: string) => request<CollectionReceiptDetail>(`/api/v1/finance/collections/${id}`),
  createCollectionReceipt: (body: {
    accountId?: string;
    customerId?: string;
    invoiceId?: string;
    movementId?: string;
    chequeId?: string;
    amount: number;
    currency: string;
    invoiceAmount?: number;
    invoiceCurrency?: string;
    invoiceExchangeRate?: number;
    paymentExchangeRate?: number;
    suggestedAdjustmentArs?: number;
    suggestedAdjustmentType?: string;
    receiptDateUtc: string;
    description: string;
    lines?: CollectionReceiptLineWrite[];
    imputations?: CollectionReceiptImputationWrite[];
  }) => request<{ id: string; receiptNumber: string; status: string }>("/api/v1/finance/collections", { method: "POST", body: JSON.stringify(body) }),
  listPaymentOrders: () => request<import("./types").PaymentOrder[]>("/api/v1/finance/payments"),
  getPaymentOrder: (id: string) => request<import("./types").PaymentOrder>(`/api/v1/finance/payments/${id}`),
  createPaymentOrder: (body: import("./types").PaymentOrderWriteRequest) => request<{ id: string; orderNumber: string; status: string }>("/api/v1/finance/payments", { method: "POST", body: JSON.stringify(body) }),
  voidCollectionReceipt: (id: string, reason: string) => request(`/api/v1/finance/collections/${id}/void`, { method: "POST", body: JSON.stringify({ reason }) }),
  voidPaymentOrder: (id: string, reason: string) => request(`/api/v1/finance/payments/${id}/void`, { method: "POST", body: JSON.stringify({ reason }) }),
  bulkClassifyFinanceMovements: (movementIds: string[]) => request<{ confirmed: number }>("/api/v1/finance/movements/classification/bulk", { method: "POST", body: JSON.stringify({ movementIds, confirm: true }) }),
  createFinanceRuleFromMovement: (movementId: string, body: object) => request(`/api/v1/finance/movements/${movementId}/create-rule`, { method: "POST", body: JSON.stringify(body) }),
  financeCashCount: (accountId: string, body: { countedAmount: number; countDateUtc: string; note?: string }) => request(`/api/v1/finance/accounts/${accountId}/cash-count`, { method: "POST", body: JSON.stringify(body) }),
  financeTransfer: (body: { fromAccountId: string; toAccountId: string; amount: number; currency: string; operationDateUtc: string; description: string }) => request("/api/v1/finance/transfers", { method: "POST", body: JSON.stringify(body) }),
  depositCheque: (id: string, body: { bankAccountId: string; depositDateUtc: string }) => request(`/api/v1/finance/echeqs/${id}/deposit`, { method: "POST", body: JSON.stringify(body) }),
  undoChequeDeposit: (id: string) => request(`/api/v1/finance/echeqs/${id}/undo-deposit`, { method: "POST" }),
  getAdvances: (partyId: string) => request<import("./types").PartyAdvances>(`/api/v1/finance/advances/${partyId}`),
  applyAdvance: (side: "payments" | "collections", id: string, body: { items: { invoiceId: string; amount: number }[]; exchangeRate?: number }) =>
    request<void>(`/api/v1/finance/advances/${side}/${id}/apply`, { method: "POST", body: JSON.stringify(body) }),
  removeAppliedAdvance: (side: "payments" | "collections", imputationId: string, reason: string) =>
    request<void>(`/api/v1/finance/advances/${side}/applied/${imputationId}/remove`, { method: "POST", body: JSON.stringify({ reason }) }),
  linkDifferenceNote: (imputationId: string, noteId: string) => request(`/api/v1/finance/exchange-differences/payments/${imputationId}/note`, { method: "POST", body: JSON.stringify({ noteId }) }),
  closeDifference: (side: "payments" | "collections", imputationId: string, reason: string) => request(`/api/v1/finance/exchange-differences/${side}/${imputationId}/close`, { method: "POST", body: JSON.stringify({ reason }) }),
  reopenDifference: (side: "payments" | "collections", imputationId: string) => request(`/api/v1/finance/exchange-differences/${side}/${imputationId}/reopen`, { method: "POST" }),
  rejectCheque: (id: string, body: { rejectDateUtc: string; fees?: number; note?: string }) => request(`/api/v1/finance/echeqs/${id}/reject`, { method: "POST", body: JSON.stringify(body) }),
  assignChequeCustomer: (id: string, customerId: string | null) => request(`/api/v1/finance/echeqs/${id}/customer`, { method: "POST", body: JSON.stringify({ customerId }) }),
  assignChequeSupplier: (id: string, supplierId: string | null) => request(`/api/v1/finance/echeqs/${id}/supplier`, { method: "POST", body: JSON.stringify({ supplierId }) }),
  cancelCheque: (id: string, reason: string) => request(`/api/v1/finance/echeqs/${id}/cancel`, { method: "POST", body: JSON.stringify({ reason }) }),
  listCustomers: (search = "", role = "customer") =>
    request<Paged<CustomerSummary>>(`/api/v1/crm/customers?page=1&pageSize=50&search=${encodeURIComponent(search)}${role ? `&role=${encodeURIComponent(role)}` : ""}`),
  listAllCustomers: (role = "customer", search = ""): Promise<CustomerSummary[]> => requestAllDirectory(role, search),
  getCustomer: (id: string) => request<CustomerDetail>(`/api/v1/crm/customers/${id}`),
  createCustomer: (body: CustomerWrite) =>
    request<CustomerDetail>("/api/v1/crm/customers", { method: "POST", body: JSON.stringify(body) }),
  updateCustomer: (id: string, body: CustomerWrite) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  markCustomerReviewed: (id: string) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/mark-reviewed`, { method: "POST" }),
  updateCustomerBcra: (id: string, body: { creditRating?: string; worstSituation?: number; totalDebt?: number; rejectedChequesCount?: number; recommendation?: string }) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/bcra-sync`, { method: "POST", body: JSON.stringify(body) }),
  addLocation: (id: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/locations`, { method: "POST", body: JSON.stringify(body) }),
  updateLocation: (id: string, locationId: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/locations/${locationId}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteLocation: (id: string, locationId: string) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/locations/${locationId}`, { method: "DELETE" }),
  addContact: (id: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/contacts`, { method: "POST", body: JSON.stringify(body) }),
  updateContact: (id: string, contactId: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/contacts/${contactId}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteContact: (id: string, contactId: string) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/contacts/${contactId}`, { method: "DELETE" }),
  consultArcaCuit: (cuit: string) =>
    request<import("./types").ArcaCuitResult>(`/api/v1/crm/customers/consult-cuit/${encodeURIComponent(cuit)}`),
  consultArca: (cuit: string) =>
    request<import("./types").ArcaCuitResult>(`/api/v1/crm/customers/consult-cuit/${encodeURIComponent(cuit)}`),
  addEquipment: (id: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/equipments`, { method: "POST", body: JSON.stringify(body) }),
  updateEquipment: (id: string, equipmentId: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/equipments/${equipmentId}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteEquipment: (id: string, equipmentId: string) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/equipments/${equipmentId}`, { method: "DELETE" }),
  upsertRate: (id: string, body: object) =>
    request<CustomerDetail>(`/api/v1/crm/customers/${id}/fiscal-rates`, { method: "PUT", body: JSON.stringify(body) }),
  timeline: (id: string) => request<Activity[]>(`/api/v1/crm/customers/${id}/timeline`),
  opportunityTimeline: (id: string) => request<Activity[]>(`/api/v1/crm/opportunities/${id}/timeline`),
  opportunitySalesChain: (id: string) =>
    request<{
      quotes: Array<{ id: string; number: string; revision: number; status: string; total?: number | null; currency: string; createdAtUtc: string }>;
      orders: Array<{ id: string; number: string; status: string; quoteNumber?: string | null; total?: number | null; currency: string; createdAtUtc: string }>;
      invoices: Array<{ id: string; number: string; invoiceType: string; status: string; total?: number | null; currency: string; issueDate: string }>;
    }>(`/api/v1/crm/opportunities/${id}/sales-chain`),
  syncOpportunitiesWithSales: () =>
    request<{ ordersSynced: number; quotesSynced: number }>("/api/v1/crm/opportunities/sync-with-sales", { method: "POST" }),
  opportunities: (id: string) => request<Opportunity[]>(`/api/v1/crm/customers/${id}/opportunities`),
  logActivity: (body: object) =>
    request<Activity>("/api/v1/crm/activities", { method: "POST", body: JSON.stringify(body) }),
  listFollowUps: () => request<Activity[]>("/api/v1/crm/activities/follow-ups").catch(() => []),
  listLeads: () => request<Lead[]>("/api/v1/crm/leads"),
  captureLead: (body: object) =>
    request<Lead>("/api/v1/crm/leads", { method: "POST", body: JSON.stringify(body) }),
  convertLead: (id: string, body: CustomerWrite, createOpportunity = true) =>
    request<CustomerDetail>(`/api/v1/crm/leads/${id}/convert?createOpportunity=${createOpportunity}`,
      { method: "POST", body: JSON.stringify(body) }),
  archiveLead: (id: string) =>
    request<Lead>(`/api/v1/crm/leads/${id}/archive`, { method: "POST" }),
  previewCustomerMerge: (keepId: string, removeId: string) =>
    request<import("./types").CustomerMergePreview>(`/api/v1/crm/customer-merge/preview?keepId=${keepId}&removeId=${removeId}`),
  mergeCustomers: (keepId: string, removeId: string) =>
    request<void>("/api/v1/crm/customer-merge", { method: "POST", body: JSON.stringify({ keepId, removeId }) }),
  listPurchaseProductsToReview: () =>
    request<{ id: string; code: string; name: string; invoices: number }[]>("/api/v1/purchases/products-to-review"),
  getDirectoryArcaProgress: () => request<any>("/api/v1/crm/directory-arca"),
  startDirectoryArca: () => request<any>("/api/v1/crm/directory-arca", { method: "POST" }),
  getCrmReview: () => request<{ lastRunAtUtc?: string | null; items: import("./types").CrmReviewItem[] }>("/api/v1/crm/review"),
  runCrmReview: () => request<{ found: number }>("/api/v1/crm/review/run", { method: "POST" }),
  crmReviewAction: (id: string, action: "approve" | "dismiss" | "undo") =>
    request<void>(`/api/v1/crm/review/${id}/${action}`, { method: "POST" }),
  listOpportunities: () => request<Opportunity[]>("/api/v1/crm/opportunities"),
  getKanbanBoard: (ownerName?: string) =>
    request<Record<string, Opportunity[]>>(`/api/v1/crm/opportunities/kanban${ownerName ? `?ownerName=${encodeURIComponent(ownerName)}` : ""}`),
  openOpportunity: (body: object) =>
    request<Opportunity>("/api/v1/crm/opportunities", { method: "POST", body: JSON.stringify(body) }),
  attachCustomerToOpportunity: (id: string, customerId: string) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/attach-customer`, {
      method: "POST",
      body: JSON.stringify({ customerId })
    }),
  updateOpportunity: (id: string, body: {
    title: string;
    amount?: number | null;
    currency?: string | null;
    ownerName?: string | null;
    ownerId?: string | null;
    priority?: string;
    expectedCloseDate?: string | null;
  }) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),
  moveStage: (id: string, stage: string) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/move`, {
      method: "POST",
      body: JSON.stringify({ stage })
    }),
  moveOpportunity: (
    id: string,
    stage: string,
    reason?: string,
    activity?: { description?: string; nextFollowUpOn?: string | null }
  ) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/move`, {
      method: "POST",
      body: JSON.stringify({
        stage,
        lostReason: reason,
        activityDescription: activity?.description,
        nextFollowUpOn: activity?.nextFollowUpOn
      })
    }),
  classifyOpportunity: (id: string, body: object) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/classify`, {
      method: "POST",
      body: JSON.stringify(body)
    }),
  createQuoteFromOpportunity: (id: string) =>
    request<Quote>(`/api/v1/sales/quotes/from-opportunity/${id}`, { method: "POST" }),
  markWon: (id: string) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/move`, {
      method: "POST",
      body: JSON.stringify({ stage: "Won" })
    }),
  markLost: (id: string, reason?: string) =>
    request<Opportunity>(`/api/v1/crm/opportunities/${id}/move`, {
      method: "POST",
      body: JSON.stringify({ stage: "Lost", lostReason: reason })
    }),
  /** Completa la foto de los productos que la tienen (el listado viene sin fotos para no pesar MB). */
  withProductImages: async (products: Product[]): Promise<Product[]> => {
    const ids = products.filter((p) => p.hasImage && !p.imagePath).map((p) => p.id);
    if (ids.length === 0) return products;
    const chunks = Array.from({ length: Math.ceil(ids.length / 100) }, (_, i) => ids.slice(i * 100, i * 100 + 100));
    const maps = await Promise.all(chunks.map((c) => request<Record<string, string>>(`/api/v1/sales/products/images?ids=${c.join(",")}`)));
    const images: Record<string, string> = Object.assign({}, ...maps);
    return products.map((p) => (images[p.id] ? { ...p, imagePath: images[p.id] } : p));
  },
  listProducts: (search = "", productType = "", categoryId = "", onlyActive = true) => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (productType) params.append("type", productType);
    if (categoryId) params.append("categoryId", categoryId);
    if (!onlyActive) params.append("onlyActive", "false");
    const queryString = params.toString();
    return request<Product[]>(`/api/v1/sales/products${queryString ? `?${queryString}` : ""}`);
  },
  listProductionBoms: (productId?: string) => request<import("./types").ProductionBom[]>(`/api/v1/sales/production/boms${productId ? `?productId=${productId}` : ""}`),
  createProductionBom: (body: object) => request<import("./types").ProductionBom>("/api/v1/sales/production/boms", { method: "POST", body: JSON.stringify(body) }),
  updateProductionBom: (id: string, body: object) => request<import("./types").ProductionBom>(`/api/v1/sales/production/boms/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listProductionWorkCenters: () => request<import("./types").ProductionWorkCenter[]>("/api/v1/sales/production/work-centers"),
  createProductionWorkCenter: (body: object) => request<import("./types").ProductionWorkCenter>("/api/v1/sales/production/work-centers", { method: "POST", body: JSON.stringify(body) }),
  listProductionRoutes: (productId?: string) => request<import("./types").ProductionRoute[]>(`/api/v1/sales/production/routes${productId ? `?productId=${productId}` : ""}`),
  createProductionRoute: (body: object) => request<import("./types").ProductionRoute>("/api/v1/sales/production/routes", { method: "POST", body: JSON.stringify(body) }),
  updateProductionRoute: (id: string, body: object) => request<import("./types").ProductionRoute>(`/api/v1/sales/production/routes/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listProductionOrders: () => request<import("./types").ProductionOrder[]>("/api/v1/sales/production/orders"),
  createProductionOrder: (body: object) => request<import("./types").ProductionOrder>("/api/v1/sales/production/orders", { method: "POST", body: JSON.stringify(body) }),
  updateProductionOrderStatus: (id: string, status: import("./types").ProductionOrderStatus) => request<import("./types").ProductionOrder>(`/api/v1/sales/production/orders/${id}/status`, { method: "PATCH", body: JSON.stringify({ status }) }),
  listProductionExecutions: (id: string) => request<import("./types").ProductionExecutionEntry[]>(`/api/v1/sales/production/orders/${id}/executions`),
  createProductionExecution: (id: string, body: object) => request<import("./types").ProductionExecutionEntry>(`/api/v1/sales/production/orders/${id}/executions`, { method: "POST", body: JSON.stringify(body) }),
  listProductionVariants: (productId?: string) => request<import("./types").ProductionVariant[]>(`/api/v1/sales/production/variants${productId ? `?productId=${productId}` : ""}`),
  createProductionVariant: (body: object) => request<import("./types").ProductionVariant>("/api/v1/sales/production/variants", { method: "POST", body: JSON.stringify(body) }),
  getProductionCost: (productId: string, usdRate?: number) => request<{ productId: string; bomId: string; version: string; outputQuantity: number; materialCost: number; costPerOutputUnit: number; lines: Array<{ productId: string; quantity: number; scrapPercent: number; unitCost: number; extendedCost: number; costSource: "LastPurchase" | "ProductCost" | "Missing" }> }>(`/api/v1/sales/production/costs/${productId}${usdRate ? `?usdRate=${usdRate}` : ""}`),
  getProduct: (id: string) => request<Product>(`/api/v1/sales/products/${id}`),
  createProduct: (body: object) =>
    request<Product>("/api/v1/sales/products", { method: "POST", body: JSON.stringify(body) }),
  /** Baja la foto de un enlace (la columna "Imagen" de la importación) a través del servidor. */
  fetchProductImage: (url: string) => requestBlob("/api/v1/sales/products/image-from-url", { url }),
  setProductImage: (id: string, imagePath: string | null) =>
    request<void>(`/api/v1/sales/products/${id}/image`, { method: "PUT", body: JSON.stringify({ imagePath }) }),
  updateProduct: (id: string, body: object) =>
    request<Product>(`/api/v1/sales/products/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteProduct: (id: string) =>
    request<void>(`/api/v1/sales/products/${id}`, { method: "DELETE" }),
  listCategories: () => request<ProductCategory[]>("/api/v1/sales/categories").catch(() => []),
  createCategory: (body: object) =>
    request<ProductCategory>("/api/v1/sales/categories", { method: "POST", body: JSON.stringify(body) }),
  getExchangeRates: () => request<Omit<ExchangeRates, "usdBilleteSell" | "usdDivisaSell">>("/api/v1/sales/quotes/exchange-rates")
    .then((rates) => ({
      ...rates,
      usdBilleteSell: rates.usdBillete.venta,
      usdDivisaSell: rates.usdDivisa.venta
    })),
  listQuotes: (search = "") =>
    request<Quote[]>(`/api/v1/sales/quotes?search=${encodeURIComponent(search)}`),
  listHistoricalQuotes: () => request<HistoricalQuote[]>("/api/v1/sales/quotes/historical"),
  getHistoricalQuote: (id: string) => request<HistoricalQuoteDetail>(`/api/v1/sales/quotes/historical/${id}`),
  getQuote: (id: string) => request<Quote>(`/api/v1/sales/quotes/${id}`),
  listQuoteRevisions: (id: string) => request<QuoteRevisionSummary[]>(`/api/v1/sales/quotes/${id}/revisions`),
  getQuoteRevision: (id: string, revision: number) => request<Quote>(`/api/v1/sales/quotes/${id}/revisions/${revision}`),
  createQuote: (body: QuoteWrite) =>
    request<Quote>("/api/v1/sales/quotes", { method: "POST", body: JSON.stringify(body) }),
  updateQuote: (id: string, body: QuoteWrite) =>
    request<Quote>(`/api/v1/sales/quotes/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  acceptQuote: (id: string) =>
    request<Quote>(`/api/v1/sales/quotes/${id}/accept`, { method: "POST" }),
  sendQuote: (id: string) =>
    request<Quote>(`/api/v1/sales/quotes/${id}/send`, { method: "POST" }),
  rejectQuote: (id: string) =>
    request<Quote>(`/api/v1/sales/quotes/${id}/reject`, { method: "POST" }),
  cancelQuote: (id: string) =>
    request<Quote>(`/api/v1/sales/quotes/${id}/cancel`, { method: "POST" }),
  deleteQuote: (id: string, reason: string) => remove<void>(`/api/v1/sales/quotes/${id}`, reason),

  // Orders Methods (Pedidos de Venta)
  listOrders: (search = "", status = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    const queryString = params.toString();
    return request<Order[]>(`/api/v1/sales/orders${queryString ? `?${queryString}` : ""}`);
  },
  getOrder: (id: string) => request<Order>(`/api/v1/sales/orders/${id}`),
  createOrder: (body: OrderWrite) =>
    request<Order>("/api/v1/sales/orders", { method: "POST", body: JSON.stringify(body) }),
  createOrderFromQuote: (
    quoteId: string,
    includeOptionalLineIds: string[] = [],
    selectedLineIds?: string[],
    customerPurchaseOrder?: string,
    keepOptionalLines = true
  ) =>
    request<Order>(`/api/v1/sales/orders/from-quote/${quoteId}`, {
      method: "POST",
      body: JSON.stringify({
        includeOptionalLineIds,
        selectedLineIds: selectedLineIds && selectedLineIds.length > 0 ? selectedLineIds : undefined,
        customerPurchaseOrder: customerPurchaseOrder?.trim() || undefined,
        keepOptionalLines
      })
    }),
  updateOrder: (id: string, body: OrderWrite) =>
    request<Order>(`/api/v1/sales/orders/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  updateOrderStatus: (id: string, status: OrderStatus) =>
    request<Order>(`/api/v1/sales/orders/${id}/status`, { method: "PUT", body: JSON.stringify({ status }) }),

  pipelineReport: (params?: { ownerName?: string; fromUtc?: string; toUtc?: string }) =>
    request<PipelineReport>(`/api/v1/crm/reports/pipeline${params?.ownerName ? `?ownerName=${encodeURIComponent(params.ownerName)}` : ""}`),

  getCommunicationSettings: () => request<{ unattendedAfterHours: number }>("/api/v1/communications/settings"),
  saveCommunicationSettings: (unattendedAfterHours: number) =>
    request<{ unattendedAfterHours: number }>("/api/v1/communications/settings", { method: "PUT", body: JSON.stringify({ unattendedAfterHours }) }),
  getAiSettings: () => request<import("./types").AiSettings>("/api/v1/communications/ai/settings"),
  saveAiSettings: (body: { apiKey: string | null; monthlyBudgetUsd: number; mailReadingEnabled: boolean; autoOpportunities: boolean; webCuitLookupEnabled?: boolean; supervisorEnabled: boolean; businessDescription: string }) =>
    request<void>("/api/v1/communications/ai/settings", { method: "PUT", body: JSON.stringify(body) }),
  testAiSettings: () => request<{ ok: boolean; detail: string }>("/api/v1/communications/ai/settings/test", { method: "POST" }),
  runAiSupervisorNow: () => request<{ ok: boolean; count?: number; detail: string }>("/api/v1/communications/ai/settings/supervisor-run-now", { method: "POST" }),
  getCommercialCheck: (conversationId: string) =>
    request<import("./types").CommercialCircuitReport>(`/api/v1/communications/conversations/${conversationId}/commercial-check`),
  generateAiReplyDraft: (conversationId: string, focus?: "missing_info") =>
    request<import("./types").AiDraftResult>(
      `/api/v1/communications/conversations/${conversationId}/ai-draft${focus ? `?focus=${encodeURIComponent(focus)}` : ""}`,
      { method: "POST" }
    ),
  reanalyzeConversationWithAi: (conversationId: string) =>
    request<{ ok: boolean; trace?: string | null; error?: string | null; customerId?: string | null; opportunityId?: string | null }>(
      `/api/v1/communications/conversations/${conversationId}/ai-reanalyze`,
      { method: "POST" }
    ),
  generateCollectionReminderDraft: (customerId: string) =>
    request<import("./types").CollectionReminderDraftResult>(
      `/api/v1/finance/collection-reminder/${customerId}`,
      { method: "POST" }
    ),
  /** Las casillas que el usuario ve; con all, todas para configurarlas (solo quien administra la empresa). */
  listMailAccounts: (all = false) => request<import("./types").MailAccount[]>(`/api/v1/communications/accounts${all ? "?all=true" : ""}`),
  mailAccountsForDocument: (type: string) =>
    request<{ suggestedId?: string | null; accounts: import("./types").SendingAccount[] }>(`/api/v1/communications/accounts/for-document/${type}`),
  listDocumentSenders: () => request<import("./types").DocumentSender[]>("/api/v1/communications/accounts/document-senders"),
  saveDocumentSenders: (body: { documentType: string; mailAccountId: string | null }[]) =>
    request<void>("/api/v1/communications/accounts/document-senders", { method: "PUT", body: JSON.stringify(body) }),
  listEmailDeliveries: (entityType: string, entityId: string) =>
    request<import("./types").EmailDelivery[]>(`/api/v1/communications/messages/deliveries?${new URLSearchParams({ entityType, entityId })}`),
  saveMailAccount: (body: object) => request<{ id: string }>("/api/v1/communications/accounts", { method: "POST", body: JSON.stringify(body) }),
  testMailAccount: (id: string) => request<{ connected: boolean }>(`/api/v1/communications/accounts/${id}/test`, { method: "POST" }),
  syncMailAccount: (id: string) => request<{ received: number }>(`/api/v1/communications/accounts/${id}/sync`, { method: "POST" }),
  setMailAutoSync: (id: string, enabled: boolean) =>
    request<{ id: string; autoSyncEnabled: boolean }>(`/api/v1/communications/accounts/${id}/auto-sync`, { method: "PUT", body: JSON.stringify({ enabled }) }),
  listMailOAuthProviders: () => request<import("./types").MailOAuthProvider[]>("/api/v1/communications/accounts/oauth/providers"),
  startMailOAuth: (id: string, provider?: string, returnPath = "/configuracion/comunicaciones") => {
    const p = new URLSearchParams({ returnPath });
    if (provider) p.set("provider", provider);
    return request<{ authorizationUrl: string; provider: string }>(`/api/v1/communications/accounts/${id}/oauth/start?${p}`);
  },
  disconnectMailOAuth: (id: string) =>
    request<{ id: string; oauthConnected: boolean }>(`/api/v1/communications/accounts/${id}/oauth/disconnect`, { method: "POST" }),
  listConversations: (opts?: { channel?: string; folder?: string; search?: string; customerId?: string; assignedTo?: string; status?: string; opportunityId?: string; mailAccountId?: string }) => {
    const p = new URLSearchParams();
    if (opts?.channel && opts.channel !== "all") p.set("channel", opts.channel);
    if (opts?.folder && opts.folder !== "All") p.set("folder", opts.folder);
    if (opts?.search) p.set("search", opts.search);
    if (opts?.customerId) p.set("customerId", opts.customerId);
    if (opts?.assignedTo) p.set("assignedTo", opts.assignedTo);
    if (opts?.status) p.set("status", opts.status);
    if (opts?.opportunityId) p.set("opportunityId", opts.opportunityId);
    if (opts?.mailAccountId) p.set("mailAccountId", opts.mailAccountId);
    return request<import("./types").Conversation[]>(`/api/v1/communications/conversations${p.size ? `?${p}` : ""}`);
  },
  getConversationMessages: (id: string) => request<import("./types").EmailMessage[]>(`/api/v1/communications/conversations/${id}/messages`),
  getConversationNotes: (id: string) => request<import("./types").ConversationNote[]>(`/api/v1/communications/conversations/${id}/notes`),
  addConversationNote: (id: string, body: string) => request<import("./types").ConversationNote>(`/api/v1/communications/conversations/${id}/notes`, { method: "POST", body: JSON.stringify({ body }) }),
  getConversationTags: (id: string) => request<import("./types").ConversationTag[]>(`/api/v1/communications/conversations/${id}/tags`),
  addConversationTag: (id: string, name: string) => request<import("./types").ConversationTag>(`/api/v1/communications/conversations/${id}/tags`, { method: "POST", body: JSON.stringify({ name }) }),
  deleteConversationTag: (id: string, tagId: string) => request<void>(`/api/v1/communications/conversations/${id}/tags/${tagId}`, { method: "DELETE" }),
  getConversationActivities: (id: string) => request<import("./types").ConversationActivity[]>(`/api/v1/communications/conversations/${id}/activities`),
  linkConversation: (id: string, body: { leadId?: string; customerId?: string; quoteId?: string; orderId?: string; invoiceId?: string; opportunityId?: string }) =>
    request<{ success: boolean; relatedLeadId?: string; relatedCustomerId?: string }>(`/api/v1/communications/conversations/${id}/link`, { method: "POST", body: JSON.stringify(body) }),
  assignConversation: (id: string, userId?: string) =>
    request<{ success: boolean }>(`/api/v1/communications/conversations/${id}/assign`, { method: "POST", body: JSON.stringify({ userId: userId || null }) }),
  setConversationStatus: (id: string, status: string) =>
    request<{ success: boolean }>(`/api/v1/communications/conversations/${id}/status`, { method: "POST", body: JSON.stringify({ status }) }),
  /** Saca la conversación de la bandeja (no del teléfono) y borra su contenido. */
  discardConversation: (id: string, ignoreContact: boolean) =>
    request<{ success: boolean; discardedMessages: number }>(`/api/v1/communications/conversations/${id}/discard`, { method: "POST", body: JSON.stringify({ ignoreContact }) }),
  dismissConversationSuggestion: (id: string) =>
    request<{ success: boolean }>(`/api/v1/communications/conversations/${id}/dismiss-suggestion`, { method: "POST" }),
  getSuggestedMatches: (id: string) => request<import("./types").CustomerMatch[]>(`/api/v1/communications/conversations/${id}/suggested-matches`),
  listReplyTemplates: () => request<import("./types").MessageReplyTemplate[]>("/api/v1/communications/templates"),
  saveReplyTemplate: (body: { id?: string; name: string; body: string; channelType?: string }) =>
    request<{ id: string }>("/api/v1/communications/templates", { method: "POST", body: JSON.stringify(body) }),
  deleteReplyTemplate: (id: string) => request<void>(`/api/v1/communications/templates/${id}`, { method: "DELETE" }),
  getCommunicationsNotificationSummary: () =>
    sharedRequest<{
      unreadTotal: number;
      needsResponseCount: number;
      recent: Array<{
        id: string;
        participantName: string;
        participantId: string;
        channelType: string;
        lastMessagePreview?: string | null;
        unreadCount: number;
        lastMessageAtUtc: string;
        needsResponse: boolean;
      }>;
    }>("/api/v1/communications/notifications/summary", 20_000),
  uploadCommunicationMedia: async (file: File) => {
    const form = new FormData();
    form.append("file", file);
    const tenantId = localStorage.getItem("tenantId") || "";
    const res = await fetch("/api/v1/communications/media/upload", {
      method: "POST",
      headers: { "X-Tenant-Id": tenantId },
      body: form
    });
    if (!res.ok) throw new Error("Error al subir archivo");
    return res.json() as Promise<{ mediaId: string; publicUrl: string }>;
  },
  downloadMessageAttachment: (messageId: string, attachmentId: string) =>
    requestBlob(`/api/v1/communications/messages/${messageId}/attachments/${attachmentId}/download`),
  deleteConversation: (id: string, reason: string) => remove<void>(`/api/v1/communications/conversations/${id}`, reason),
  markConversationRead: (id: string) => request<{ success: boolean }>(`/api/v1/communications/conversations/${id}/mark-read`, { method: "POST" }),
  deleteEmail: (id: string, reason: string) => remove<void>(`/api/v1/communications/messages/${id}`, reason),
  sendEmail: (accountId: string, body: object) => request<{id:string;messageId:string}>(`/api/v1/communications/accounts/${accountId}/send`, { method:"POST", body:JSON.stringify(body) }),

  // Meta (Instagram & Facebook) Methods
  getMetaStatus: () =>
    request<{
      facebook: { isConnected: boolean; pageId?: string; pageName?: string; verifyToken: string; connectedAtUtc?: string; lastSyncAtUtc?: string; lastError?: string };
      instagram: { isConnected: boolean; pageId?: string; pageName?: string; instagramAccountId?: string; instagramUsername?: string; verifyToken: string; connectedAtUtc?: string; lastSyncAtUtc?: string; lastError?: string };
    }>("/api/v1/communications/meta/status"),
  configureMeta: (body: { channelType: "facebook" | "instagram"; pageAccessToken: string }) =>
    request<{ success: boolean; pageId?: string; pageName?: string; instagramAccountId?: string; instagramUsername?: string; error?: string }>("/api/v1/communications/meta/config", {
      method: "POST",
      body: JSON.stringify(body)
    }),
  disconnectMeta: (channelType: "facebook" | "instagram") =>
    request<{ success: boolean }>("/api/v1/communications/meta/disconnect", { method: "POST", body: JSON.stringify({ channelType }) }),
  syncMetaMessages: () => request<{ synced: number; channels?: Array<{ channel: string; synced: number; error?: string | null }> }>("/api/v1/communications/meta/sync", { method: "POST" }),
  sendMetaMessage: (body: { channelType: "facebook" | "instagram"; recipientId: string; message: string; mediaUrl?: string; mediaType?: string; relatedEntityType?: string; relatedEntityId?: string }) =>
    request<{ success: boolean; messageId?: string; error?: string }>("/api/v1/communications/meta/send", { method: "POST", body: JSON.stringify(body) }),

  // Company Settings & Users Methods
  getCompanySettings: () => request<import("./types").CompanySettings>("/api/v1/company/settings"),
  /** Plantillas de documentos de la empresa; null si nunca se guardaron en el servidor. */
  getDocumentTemplates: () => request<Record<string, unknown> | null>("/api/v1/company/document-templates"),
  saveDocumentTemplates: (body: unknown) =>
    request<Record<string, unknown>>("/api/v1/company/document-templates", { method: "PUT", body: JSON.stringify(body) }),
  updateCompanySettings: (body: import("./types").CompanySettings) =>
    request<import("./types").CompanySettings>("/api/v1/company/settings", { method: "PUT", body: JSON.stringify(body) }),
  uploadArcaCertificate: (body: { certificateCrt?: string; certificateKey?: string; environment: string; signerCuit: string }) =>
    request<import("./types").CompanySettings>("/api/v1/company/settings/arca-certificate", { method: "POST", body: JSON.stringify(body) }),
  generateArcaCsr: (body: { signerCuit: string; environment: string; organizationName?: string; commonName?: string }) =>
    request<{
      csrPem: string;
      privateKeyPem: string;
      csrFileName: string;
      privateKeyFileName: string;
      settings: import("./types").CompanySettings;
    }>("/api/v1/company/settings/arca-csr", { method: "POST", body: JSON.stringify(body) }),
  listArcaSalesPoints: () =>
    request<{ suggested: number | null; configured?: number | null; points: Array<{ number: number; emissionType: string; blocked: boolean }> }>(
      "/api/v1/company/settings/arca-sales-points"
    ),
  getArcaLastAuthorized: (pointOfSale: number, invoiceType: "A" | "B" | "C") =>
    request<{ pointOfSale: number; invoiceType: string; lastNumber: number; nextNumber: number; environment: string }>(
      `/api/v1/company/settings/arca-last-authorized?pointOfSale=${pointOfSale}&invoiceType=${invoiceType}`
    ),
  diagnoseArca: () =>
    request<{
      readyForInvoicing: boolean;
      readyForCuitLookup: boolean;
      environment: string;
      signerCuit?: string | null;
      certificateSubject?: string | null;
      certificateThumbprint?: string | null;
      certificateNotBeforeUtc?: string | null;
      certificateNotAfterUtc?: string | null;
      checks: Array<{ code: string; label: string; ok: boolean; detail: string }>;
      summary: string;
    }>("/api/v1/company/settings/arca-diagnostics"),
  listTenantUsers: () => request<import("./types").TenantUser[]>("/api/v1/company/users"),
  listPeople: (search?: string) =>
    request<import("./types").Person[]>(`/api/v1/people${search ? `?search=${encodeURIComponent(search)}` : ""}`),
  getPerson: (id: string) => request<import("./types").Person>(`/api/v1/people/${id}`),
  peopleSuggestions: () => request<import("./types").PeopleSuggestion[]>("/api/v1/people/suggestions"),
  deactivatePersonAccess: (personId: string) => request<void>(`/api/v1/people/${personId}/deactivate-access`, { method: "POST" }),
  mergePeople: (keepId: string, removeId: string) =>
    request<import("./types").Person>("/api/v1/people/merge", { method: "POST", body: JSON.stringify({ keepId, removeId }) }),
  createTenantUser: (body: { fullName: string; username?: string; email?: string; role: string; password?: string; allowedModulesJson?: string; profileId?: string; overrides?: import("./types").PermissionOverrides | null; personId?: string }) =>
    request<import("./types").TenantUser>("/api/v1/company/users", { method: "POST", body: JSON.stringify(body) }),
  updateTenantUser: (id: string, body: { fullName: string; username?: string; email?: string; role: string; isActive: boolean; password?: string; allowedModulesJson?: string; profileId?: string; overrides?: import("./types").PermissionOverrides | null }) =>
    request<import("./types").TenantUser>(`/api/v1/company/users/${id}`, { method: "PUT", body: JSON.stringify({ id, ...body }) }),
  getMyPermissions: () => request<import("../context/PermissionsContext").EffectivePermissions>("/api/v1/auth/permissions"),
  getPermissionCatalog: () => request<{ modules: import("./types").PermissionModule[] }>("/api/v1/company/permissions/catalog"),
  listPermissionProfiles: () => request<import("./types").PermissionProfile[]>("/api/v1/company/permission-profiles"),
  createPermissionProfile: (body: import("./types").PermissionProfileWrite) =>
    request<import("./types").PermissionProfile>("/api/v1/company/permission-profiles", { method: "POST", body: JSON.stringify(body) }),
  updatePermissionProfile: (id: string, body: import("./types").PermissionProfileWrite) =>
    request<import("./types").PermissionProfile>(`/api/v1/company/permission-profiles/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deletePermissionProfile: (id: string) => request<void>(`/api/v1/company/permission-profiles/${id}`, { method: "DELETE" }),
  deleteTenantUser: (id: string) =>
    request<void>(`/api/v1/company/users/${id}`, { method: "DELETE" }),

  // Suppliers Methods (Unified Directory)
  listSuppliers: async (search = ""): Promise<import("./types").Supplier[]> => {
    try {
      // Sin búsqueda se traen todas las páginas: antes la lista se cortaba en 200 proveedores.
      const items = search
        ? (await request<Paged<CustomerSummary>>(`/api/v1/crm/customers?page=1&pageSize=200&search=${encodeURIComponent(search)}&role=supplier`)).items
        : await requestAllDirectory("supplier");
      if (items && items.length > 0) {
        return items.map(s => ({
          id: s.id,
          legalName: s.legalName,
          tradeName: s.tradeName,
          documentType: s.documentType,
          documentNumber: s.documentNumber,
          taxCondition: s.taxCondition,
          email: s.email,
          phone: s.phone,
          createdAtUtc: new Date().toISOString()
        }));
      }
      const all = await request<Paged<CustomerSummary>>(`/api/v1/crm/customers?page=1&pageSize=200&search=${encodeURIComponent(search)}`);
      const supps = (all.items || []).filter(x => x.isSupplier);
      const target = supps.length > 0 ? supps : all.items || [];
      return target.map(s => ({
        id: s.id,
        legalName: s.legalName,
        tradeName: s.tradeName,
        documentType: s.documentType,
        documentNumber: s.documentNumber,
        taxCondition: s.taxCondition,
        email: s.email,
        phone: s.phone,
        createdAtUtc: new Date().toISOString()
      }));
    } catch {
      return [];
    }
  },
  getSupplier: async (id: string): Promise<import("./types").Supplier> => {
    const c = await request<CustomerDetail>(`/api/v1/crm/customers/${id}`);
    return {
      id: c.id,
      legalName: c.legalName,
      tradeName: c.tradeName,
      documentType: c.documentType,
      documentNumber: c.documentNumber,
      taxCondition: c.taxCondition,
      email: c.email,
      phone: c.phone,
      createdAtUtc: new Date().toISOString()
    };
  },
  createSupplier: (body: import("./types").SupplierWrite) =>
    request<import("./types").Supplier>("/api/v1/crm/suppliers", { method: "POST", body: JSON.stringify(body) }),
  updateSupplier: (id: string, body: import("./types").SupplierWrite) =>
    request<import("./types").Supplier>(`/api/v1/crm/suppliers/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteSupplier: (id: string) =>
    request<boolean>(`/api/v1/crm/suppliers/${id}`, { method: "DELETE" }),

  // Inventory & Multi-Warehouse Methods
  listInventory: (search = "", status = "", warehouseId = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    if (warehouseId) params.append("warehouseId", warehouseId);
    const q = params.toString();
    return request<import("./types").StockItem[]>(`/api/v1/sales/inventory${q ? `?${q}` : ""}`);
  },
  adjustStock: (body: {
    productId: string;
    newPhysicalStock: number;
    minimumStock: number;
    warehouseId?: string;
    warehouseName?: string;
    warehouseLocation?: string;
    reason: string;
    reasonNotes?: string;
    operatorName?: string;
    serialNumbers?: string;
    lotNumber?: string;
  }) => request<import("./types").StockItem>("/api/v1/sales/inventory/adjust", { method: "POST", body: JSON.stringify(body) }),

  listWarehouses: () => request<import("./types").Warehouse[]>("/api/v1/sales/inventory/warehouses"),
  createWarehouse: (body: { code: string; name: string; type: string; address?: string; assignedTechnicianName?: string }) =>
    request<import("./types").Warehouse>("/api/v1/sales/inventory/warehouses", { method: "POST", body: JSON.stringify(body) }),
  updateWarehouse: (id: string, body: { code: string; name: string; type: string; address?: string; assignedTechnicianName?: string; isActive: boolean }) =>
    request<import("./types").Warehouse>(`/api/v1/sales/inventory/warehouses/${id}`, { method: "PUT", body: JSON.stringify(body) }),

  listStockTransfers: (status = "") => {
    const q = status ? `?status=${encodeURIComponent(status)}` : "";
    return request<import("./types").StockTransfer[]>(`/api/v1/sales/inventory/transfers${q}`);
  },
  createStockTransfer: (body: {
    originWarehouseId: string;
    destinationWarehouseId: string;
    operatorName?: string;
    notes?: string;
    items: Array<{ productId: string; productCode: string; productName: string; quantity: number; serialNumbers?: string; lotNumber?: string }>;
  }) => request<import("./types").StockTransfer>("/api/v1/sales/inventory/transfers", { method: "POST", body: JSON.stringify(body) }),
  receiveStockTransfer: (id: string, operatorName?: string) =>
    request<import("./types").StockTransfer>(`/api/v1/sales/inventory/transfers/${id}/receive`, { method: "POST", body: JSON.stringify({ operatorName }) }),

  stockAnnualReport: (from: string, to: string, usdRate?: number) =>
    request<import("./types").StockReport>(`/api/v1/sales/inventory/annual-report?from=${from}&to=${to}${usdRate ? `&usdRate=${usdRate}` : ""}`),
  stockTrace: (filter: Record<string, string | number | undefined>) => {
    const q = new URLSearchParams(Object.entries(filter).filter(([, v]) => v !== undefined && v !== "").map(([k, v]) => [k, String(v)]));
    return request<import("./types").StockTraceResult>(`/api/v1/sales/inventory/trace?${q}`);
  },

  generatePurchaseRequestFromStock: (notes?: string) =>
    request<{ purchaseRequestId: string }>("/api/v1/sales/inventory/reorder-to-purchase-request", { method: "POST", body: JSON.stringify({ notes }) }),

  listProductSuppliers: (productId: string) =>
    request<import("./types").ProductSupplier[]>(`/api/v1/sales/inventory/products/${productId}/suppliers`),
  linkProductSupplier: (body: { productId: string; supplierId: string; supplierProductCode?: string; purchasePrice: number; currency: string; leadTimeDays: number; minimumOrderQuantity: number; isPreferred: boolean }) =>
    request<import("./types").ProductSupplier>("/api/v1/sales/inventory/products/suppliers", { method: "POST", body: JSON.stringify(body) }),

  // Remitos Methods
  listRemitos: (search = "", status = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    const q = params.toString();
    return request<import("./types").Remito[]>(`/api/v1/sales/remitos${q ? `?${q}` : ""}`);
  },
  getRemito: (id: string) => request<import("./types").Remito>(`/api/v1/sales/remitos/${id}`),
  stockCheck: (items: { productId?: string; code?: string; quantity: number }[]) =>
    request<import("./types").StockShortage[]>("/api/v1/sales/stock-check", { method: "POST", body: JSON.stringify({ items }) }),
  createRemito: (body: import("./types").RemitoWrite) =>
    request<import("./types").Remito>("/api/v1/sales/remitos", { method: "POST", body: JSON.stringify(body) }),

  cancelRemito: (id: string, reason: string) =>
    request<import("./types").Remito>(`/api/v1/sales/remitos/${id}/cancel`, { method: "POST", body: JSON.stringify({ reason }) }),
  listRemitoReturns: (id: string) =>
    request<import("./types").RemitoReturn[]>("/api/v1/sales/remitos/" + id + "/returns"),
  confirmRemitoReturn: (id: string, body: import("./types").RemitoReturnWrite) =>
    request<import("./types").RemitoReturn>("/api/v1/sales/remitos/" + id + "/returns",
      { method: "POST", body: JSON.stringify(body) }),

  // Invoices & ARCA Methods
  listInvoices: (search = "", status = "", type = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    if (type) params.append("type", type);
    const q = params.toString();
    const list = request<import("./types").Invoice[]>(`/api/v1/sales/invoices${q ? `?${q}` : ""}`);
    // Las anuladas solo se ven en Facturas (que pide "All"): no cuentan en tableros ni cobranzas.
    return status ? list : list.then((all) => all.filter((i) => i.status !== "Cancelled"));
  },
  getInvoice: (id: string) => request<import("./types").Invoice>(`/api/v1/sales/invoices/${id}`),
  createInvoice: (body: import("./types").InvoiceWrite) =>
    request<import("./types").Invoice>("/api/v1/sales/invoices", { method: "POST", body: JSON.stringify(body) }),
  discardInvoice: (id: string, reason: string) =>
    request<import("./types").Invoice>(`/api/v1/sales/invoices/${id}/discard`, { method: "POST", body: JSON.stringify({ reason }) }),
  getInvoiceFiscalStatus: () =>
    request<{ enabled: boolean; attempts: Array<{ invoiceId: string; status: string; voucherNumber: number; rejectionDetail?: string | null }> }>("/api/v1/sales/invoices/fiscal-status"),
  recoverInvoiceArca: (id: string) =>
    request<import("./types").Invoice>(`/api/v1/sales/invoices/${id}/recover-arca`, { method: "POST" }),
  listCurrentAccounts: () => request<any[]>("/api/v1/sales/current-accounts"),
  getCurrentAccount: (entityId: string) => request<{ summary: any; movements: any[] }>(`/api/v1/sales/current-accounts/${entityId}`),
  getFceObligation: (cuit: string, date: string, total: number, rate: number) =>
    request<{ ok: boolean; obligated: boolean; minimumAmount: number; required: boolean; detail: string }>(
      `/api/v1/sales/invoices/fce-obligation?cuit=${encodeURIComponent(cuit)}&date=${encodeURIComponent(date)}&total=${total}&rate=${rate}`),
  getBnaRate: (type: "divisa" | "billete", date?: string) =>
    request<{ type: string; date: string; current: { date: string; buy: number; sell: number } | null; previous: { date: string; buy: number; sell: number } | null }>(
      `/api/v1/sales/quotes/bna?type=${type}${date ? `&date=${encodeURIComponent(date)}` : ""}`),
  getCollectionImputation: (id: string) =>
    request<{ id: string; invoiceId: string; invoiceNumber: string; amountImputed: number; amountUsd?: number | null; invoiceExchangeRate?: number | null; paymentExchangeRate?: number | null; exchangeDifferenceArs?: number | null; receiptNumber: string; receiptDateUtc: string }>(
      `/api/v1/finance/collections/imputations/${id}`),
  getArcaExchangeRate: (date?: string) =>
    request<{ ok: boolean; rate: number; rateDate: string; detail: string; production: boolean }>(
      `/api/v1/sales/invoices/arca-exchange-rate${date ? `?date=${encodeURIComponent(date)}` : ""}`),
  applyArcaExchangeRate: (id: string) =>
    request<import("./types").Invoice>(`/api/v1/sales/invoices/${id}/apply-arca-rate`, { method: "POST" }),
  authorizeInvoiceArca: (id: string) =>
    request<import("./types").Invoice>(`/api/v1/sales/invoices/${id}/authorize-arca`, { method: "POST" }),

  // Purchases Methods
  listPurchaseOrders: (search = "", status = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    const q = params.toString();
    return request<import("./types").PurchaseOrder[]>(`/api/v1/purchases/orders${q ? `?${q}` : ""}`);
  },
  getPurchaseOrder: (id: string) => request<import("./types").PurchaseOrder>(`/api/v1/purchases/orders/${id}`),
  createPurchaseOrder: (body: import("./types").PurchaseOrderWrite) =>
    request<import("./types").PurchaseOrder>("/api/v1/purchases/orders", { method: "POST", body: JSON.stringify(body) }),
  updatePurchaseOrderStatus: (id: string, status: string) =>
    request<import("./types").PurchaseOrder>(`/api/v1/purchases/orders/${id}/status`, { method: "PUT", body: JSON.stringify({ status }) }),

  // Purchase Receptions Methods
  listPurchaseReceptions: (search = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    const q = params.toString();
    return request<import("./types").PurchaseReception[]>(`/api/v1/purchases/receptions${q ? `?${q}` : ""}`);
  },
  getPurchaseReception: (id: string) => request<import("./types").PurchaseReception>(`/api/v1/purchases/receptions/${id}`),
  createPurchaseReception: (body: import("./types").PurchaseReceptionWrite) =>
    request<import("./types").PurchaseReception>("/api/v1/purchases/receptions", { method: "POST", body: JSON.stringify(body) }),
  cancelPurchaseReception: (id: string, reason?: string) =>
    request<import("./types").PurchaseReception>(`/api/v1/purchases/receptions/${id}/cancel`, {
      method: "POST",
      body: JSON.stringify({ reason: reason || null })
    }),

  // Purchase Invoices Methods
  /** Las vigentes; las anuladas solo con status "Cancelled". */
  listPurchaseInvoices: (search = "", status = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status && status.toLowerCase() !== "all") params.append("status", status);
    const q = params.toString();
    return request<import("./types").PurchaseInvoice[]>(`/api/v1/purchases/invoices${q ? `?${q}` : ""}`);
  },
  listPurchaseArcaChecks: () => request<PurchaseArcaCheck[]>("/api/v1/purchases/invoices/arca-checks"),
  checkPurchaseInvoiceInArca: (id: string) => request<PurchaseArcaCheck>(`/api/v1/purchases/invoices/${id}/arca-check`, { method: "POST" }),
  checkPurchaseInvoicesInArca: (from: string, to: string) =>
    request<{ checked: number; approved: number; rejected: number; notCheckable: number; unavailable?: string | null; rows: PurchaseArcaCheck[] }>(
      "/api/v1/purchases/invoices/arca-check", { method: "POST", body: JSON.stringify({ from, to }) }),
  getPurchaseInvoice: (id: string) => request<import("./types").PurchaseInvoice>(`/api/v1/purchases/invoices/${id}`),
  getPurchaseImputationPeriod: (issueDate: string) =>
    request<{ period: string; issueMonthLocked: boolean; lockedMonths: string[] }>(`/api/v1/purchases/invoices/imputation-period?issueDate=${issueDate}`),
  setPurchaseImputationPeriod: (id: string, period: string) =>
    request<{ id: string; imputationPeriod: string }>(`/api/v1/purchases/invoices/${id}/imputation-period`, { method: "PUT", body: JSON.stringify({ period }) }),
  listExpenseCategories: () => request<import("./types").ExpenseCategory[]>("/api/v1/purchases/expense-categories"),
  saveExpenseCategory: (body: { id?: string; code: string; name: string; isActive?: boolean }) =>
    request<import("./types").ExpenseCategory>(
      body.id ? `/api/v1/purchases/expense-categories/${body.id}` : "/api/v1/purchases/expense-categories",
      { method: body.id ? "PUT" : "POST", body: JSON.stringify(body) }),
  categorizePurchaseInvoice: (id: string, lines: { itemId: string; expenseCategoryId: string | null }[]) =>
    request<unknown>(`/api/v1/purchases/invoices/${id}/expense-categories`, { method: "PUT", body: JSON.stringify({ lines }) }),
  createPurchaseInvoice: (body: import("./types").PurchaseInvoiceWrite) =>
    request<import("./types").PurchaseInvoice>("/api/v1/purchases/invoices", { method: "POST", body: JSON.stringify(body) }),
  purchaseInvoicePaymentOrders: (id: string) =>
    request<import("./types").PurchasePaymentOrderRef[]>(`/api/v1/purchases/invoices/${id}/payment-orders`),
  cancelPurchaseInvoice: (id: string, reason: string, voidPaymentOrders = false) =>
    request<import("./types").PurchaseInvoice>(`/api/v1/purchases/invoices/${id}/cancel`, {
      method: "POST",
      body: JSON.stringify({ reason, voidPaymentOrders })
    }),
  unlinkPurchaseReception: (id: string) =>
    request<import("./types").PurchaseReception>(`/api/v1/purchases/receptions/${id}/unlink-invoice`, { method: "POST" }),
  closePurchaseInvoiceReception: (invoiceId: string, closed: boolean, reason?: string) =>
    request<import("./types").PurchaseInvoice>(`/api/v1/purchases/invoices/${invoiceId}/close-reception`, { method: "POST", body: JSON.stringify({ closed, reason }) }),
  linkPurchaseInvoiceReception: (invoiceId: string, receptionId: string) =>
    request<import("./types").PurchaseInvoice>(`/api/v1/purchases/invoices/${invoiceId}/link-reception`, {
      method: "POST",
      body: JSON.stringify({ receptionId })
    }),

  // ARCA Mis Comprobantes Recibidos Methods
  listArcaVouchers: (status = "Pending", search = "") => {
    const params = new URLSearchParams();
    if (status) params.append("status", status);
    if (search) params.append("search", search);
    const q = params.toString();
    return request<import("./types").PurchaseArcaVoucher[]>(`/api/v1/purchases/arca/vouchers${q ? `?${q}` : ""}`);
  },
  importArcaCsv: (csvContent: string) =>
    request<import("./types").ImportArcaCsvResult>("/api/v1/purchases/arca/import", { method: "POST", body: JSON.stringify({ csvContent }) }),
  ignoreArcaVoucher: (id: string) =>
    request<boolean>(`/api/v1/purchases/arca/vouchers/${id}/ignore`, { method: "POST" }),

  // Purchase Requests Methods (Requisiciones Internas)
  listPurchaseRequests: (search = "", status = "") => {
    const params = new URLSearchParams();
    if (search) params.append("search", search);
    if (status) params.append("status", status);
    const q = params.toString();
    return request<import("./types").PurchaseRequest[]>(`/api/v1/purchases/requests${q ? `?${q}` : ""}`);
  },
  getPurchaseRequest: (id: string) => request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${id}`),
  createPurchaseRequest: (body: import("./types").PurchaseRequestWrite) =>
    request<import("./types").PurchaseRequest>("/api/v1/purchases/requests", { method: "POST", body: JSON.stringify(body) }),
  approvePurchaseRequest: (id: string) =>
    request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${id}/approve`, { method: "POST" }),
  rejectPurchaseRequest: (id: string, reason: string) =>
    request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${id}/reject`, { method: "POST", body: JSON.stringify({ reason }) }),
  addPurchaseQuotation: (requestId: string, body: import("./types").PurchaseQuotationWrite) =>
    request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${requestId}/quotations`, { method: "POST", body: JSON.stringify(body) }),
  selectPurchaseQuotation: (requestId: string, quotationId: string) =>
    request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${requestId}/quotations/${quotationId}/select`, { method: "POST" }),
  deletePurchaseQuotation: (requestId: string, quotationId: string) =>
    request<import("./types").PurchaseRequest>(`/api/v1/purchases/requests/${requestId}/quotations/${quotationId}`, { method: "DELETE" }),

  // ==========================================
  // HUMAN RESOURCES (RRHH & LIQUIDACIÃ“N)
  // ==========================================
  getHrDashboardSummary: () =>
    request<import("./types").HrDashboardSummary>("/api/v1/hr/dashboard-summary"),

  listEmployees: (search?: string) => {
    const q = search ? `?search=${encodeURIComponent(search)}` : "";
    return request<import("./types").Employee[]>(`/api/v1/hr/employees${q}`).then((list) => list.map(employeeCodes));
  },
  getEmployee: (id: string) => request<import("./types").Employee>(`/api/v1/hr/employees/${id}`).then(employeeCodes),
  createEmployee: (body: Partial<import("./types").Employee>, personId?: string) =>
    request<import("./types").Employee>(`/api/v1/hr/employees${personId ? `?personId=${encodeURIComponent(personId)}` : ""}`, { method: "POST", body: JSON.stringify(body) }),
  updateEmployee: (id: string, body: Partial<import("./types").Employee>) =>
    request<import("./types").Employee>(`/api/v1/hr/employees/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteEmployee: (id: string) =>
    request<void>(`/api/v1/hr/employees/${id}`, { method: "DELETE" }),

  // Organigrama y Puestos
  listPositions: () =>
    request<import("./types").OrganizationPosition[]>("/api/v1/hr/positions"),
  createPosition: (body: Partial<import("./types").OrganizationPosition>) =>
    request<import("./types").OrganizationPosition>("/api/v1/hr/positions", { method: "POST", body: JSON.stringify(body) }),
  updatePosition: (id: string, body: Partial<import("./types").OrganizationPosition>) =>
    request<import("./types").OrganizationPosition>(`/api/v1/hr/positions/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deletePosition: (id: string) =>
    request<void>(`/api/v1/hr/positions/${id}`, { method: "DELETE" }),

  // Legajo (plan 71, L1): catálogo, requisitos por puesto y por persona, documentos con estado calculado.
  listHrDocumentTypes: () => request<import("./types").HrDocumentType[]>("/api/v1/hr/document-types"),
  saveHrDocumentType: (id: string | null, body: Omit<import("./types").HrDocumentType, "id" | "code" | "sortOrder">) =>
    request<import("./types").HrDocumentType>(`/api/v1/hr/document-types${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", body: JSON.stringify(body) }),
  getPositionRequirements: (positionId: string) => request<string[]>(`/api/v1/hr/positions/${positionId}/requirements`),
  savePositionRequirements: (positionId: string, codes: string[]) =>
    request<string[]>(`/api/v1/hr/positions/${positionId}/requirements`, { method: "PUT", body: JSON.stringify({ codes }) }),
  getDossier: (employeeId: string) => request<import("./types").Dossier>(`/api/v1/hr/employees/${employeeId}/dossier`),
  dossierSummary: () => request<import("./types").DossierSummary[]>("/api/v1/hr/dossier-summary"),
  hrMonthlyControl: (months: number, receipts = false) => request<import("./types").MonthlyControlRow[]>(`/api/v1/hr/monthly-control?months=${months}${receipts ? "&receipts=true" : ""}`),
  listEmployeeDocuments: (employeeId: string) => request<import("./types").DossierDocument[]>(`/api/v1/hr/employees/${employeeId}/documents`),
  addRequirementOverride: (employeeId: string, body: { code: string; mode: "Agregar" | "Eximir"; reason?: string }) =>
    request<import("./types").DossierOverride>(`/api/v1/hr/employees/${employeeId}/requirement-overrides`, { method: "POST", body: JSON.stringify(body) }),
  removeRequirementOverride: (id: string) => request<void>(`/api/v1/hr/requirement-overrides/${id}`, { method: "DELETE" }),
  createEmployeeDocument: (employeeId: string, body: { documentType: string } & import("./types").DossierDocumentWrite) =>
    request<{ id: string; existing?: boolean }>(`/api/v1/hr/employees/${employeeId}/documents`, { method: "POST", body: JSON.stringify(body) }),
  updateEmployeeDocument: (id: string, body: import("./types").DossierDocumentWrite) =>
    request<{ id: string }>(`/api/v1/hr/documents/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteEmployeeDocument: (id: string, reason: string) => remove<void>(`/api/v1/hr/documents/${id}`, reason),
  removeEmployeeDocumentFile: (id: string, reason: string) => remove<void>(`/api/v1/hr/documents/${id}/file`, reason),

  // Manuales de Procedimientos
  listHrAreas: () => request<HrArea[]>("/api/v1/hr/areas"),
  saveHrArea: (id: string | null, body: { name: string; sortOrder: number }) =>
    request<unknown>(`/api/v1/hr/areas${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", body: JSON.stringify(body) }),
  deleteHrArea: (id: string) => request<void>(`/api/v1/hr/areas/${id}`, { method: "DELETE" }),
  listProcedureManuals: (area?: string) => {
    const q = area && area !== "ALL" ? `?area=${encodeURIComponent(area)}` : "";
    return request<import("./types").ProcedureManual[]>(`/api/v1/hr/manuals${q}`);
  },
  createProcedureManual: (body: Partial<import("./types").ProcedureManual>) =>
    request<import("./types").ProcedureManual>("/api/v1/hr/manuals", { method: "POST", body: JSON.stringify(body) }),
  updateProcedureManual: (id: string, body: Partial<import("./types").ProcedureManual>) =>
    request<import("./types").ProcedureManual>(`/api/v1/hr/manuals/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteProcedureManual: (id: string) =>
    request<void>(`/api/v1/hr/manuals/${id}`, { method: "DELETE" }),

  // EPP y capacitaciones (plan 71, L2.2)
  listEpp: (employeeId: string) => request<import("./types").EppDelivery[]>(`/api/v1/hr/employees/${employeeId}/epp`),
  listEppItems: () =>
    request<{ itemName: string; brandModel?: string | null; certificateNumber?: string | null; months?: number | null }[]>("/api/v1/hr/epp-items"),
  createEpp: (employeeId: string, body: import("./types").EppDeliveryWrite) =>
    request<{ id: string }>(`/api/v1/hr/employees/${employeeId}/epp`, { method: "POST", body: JSON.stringify(body) }),
  updateEpp: (id: string, body: import("./types").EppDeliveryWrite) =>
    request<{ id: string }>(`/api/v1/hr/epp/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteEpp: (id: string, reason: string) => remove<void>(`/api/v1/hr/epp/${id}`, reason),
  hrTrainings: () => request<import("./types").TrainingGrid>("/api/v1/hr/trainings"),
  registerTraining: (fields: Record<string, string>, file: File | null) => api.uploadAttachedFile("/api/v1/hr/trainings", file, fields),

  // Ingresos a planta (plan 71, L2.3)
  plantAccessConfig: () => request<import("./types").PlantAccessConfig>("/api/v1/hr/plant-access/config"),
  savePlantAccessSettings: (body: { basics: string[]; senderAddress: string | null }) =>
    request<void>("/api/v1/hr/plant-access/settings", { method: "PUT", body: JSON.stringify(body) }),
  savePlantAccessRule: (customerId: string, body: Omit<import("./types").PlantAccessRule, "customerId" | "customerName">) =>
    request<void>(`/api/v1/hr/plant-access/rules/${customerId}`, { method: "PUT", body: JSON.stringify(body) }),
  plantAccessOrders: () => request<import("./types").PlantAccessOrderRow[]>("/api/v1/hr/plant-access/orders"),
  plantAccessOrder: (id: string) => request<import("./types").PlantAccessOrder>(`/api/v1/hr/plant-access/orders/${id}`),
  sendPlantAccess: (id: string, body: { subject: string; body: string; items: { source: string; id: string }[] }) =>
    request<void>(`/api/v1/hr/plant-access/orders/${id}/send`, { method: "POST", body: JSON.stringify(body) }),
  markPlantAccessPortal: (id: string) => request<void>(`/api/v1/hr/plant-access/orders/${id}/portal-done`, { method: "POST" }),

  // Sueldos: configuración (nota 68, S1)
  getPayrollEmployerSettings: () => request<import("./types").PayrollEmployerSettings>("/api/v1/hr/payroll/settings"),
  savePayrollEmployerSettings: (body: import("./types").PayrollEmployerSettings) =>
    request<import("./types").PayrollEmployerSettings>("/api/v1/hr/payroll/settings", { method: "PUT", body: JSON.stringify(body) }),
  getPayrollParameters: (month: string) => request<import("./types").PayrollParameters>(`/api/v1/hr/payroll/parameters?month=${month}`),
  addPayrollParameter: (body: { key: string; validFrom: string; value: number; norm: string }) =>
    request<unknown>("/api/v1/hr/payroll/settings/parameters", { method: "POST", body: JSON.stringify(body) }),
  deletePayrollParameter: (id: string) => request<void>(`/api/v1/hr/payroll/settings/parameters/${id}`, { method: "DELETE" }),

  // Sueldos: convenios colectivos (nota 68, S2)
  listAgreements: () => request<import("./types").AgreementSummary[]>("/api/v1/hr/payroll/agreements"),
  createAgreement: (body: import("./types").AgreementInput) =>
    request<import("./types").Agreement>("/api/v1/hr/payroll/agreements", { method: "POST", body: JSON.stringify(body) }),
  installUecara: () => request<import("./types").Agreement>("/api/v1/hr/payroll/agreements/templates/uecara", { method: "POST" }),
  getAgreement: (id: string) => request<import("./types").AgreementDetail>(`/api/v1/hr/payroll/agreements/${id}`),
  updateAgreement: (id: string, body: import("./types").AgreementInput) =>
    request<import("./types").Agreement>(`/api/v1/hr/payroll/agreements/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteAgreement: (id: string) => request<void>(`/api/v1/hr/payroll/agreements/${id}`, { method: "DELETE" }),
  addAgreementCategory: (id: string, body: { group: string; name: string; sortOrder: number }) =>
    request<import("./types").AgreementCategory>(`/api/v1/hr/payroll/agreements/${id}/categories`, { method: "POST", body: JSON.stringify(body) }),
  deleteAgreementCategory: (id: string, categoryId: string) =>
    request<void>(`/api/v1/hr/payroll/agreements/${id}/categories/${categoryId}`, { method: "DELETE" }),
  getAgreementScales: (id: string, month: string) =>
    request<import("./types").AgreementScaleRow[]>(`/api/v1/hr/payroll/agreements/${id}/scales?month=${month}`),
  pasteAgreementScales: (id: string, body: { month: string; source: string; text: string }) =>
    request<{ saved: number }>(`/api/v1/hr/payroll/agreements/${id}/scales/paste`, { method: "POST", body: JSON.stringify(body) }),
  increaseAgreementScales: (id: string, body: { month: string; percent: number; source: string; roundToPesos: boolean }) =>
    request<{ saved: number }>(`/api/v1/hr/payroll/agreements/${id}/scales/increase`, { method: "POST", body: JSON.stringify(body) }),
  addAgreementRule: (id: string, body: import("./types").AgreementRuleInput) =>
    request<import("./types").AgreementRule>(`/api/v1/hr/payroll/agreements/${id}/rules`, { method: "POST", body: JSON.stringify(body) }),
  updateAgreementRule: (id: string, ruleId: string, body: import("./types").AgreementRuleInput) =>
    request<import("./types").AgreementRule>(`/api/v1/hr/payroll/agreements/${id}/rules/${ruleId}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteAgreementRule: (id: string, ruleId: string) => request<void>(`/api/v1/hr/payroll/agreements/${id}/rules/${ruleId}`, { method: "DELETE" }),
  simulateAgreement: (id: string, body: { categoryId: string; zone: string; month: string; seniorityFrom: string; unionMember: boolean; flags: string[] }) =>
    request<import("./types").AgreementSimulation>(`/api/v1/hr/payroll/agreements/${id}/simulate`, { method: "POST", body: JSON.stringify(body) }),

  // Sueldos: liquidación mensual (nota 68, S3)
  listPayrollRuns: () => request<import("./types").PayrollRunSummary[]>("/api/v1/hr/payroll/runs"),
  createPayrollRun: (body: { year: number; month: number; paymentDate: string; kind?: "Monthly" | "Sac" | "Final"; employeeId?: string } & Partial<import("./types").FinalSettings>) =>
    request<import("./types").PayrollRun>("/api/v1/hr/payroll/runs", { method: "POST", body: JSON.stringify(body) }),
  getPayrollRun: (id: string) => request<import("./types").PayrollRunDetail>(`/api/v1/hr/payroll/runs/${id}`),
  deletePayrollRun: (id: string) => request<void>(`/api/v1/hr/payroll/runs/${id}`, { method: "DELETE" }),
  addPayrollNovelty: (id: string, body: { employeeId: string; kind: string; quantity: number; amount: number; description?: string }) =>
    request<unknown>(`/api/v1/hr/payroll/runs/${id}/novelties`, { method: "POST", body: JSON.stringify(body) }),
  deletePayrollNovelty: (id: string, noveltyId: string) => request<void>(`/api/v1/hr/payroll/runs/${id}/novelties/${noveltyId}`, { method: "DELETE" }),
  calculatePayrollRun: (id: string) =>
    request<{ calculated: number; errors: string[]; warnings: string[] }>(`/api/v1/hr/payroll/runs/${id}/calculate`, { method: "POST" }),
  closePayrollRun: (id: string, body: { lastDepositPeriod: string; lastDepositDate: string; lastDepositBank: string }) =>
    request<unknown>(`/api/v1/hr/payroll/runs/${id}/close`, { method: "POST", body: JSON.stringify(body) }),
  reopenPayrollRun: (id: string) => request<unknown>(`/api/v1/hr/payroll/runs/${id}/reopen`, { method: "POST" }),
  listVacations: (year: number) => request<import("./types").VacationRow[]>(`/api/v1/hr/vacations?year=${year}`),
  createVacation: (body: { employeeId: string; year: number; startDate: string; days: number; notes?: string }) =>
    request<{ id: string; warnings: string[] }>("/api/v1/hr/vacations", { method: "POST", body: JSON.stringify(body) }),
  deleteVacation: (id: string) => request<void>(`/api/v1/hr/vacations/${id}`, { method: "DELETE" }),
  listLsdConcepts: () => request<import("./types").LsdConcept[]>("/api/v1/hr/payroll/lsd/concepts"),
  setLsdConcept: (code: string, arcaCode: string) =>
    request<import("./types").LsdConcept>(`/api/v1/hr/payroll/lsd/concepts/${encodeURIComponent(code)}`, { method: "PUT", body: JSON.stringify({ arcaCode }) }),
  downloadLsdConcepts: () => requestBlob("/api/v1/hr/payroll/lsd/concepts/file").then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = "conceptos-lsd.txt";
      a.click();
      URL.revokeObjectURL(url);
    }),
  checkLsd: (id: string) => request<import("./types").LsdCheck>(`/api/v1/hr/payroll/runs/${id}/lsd/check`),
  downloadLsd: (id: string, fileName: string) => requestBlob(`/api/v1/hr/payroll/runs/${id}/lsd/file`).then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = fileName;
      a.click();
      URL.revokeObjectURL(url);
    }),
  updateFinalSettings: (id: string, body: import("./types").FinalSettings) =>
    request<import("./types").PayrollRun>(`/api/v1/hr/payroll/runs/${id}/final`, { method: "PUT", body: JSON.stringify(body) }),
  getWorkCertificate: (id: string) => request<import("./types").WorkCertificate>(`/api/v1/hr/payroll/runs/${id}/certificate`),
  getPayslip: (id: string, payslipId: string) => request<import("./types").PayslipDetail>(`/api/v1/hr/payroll/runs/${id}/payslips/${payslipId}`),
  markPayslipSigned: (id: string, payslipId: string, signedAt: string) =>
    request<unknown>(`/api/v1/hr/payroll/runs/${id}/payslips/${payslipId}/signed`, { method: "POST", body: JSON.stringify({ signedAt }) }),

  // ==========================================
  // FLEET (GESTIÃ“N DE FLOTA)
  // ==========================================
  listVehicles: (search?: string, includeSold = false) => {
    const p = new URLSearchParams();
    if (search) p.set("search", search);
    if (includeSold) p.set("includeSold", "true");
    return request<import("./types").Vehicle[]>(`/api/v1/fleet/vehicles${p.size ? `?${p}` : ""}`);
  },
  getVehicle: (id: string) => request<import("./types").Vehicle>(`/api/v1/fleet/vehicles/${id}`),
  createVehicle: (body: import("./types").VehicleWrite) =>
    request<import("./types").Vehicle>("/api/v1/fleet/vehicles", { method: "POST", body: JSON.stringify(body) }),
  updateVehicle: (id: string, body: import("./types").VehicleWrite) =>
    request<import("./types").Vehicle>(`/api/v1/fleet/vehicles/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listVehicleReadings: (vehicleId: string) =>
    request<import("./types").VehicleMeterReading[]>(`/api/v1/fleet/vehicles/${vehicleId}/readings`),
  recordVehicleReading: (vehicleId: string, body: { kilometers?: number | null; hours?: number | null; date?: string; correction?: boolean; note?: string }) =>
    request<{ currentKilometers: number; currentEngineHours: number }>(`/api/v1/fleet/vehicles/${vehicleId}/readings`, { method: "POST", body: JSON.stringify(body) }),
  listVehicleDocuments: (vehicleId: string, history = false) =>
    request<import("./types").VehicleDocument[]>(`/api/v1/fleet/vehicles/${vehicleId}/documents${history ? "?history=true" : ""}`),
  createVehicleDocument: (vehicleId: string, body: import("./types").VehicleDocumentWrite) =>
    request<import("./types").VehicleDocument>(`/api/v1/fleet/vehicles/${vehicleId}/documents`, { method: "POST", body: JSON.stringify(body) }),
  updateVehicleDocument: (id: string, body: import("./types").VehicleDocumentWrite) =>
    request<import("./types").VehicleDocument>(`/api/v1/fleet/documents/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteVehicleDocument: (id: string, reason: string) => remove<void>(`/api/v1/fleet/documents/${id}`, reason),
  /** Sube el escaneo (PDF o imagen) de un documento a su ruta de archivo en la API, con otros campos si hacen falta. */
  uploadAttachedFile: async (path: string, file: File | null, fields: Record<string, string> = {}) => {
    const form = new FormData();
    if (file) form.append("file", file);
    for (const [name, value] of Object.entries(fields)) if (value) form.append(name, value);
    const token = localStorage.getItem("leal_token");
    const tenantId = localStorage.getItem("leal_tenant_id");
    const headers: Record<string, string> = {};
    if (token) headers.Authorization = `Bearer ${token}`;
    if (tenantId) headers["X-Tenant-Id"] = tenantId;
    const response = await fetch(path, { method: "POST", headers, body: form });
    if (!response.ok) {
      const text = await errorBody(response);
      let message = text;
      try { const parsed = JSON.parse(text); message = parsed.detail ?? parsed.message ?? text; } catch { /* texto plano */ }
      throw new Error(message || `Error (${response.status})`);
    }
    return response.json() as Promise<{ fileName: string }>;
  },
  openAttachedFile: (path: string) => requestBlob(path).then((blob) => window.open(URL.createObjectURL(blob), "_blank")),
  plantPacketPreview: (employeeIds: string[], vehicleIds: string[], company: boolean) =>
    request<PlantPacketItem[]>(`/api/v1/hr/plant-packet/preview?employeeIds=${employeeIds.join(",")}&vehicleIds=${vehicleIds.join(",")}&company=${company}`),
  listCompanyDocuments: (history = false) => request<CompanyDocument[]>(`/api/v1/hr/company-documents${history ? "?history=true" : ""}`),
  saveCompanyDocument: (id: string | null, body: CompanyDocumentWrite) =>
    request<CompanyDocument>(`/api/v1/hr/company-documents${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", body: JSON.stringify(body) }),
  archiveCompanyDocument: (id: string) => request<unknown>(`/api/v1/hr/company-documents/${id}/archive`, { method: "POST" }),
  downloadPlantPacket: async (employeeIds: string[], vehicleIds: string[], items: { source: string; id: string }[]) => {
    const token = localStorage.getItem("leal_token");
    const tenantId = localStorage.getItem("leal_tenant_id");
    const headers: Record<string, string> = { "Content-Type": "application/json" };
    if (token) headers.Authorization = `Bearer ${token}`;
    if (tenantId) headers["X-Tenant-Id"] = tenantId;
    const response = await fetch(`/api/v1/hr/plant-packet?employeeIds=${employeeIds.join(",")}&vehicleIds=${vehicleIds.join(",")}`, { method: "POST", headers, body: JSON.stringify({ items }) });
    if (!response.ok) throw new Error(`No se pudo armar el legajo (${response.status})`);
    const url = URL.createObjectURL(await response.blob());
    const a = document.createElement("a");
    a.href = url;
    a.download = `Legajo ingreso a planta ${new Date().toISOString().slice(0, 10)}.zip`;
    a.click();
    URL.revokeObjectURL(url);
  },
  getFleetExpirations: () => request<import("./types").FleetExpirations>("/api/v1/fleet/expirations"),
  listFleetPeople: () => request<import("./types").FleetMember[]>("/api/v1/fleet/people"),
  listFleetAvailableEmployees: () =>
    request<{ id: string; fullName: string; fileNumber: string; documentNumber: string; jobTitle: string }[]>("/api/v1/fleet/people/available"),
  getFleetPerson: (id: string) => request<import("./types").FleetMember>(`/api/v1/fleet/people/${id}`),
  addFleetPerson: (body: import("./types").FleetMemberWrite) =>
    request<import("./types").FleetMember>("/api/v1/fleet/people", { method: "POST", body: JSON.stringify(body) }),
  updateFleetPerson: (id: string, body: import("./types").FleetMemberWrite) =>
    request<void>(`/api/v1/fleet/people/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  removeFleetPerson: (id: string) => request<void>(`/api/v1/fleet/people/${id}`, { method: "DELETE" }),
  getFleetPeopleExpirations: () =>
    request<{ expired: number; dueSoon: number; missing: number; items: import("./types").PersonExpirationItem[] }>("/api/v1/fleet/people/expirations"),
  getMyNotices: () => request<import("./types").MyNotices>("/api/v1/notices/mine"),
  getNoticeSettings: () => request<import("./types").NoticeSettings>("/api/v1/notices/settings"),
  saveNoticeSetting: (body: { code?: string; enabled?: boolean; emailDigest?: boolean }) =>
    request<import("./types").NoticeSettings>("/api/v1/notices/settings", { method: "PUT", body: JSON.stringify(body) }),
  sendMyNoticeDigestNow: () => request<{ sent: boolean; detail: string }>("/api/v1/notices/send-me-now", { method: "POST" }),

  listMaintenancePlans: (vehicleId: string) =>
    request<import("./types").MaintenancePlan[]>(`/api/v1/fleet/vehicles/${vehicleId}/plans`),
  createMaintenancePlan: (vehicleId: string, body: import("./types").MaintenancePlanWrite) =>
    request<import("./types").MaintenancePlan>(`/api/v1/fleet/vehicles/${vehicleId}/plans`, { method: "POST", body: JSON.stringify(body) }),
  updateMaintenancePlan: (id: string, body: import("./types").MaintenancePlanWrite) =>
    request<import("./types").MaintenancePlan>(`/api/v1/fleet/plans/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteMaintenancePlan: (id: string) => request<void>(`/api/v1/fleet/plans/${id}`, { method: "DELETE" }),
  listVehicleMaintenances: (vehicleId: string) =>
    request<import("./types").VehicleMaintenance[]>(`/api/v1/fleet/vehicles/${vehicleId}/maintenances`),
  createMaintenance: (vehicleId: string, body: import("./types").VehicleMaintenanceWrite) =>
    request<import("./types").VehicleMaintenance>(`/api/v1/fleet/vehicles/${vehicleId}/maintenances`, { method: "POST", body: JSON.stringify(body) }),
  updateMaintenance: (id: string, body: import("./types").VehicleMaintenanceWrite) =>
    request<import("./types").VehicleMaintenance>(`/api/v1/fleet/maintenances/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteMaintenance: (id: string, reason: string) => remove<void>(`/api/v1/fleet/maintenances/${id}`, reason),
  getFleetMaintenance: () => request<import("./types").FleetMaintenanceOverview>("/api/v1/fleet/maintenance"),

  listFuelLogs: (params: { vehicleId?: string; from?: string; to?: string } = {}) => {
    const p = new URLSearchParams();
    if (params.vehicleId) p.set("vehicleId", params.vehicleId);
    if (params.from) p.set("from", params.from);
    if (params.to) p.set("to", params.to);
    return request<import("./types").VehicleFuelLog[]>(`/api/v1/fleet/fuel-logs${p.size ? `?${p}` : ""}`);
  },
  createFuelLog: (body: import("./types").VehicleFuelLogWrite) =>
    request<{ id: string; kmPerLiter?: number | null; litersPerHour?: number | null }>("/api/v1/fleet/fuel-logs", { method: "POST", body: JSON.stringify(body) }),
  deleteFuelLog: (id: string, reason: string) => remove<void>(`/api/v1/fleet/fuel-logs/${id}`, reason),
  getFleetCosts: (from: string, to: string) =>
    request<import("./types").FleetCosts>(`/api/v1/fleet/costs?from=${from}&to=${to}`),

  listServiceOrders: (params: { status?: string; search?: string; salesOrderId?: string; vehicleId?: string; remitoId?: string } = {}) => {
    const p = new URLSearchParams();
    if (params.status) p.set("status", params.status);
    if (params.search) p.set("search", params.search);
    if (params.salesOrderId) p.set("salesOrderId", params.salesOrderId);
    if (params.vehicleId) p.set("vehicleId", params.vehicleId);
    if (params.remitoId) p.set("remitoId", params.remitoId);
    return request<import("./types").ServiceOrder[]>(`/api/v1/sales/service-orders${p.size ? `?${p}` : ""}`);
  },
  getServiceOrder: (id: string) => request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}`),
  createServiceOrder: (body: import("./types").ServiceOrderWrite) =>
    request<import("./types").ServiceOrder>("/api/v1/sales/service-orders", { method: "POST", body: JSON.stringify(body) }),
  updateServiceOrder: (id: string, body: import("./types").ServiceOrderWrite) =>
    request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  startServiceOrder: (id: string) => request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}/start`, { method: "POST" }),
  completeServiceOrder: (id: string, body: { workPerformed: string; observations?: string; items?: import("./types").ServiceOrderItemWrite[] }) =>
    request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}/complete`, { method: "POST", body: JSON.stringify(body) }),
  cancelServiceOrder: (id: string, reason: string) =>
    request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}/cancel`, { method: "POST", body: JSON.stringify({ reason }) }),
  reopenServiceOrder: (id: string, reason: string) =>
    request<import("./types").ServiceOrder>(`/api/v1/sales/service-orders/${id}/reopen`, { method: "POST", body: JSON.stringify({ reason }) }),
  getServiceOrderClosing: (id: string) => request<import("./types").ServiceOrderClosing>(`/api/v1/sales/service-orders/${id}/closing`),
  listServiceOrderEvents: (id: string) => request<import("./types").ServiceOrderEvent[]>(`/api/v1/sales/service-orders/${id}/events`),
  getServiceOrderAvailability: (start: string, end: string, excludeId?: string) => {
    const p = new URLSearchParams({ start, end });
    if (excludeId) p.set("excludeId", excludeId);
    return request<{ people: import("./types").ResourceStatus[]; vehicles: import("./types").ResourceStatus[] }>(`/api/v1/sales/service-orders/availability?${p}`);
  },
  searchServiceOrderCustomers: (search: string) =>
    request<{ id: string; name: string }[]>(`/api/v1/sales/service-orders/customers?search=${encodeURIComponent(search)}`),
  listSalesOrdersToCoordinate: (search = "") =>
    request<import("./types").SalesOrderToCoordinate[]>(`/api/v1/sales/service-orders/sales-orders?search=${encodeURIComponent(search)}`),
  getSalesOrderToCoordinate: (id: string) =>
    request<import("./types").SalesOrderToCoordinate>(`/api/v1/sales/service-orders/sales-orders/${id}`),
  searchServiceOrderRemitos: (search: string) =>
    request<import("./types").RemitoOption[]>(`/api/v1/sales/service-orders/remitos?search=${encodeURIComponent(search)}`),
  listServiceOrderItems: (id: string) => request<import("./types").ServiceOrderItem[]>(`/api/v1/sales/service-orders/${id}/items`),
  saveServiceOrderItems: (id: string, items: import("./types").ServiceOrderItemWrite[]) =>
    request<import("./types").ServiceOrderItem[]>(`/api/v1/sales/service-orders/${id}/items`, { method: "PUT", body: JSON.stringify({ items }) }),
  searchServiceOrderProducts: (search: string) =>
    request<import("./types").ServiceOrderProduct[]>(`/api/v1/sales/service-orders/products?search=${encodeURIComponent(search)}`),
  getServiceOrderRemitoPreview: (id: string) =>
    request<import("./types").ServiceOrderRemitoPreview>(`/api/v1/sales/service-orders/${id}/remito-preview`),
  createServiceOrderRemito: (id: string, lines: { orderLineId: string; quantity: number }[]) =>
    request<{ remitoId: string; remitoNumber: string }>(`/api/v1/sales/service-orders/${id}/remito`, { method: "POST", body: JSON.stringify({ lines }) }),
  getServiceAgenda: (from?: string, days = 7) =>
    request<import("./types").ServiceAgenda>(`/api/v1/sales/agenda?days=${days}${from ? `&from=${from}` : ""}`),

  // Authentication & Multi-Tenancy
  changePassword: (body: { currentPassword: string; newPassword: string }) =>
    request<void>("/api/v1/auth/change-password", { method: "POST", body: JSON.stringify(body) }),
  login: (body: { username: string; password: string; tenantId?: string }) =>
    request<import("./types").AuthResponse>("/api/v1/auth/login", { method: "POST", body: JSON.stringify(body) }),
  registerTenant: (body: { companyName: string; cuit?: string; phone?: string; adminFullName?: string; email: string; password: string }) =>
    request<import("./types").AuthResponse>("/api/v1/auth/register-tenant", { method: "POST", body: JSON.stringify(body) }),
  getMe: () =>
    request<{ user: import("./types").UserInfo; tenant: import("./types").TenantInfo; availableTenants: import("./types").TenantInfo[] }>("/api/v1/auth/me"),
  switchTenant: (tenantId: string) =>
    request<import("./types").AuthResponse>("/api/v1/auth/switch-tenant", { method: "POST", body: JSON.stringify({ tenantId }) }),
  listTenants: () =>
    request<import("./types").TenantInfo[]>("/api/v1/auth/tenants"),

  // Grains & Agriculture Brokerage Module
  getGrainDashboard: () =>
    request<import("./types").GrainDashboardData>("/api/v1/grains/dashboard"),
  listGrainContracts: (params?: { search?: string; grainType?: string; harvest?: string; status?: string; pricingMode?: string }) => {
    const q = new URLSearchParams();
    if (params?.search) q.set("search", params.search);
    if (params?.grainType) q.set("grainType", params.grainType);
    if (params?.harvest) q.set("harvest", params.harvest);
    if (params?.status) q.set("status", params.status);
    if (params?.pricingMode) q.set("pricingMode", params.pricingMode);
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<import("./types").GrainContract[]>(`/api/v1/grains/contracts${query}`);
  },
  getGrainContract: (id: string) =>
    request<{ contract: import("./types").GrainContract; fixations: import("./types").GrainPriceFixation[]; deliveries: import("./types").GrainDelivery[] }>(`/api/v1/grains/contracts/${id}`),
  createGrainContract: (body: Partial<import("./types").GrainContract>) =>
    request<{ id: string; contractNumber: string }>("/api/v1/grains/contracts", { method: "POST", body: JSON.stringify(body) }),
  createGrainFixation: (body: { contractId: string; fixedTons: number; pricePerTon: number; currency?: string; marketReference?: string; fixationDateUtc?: string; notes?: string }) =>
    request<{ id: string; fixationNumber: string }>("/api/v1/grains/fixations", { method: "POST", body: JSON.stringify(body) }),
  createGrainDelivery: (body: { contractId: string; cpeNumber?: string; ctgNumber?: string; truckPlate?: string; trailerPlate?: string; driverName?: string; grossWeightKg: number; tareWeightKg: number; humidityPercentage: number; foreignMatterPercentage: number; damagedPercentage: number; qualityGrade?: string; destinationSiloOrPort?: string }) =>
    request<{ id: string; deliveryNumber: string; commercialNetTons: number }>("/api/v1/grains/deliveries", { method: "POST", body: JSON.stringify(body) }),
  listGrainDeliveries: () =>
    request<import("./types").GrainDelivery[]>("/api/v1/grains/deliveries"),
  listGrainMarketPrices: () =>
    request<import("./types").GrainMarketPrice[]>("/api/v1/grains/market-prices"),

  getPublicFeatures: () =>
    request<{ communicationsInboxEnabled: boolean }>("/api/v1/public/features", { cache: "no-store" }),
  getSuperAdminCommunicationsInbox: () =>
    request<{ enabled: boolean }>("/api/v1/superadmin/features/communications-inbox", { cache: "no-store" }),
  setSuperAdminCommunicationsInbox: (enabled: boolean) =>
    request<{ enabled: boolean }>("/api/v1/superadmin/features/communications-inbox", { method: "PUT", body: JSON.stringify({ enabled }) }),

  // SuperAdmin SaaS Management
  superAdminLogin: (body: { email: string; password: string }) =>
    request<{ token: string; user: { id: string; fullName: string; email: string; role: string } }>("/api/v1/superadmin/auth/login", { method: "POST", body: JSON.stringify(body) }),
  getSuperAdminDashboard: () =>
    request<{ totalTenants: number; activeTenants: number; suspendedTenants: number; mrrArs: number; mrrUsd: number; totalStorageMb: number; planBreakdown: any[]; recentTenants: any[] }>("/api/v1/superadmin/dashboard"),
  listSuperAdminTenants: () =>
    request<any[]>("/api/v1/superadmin/tenants"),
  createSuperAdminTenant: (body: { name: string; slug?: string; planCode?: string; adminFullName?: string; adminEmail: string; adminPassword: string; adminPhone?: string; monthlyPriceArs: number; monthlyPriceUsd: number; enabledModulesJson?: string }) =>
    request<{ success: boolean; dbName: string; message: string }>("/api/v1/superadmin/tenants", { method: "POST", body: JSON.stringify(body) }),
  updateSuperAdminTenantStatus: (id: string, body: { status: string; expiresAtUtc?: string; monthlyPriceArs?: number; planCode?: string }) =>
    request<any>(`/api/v1/superadmin/tenants/${id}/status`, { method: "PUT", body: JSON.stringify(body) }),
  updateSuperAdminTenantModules: (id: string, body: { enabledModulesJson?: string; planCode?: string; monthlyPriceArs?: number }) =>
    request<any>(`/api/v1/superadmin/tenants/${id}/modules`, { method: "PUT", body: JSON.stringify(body) }),
  generateSuperAdminPaymentLink: (id: string) =>
    request<{ success: boolean; paymentUrl: string; amount: number; preferenceId?: string; message?: string }>(`/api/v1/superadmin/tenants/${id}/payment-link`, { method: "POST" }),
  listSuperAdminPlans: () =>
    request<any[]>("/api/v1/superadmin/plans"),
  createSuperAdminPlan: (body: { code: string; name: string; priceArs: number; priceUsd: number; maxUsers: number; description?: string; featuresJson?: string; enabledModulesJson?: string }) =>
    request<any>("/api/v1/superadmin/plans", { method: "POST", body: JSON.stringify(body) }),
  updateSuperAdminPlan: (id: string, body: any) =>
    request<any>(`/api/v1/superadmin/plans/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  listSuperAdminDemoRequests: () =>
    request<any[]>("/api/v1/superadmin/demo-requests"),
  updateSuperAdminDemoRequestStatus: (id: string, status: string) =>
    request<any>(`/api/v1/superadmin/demo-requests/${id}/status`, { method: "PUT", body: JSON.stringify({ status }) }),
  provisionSuperAdminDemoRequest: (id: string, body: { adminPassword: string; slug?: string; planCode?: string; adminFullName?: string; enabledModulesJson?: string; monthlyPriceArs?: number }) =>
    request<{ success: boolean; dbName: string; message: string; adminEmail?: string; loginUrl?: string }>(`/api/v1/superadmin/demo-requests/${id}/provision`, { method: "POST", body: JSON.stringify(body) }),

  // Accounting Module
  listAccounts: () =>
    request<LedgerAccount[]>("/api/v1/accounting/accounts"),
  createAccount: (body: { code: string; name: string; accountType?: string; level: number; parentCode?: string; isDirectPosting: boolean; currency?: string; adjustsForInflation?: boolean }) =>
    request<LedgerAccount>("/api/v1/accounting/accounts", { method: "POST", body: JSON.stringify(body) }),
  updateAccount: (id: string, body: { code?: string; name: string; accountType?: string; level?: number; parentCode?: string; isDirectPosting: boolean; currency?: string; adjustsForInflation: boolean; isActive: boolean }) =>
    request<LedgerAccount>(`/api/v1/accounting/accounts/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteAccount: (id: string) =>
    request<void>(`/api/v1/accounting/accounts/${id}`, { method: "DELETE" }),

  // Accounting Mapping (Matriz de Enlace Contable)
  getAccountingMapping: () =>
    request<AccountingMapping>("/api/v1/accounting/mapping"),
  updateAccountingMapping: (body: AccountingMapping) =>
    request<AccountingMapping>("/api/v1/accounting/mapping", { method: "PUT", body: JSON.stringify(body) }),

  listJournalEntries: (params?: { startDate?: string; endDate?: string; sourceModule?: string }) => {
    const q = new URLSearchParams();
    if (params?.startDate) q.set("startDate", params.startDate);
    if (params?.endDate) q.set("endDate", params.endDate);
    if (params?.sourceModule) q.set("sourceModule", params.sourceModule);
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<JournalEntry[]>(`/api/v1/accounting/journal-entries${query}`);
  },
  createJournalEntry: (body: { date: string; concept: string; entryType?: string; sourceModule?: string; sourceDocumentId?: string; createdBy?: string; lines: JournalEntryLineWrite[] }) =>
    request<JournalEntry>("/api/v1/accounting/journal-entries", { method: "POST", body: JSON.stringify(body) }),
  getLedger: (accountCodeOrParams?: string | { accountCode?: string; startDate?: string; endDate?: string }, maybeParams?: { startDate?: string; endDate?: string }) => {
    const q = new URLSearchParams();
    if (typeof accountCodeOrParams === "string") {
      if (accountCodeOrParams) q.set("accountCode", accountCodeOrParams);
      if (maybeParams?.startDate) q.set("startDate", maybeParams.startDate);
      if (maybeParams?.endDate) q.set("endDate", maybeParams.endDate);
    } else if (accountCodeOrParams) {
      if (accountCodeOrParams.accountCode) q.set("accountCode", accountCodeOrParams.accountCode);
      if (accountCodeOrParams.startDate) q.set("startDate", accountCodeOrParams.startDate);
      if (accountCodeOrParams.endDate) q.set("endDate", accountCodeOrParams.endDate);
    }
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<GeneralLedgerRow[]>(`/api/v1/accounting/general-ledger${query}`);
  },
  previewFxRevaluation: (body: { date: string; rate: number }) =>
    request<import("./types").FxRevaluationPreview>("/api/v1/accounting/fx-revaluation/preview", { method: "POST", body: JSON.stringify(body) }),
  postFxRevaluation: (body: { date: string; rate: number }) =>
    request<{ id: string; entryNumber: number; net: number }>("/api/v1/accounting/fx-revaluation", { method: "POST", body: JSON.stringify(body) }),
  previewInventoryValuation: (body: { date: string; usdRate?: number }) =>
    request<import("./types").InventoryValuationPreview>("/api/v1/accounting/inventory-valuation/preview", { method: "POST", body: JSON.stringify(body) }),
  postInventoryValuation: (body: { date: string; usdRate?: number }) =>
    request<{ id: string; entryNumber: number; difference: number }>("/api/v1/accounting/inventory-valuation", { method: "POST", body: JSON.stringify(body) }),
  listFixedAssets: () => request<import("./types").FixedAsset[]>("/api/v1/accounting/fixed-assets"),
  createFixedAsset: (body: import("./types").FixedAssetInput) =>
    request<import("./types").FixedAsset>("/api/v1/accounting/fixed-assets", { method: "POST", body: JSON.stringify(body) }),
  updateFixedAsset: (id: string, body: import("./types").FixedAssetInput) =>
    request<import("./types").FixedAsset>(`/api/v1/accounting/fixed-assets/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  disposeFixedAsset: (id: string, date: string) =>
    request<import("./types").FixedAsset>(`/api/v1/accounting/fixed-assets/${id}/dispose`, { method: "POST", body: JSON.stringify({ date }) }),
  previewDepreciation: (date: string) =>
    request<import("./types").DepreciationPreview>("/api/v1/accounting/fixed-assets/depreciation/preview", { method: "POST", body: JSON.stringify({ date }) }),
  postDepreciation: (date: string) =>
    request<{ id: string; entryNumber: number; total: number }>("/api/v1/accounting/fixed-assets/depreciation", { method: "POST", body: JSON.stringify({ date }) }),
  listInflationIndices: () => request<{ year: number; month: number; value: number }[]>("/api/v1/accounting/inflation-indices"),
  saveInflationIndices: (rows: { year: number; month: number; value: number }[]) =>
    request<{ saved: number }>("/api/v1/accounting/inflation-indices", { method: "PUT", body: JSON.stringify(rows) }),
  suggestInflationAccounts: () =>
    request<{ marked: number; total: number }>("/api/v1/accounting/inflation-adjustment/suggest-accounts", { method: "POST" }),
  previewInflationAdjustment: (date: string) =>
    request<import("./types").InflationPreview>("/api/v1/accounting/inflation-adjustment/preview", { method: "POST", body: JSON.stringify({ date }) }),
  postInflationAdjustment: (date: string) =>
    request<{ id: string; entryNumber: number; recpam: number }>("/api/v1/accounting/inflation-adjustment", { method: "POST", body: JSON.stringify({ date }) }),
  getVatBooks: (year: number, month: number) =>
    request<import("./types").VatBooks>(`/api/v1/accounting/vat-books?year=${year}&month=${month}`),
  downloadArcaVatBook: (year: number, month: number) =>
    requestBlob(`/api/v1/accounting/vat-books/arca?year=${year}&month=${month}`).then((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `libro-iva-digital-${year}${String(month).padStart(2, "0")}.zip`;
      a.click();
      URL.revokeObjectURL(url);
    }),
  getTrialBalance: (params?: { startDate?: string; endDate?: string }) => {
    const q = new URLSearchParams();
    if (params?.startDate) q.set("startDate", params.startDate);
    if (params?.endDate) q.set("endDate", params.endDate);
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<TrialBalance>(`/api/v1/accounting/trial-balance${query}`);
  },
  getPnlStatement: (params?: { year?: number; month?: number }) => {
    const q = new URLSearchParams();
    if (params?.year) q.set("year", params.year.toString());
    if (params?.month) q.set("month", params.month.toString());
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<PnlStatement>(`/api/v1/accounting/pnl-statement${query}`);
  },
  getIncomeStatement: (params?: { startDate?: string; endDate?: string; year?: number; month?: number }) => {
    const q = new URLSearchParams();
    if (params?.year) q.set("year", params.year.toString());
    if (params?.month) q.set("month", params.month.toString());
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<PnlStatement>(`/api/v1/accounting/pnl-statement${query}`);
  },
  getCostCenterPnl: (year?: number) => {
    const q = year ? `?year=${year}` : "";
    return request<Record<string, unknown>>(`/api/v1/accounting/reports/cost-center-pnl${q}`);
  },
  getFiscalYears: () => request<import("./types").FiscalYears>("/api/v1/accounting/fiscal-years"),
  closeFiscalYear: (end: string) =>
    request<{ label: string; entryNumbers: number[] }>("/api/v1/accounting/fiscal-years/close", { method: "POST", body: JSON.stringify({ end }) }),
  reopenFiscalYear: (end: string) =>
    request<{ label: string; removed: number }>("/api/v1/accounting/fiscal-years/reopen", { method: "POST", body: JSON.stringify({ end }) }),
  getAccountingSettings: () => request<{ autoPostOnConfirm: boolean; fiscalYearEndMonth: number }>("/api/v1/accounting/settings"),
  updateAccountingSettings: (body: { fiscalYearEndMonth?: number }) =>
    request<{ autoPostOnConfirm: boolean; fiscalYearEndMonth: number }>("/api/v1/accounting/settings", { method: "PUT", body: JSON.stringify(body) }),
  getJournalBook: (from: string, to: string) =>
    request<import("./types").JournalBook>(`/api/v1/accounting/journal-book?from=${from}&to=${to}`),
  autoPostPayroll: (body: { date: string; periodDescription: string; totalGrossSalaries: number; totalEmployerContributions: number; totalNetSalaries: number; totalSocialSecurityToPay: number; costCenterId?: string }) =>
    request<JournalEntry>("/api/v1/accounting/auto-post/payroll", { method: "POST", body: JSON.stringify(body) }),
  listCostCenters: () =>
    request<CostCenter[]>("/api/v1/accounting/cost-centers"),
  createCostCenter: (body: { code: string; name: string; category?: string }) =>
    request<CostCenter>("/api/v1/accounting/cost-centers", { method: "POST", body: JSON.stringify(body) }),
  listFiscalPeriods: () =>
    request<FiscalPeriod[]>("/api/v1/accounting/periods"),
  lockFiscalPeriod: (body: { year: number; month: number; lock: boolean }) =>
    request<FiscalPeriod>("/api/v1/accounting/periods/lock", { method: "POST", body: JSON.stringify(body) }),

  // Bank Reconciliation
  getTreasuryReconciliation: () =>
    request<{ message: string; financeReconciliationPath: string; rows: Array<{
      code: string; name: string; accountType: string; currency: string;
      ledgerDebit: number; ledgerCredit: number; ledgerBalance: number; role: string;
    }> }>("/api/v1/accounting/treasury-reconciliation"),
  listFinanceAccountMappings: () =>
    request<{ financialAccountId: string; ledgerAccountCode: string; updatedAtUtc: string }[]>(
      "/api/v1/accounting/finance-account-mappings"),
  saveFinanceAccountMappings: (body: { financialAccountId: string; ledgerAccountCode: string }[]) =>
    request("/api/v1/accounting/finance-account-mappings", { method: "PUT", body: JSON.stringify(body) }),

  // ==========================================
  // ASIENTOS MODELOS (PLANTILLAS CONFIGURABLES) & CONTABILIZACIÃ“N EN LOTE
  // ==========================================
  listJournalTemplates: (sourceModule?: string) => {
    const q = sourceModule ? `?sourceModule=${sourceModule}` : "";
    return request<import("./types").JournalTemplate[]>(`/api/v1/accounting/templates${q}`);
  },
  getJournalTemplate: (id: string) =>
    request<import("./types").JournalTemplate>(`/api/v1/accounting/templates/${id}`),
  createJournalTemplate: (body: Partial<import("./types").JournalTemplate>) =>
    request<import("./types").JournalTemplate>("/api/v1/accounting/templates", { method: "POST", body: JSON.stringify(body) }),
  updateJournalTemplate: (id: string, body: Partial<import("./types").JournalTemplate>) =>
    request<import("./types").JournalTemplate>(`/api/v1/accounting/templates/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteJournalTemplate: (id: string) =>
    request<{ message: string }>(`/api/v1/accounting/templates/${id}`, { method: "DELETE" }),
  getAmountSourceVariables: () =>
    request<import("./types").AmountSourceVariableInfo[]>("/api/v1/accounting/templates/variables"),
  getUnpostedDocumentsSummary: () =>
    request<import("./types").UnpostedDocumentsSummary>("/api/v1/accounting/batch-post/pending-summary"),
  previewBatchPosting: (body: { periodStart?: string; periodEnd?: string; modules?: string[]; branchId?: string; currency?: string }) =>
    request<import("./types").BatchPostingPreview>("/api/v1/accounting/batch-post/preview", { method: "POST", body: JSON.stringify(body) }),
  executeBatchPosting: (body: { periodStart?: string; periodEnd?: string; modules?: string[]; branchId?: string; currency?: string }) =>
    request<import("./types").BatchPostingExecuteResponse>("/api/v1/accounting/batch-post/execute", { method: "POST", body: JSON.stringify(body) }),
  listBatchRuns: () =>
    request<import("./types").BatchPostingRun[]>("/api/v1/accounting/batch-runs"),
  revertBatchRun: (id: string) =>
    request<{ message: string }>(`/api/v1/accounting/batch-runs/${id}/revert`, { method: "POST" }),

  // ==========================================
  // METROLOGY & QUALITY PROFESSIONAL
  // ==========================================
  getMetrologyDashboard: () =>
    request<{
      equipments: { total: number; active: number; expired: number };
      weights: { total: number; valid: number; expired: number };
      reports: { total: number; recent: import("./types").CalibrationReport[] };
    }>("/api/v1/metrology/dashboard"),

  listMetrologyEquipment: (params?: { search?: string; customerId?: string; status?: string; instructionCode?: string }) => {
    const q = new URLSearchParams();
    if (params?.search) q.set("search", params.search);
    if (params?.customerId) q.set("customerId", params.customerId);
    if (params?.status) q.set("status", params.status);
    if (params?.instructionCode) q.set("instructionCode", params.instructionCode);
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<import("./types").MetrologyEquipment[]>(`/api/v1/metrology/equipment${query}`);
  },
  getMetrologyEquipment: (id: string) =>
    request<{
      equipment: import("./types").MetrologyEquipment;
      history: import("./types").CalibrationReport[];
    }>(`/api/v1/metrology/equipment/${id}`),
  createMetrologyEquipment: (body: Partial<import("./types").MetrologyEquipment>) =>
    request<import("./types").MetrologyEquipment>("/api/v1/metrology/equipment", { method: "POST", body: JSON.stringify(body) }),
  updateMetrologyEquipment: (id: string, body: Partial<import("./types").MetrologyEquipment>) =>
    request<import("./types").MetrologyEquipment>(`/api/v1/metrology/equipment/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteMetrologyEquipment: (id: string, reason: string) => remove<{ message: string }>(`/api/v1/metrology/equipment/${id}`, reason),

  listStandardWeights: (params?: { search?: string; status?: string; lot?: string }) => {
    const q = new URLSearchParams();
    if (params?.search) q.set("search", params.search);
    if (params?.status) q.set("status", params.status);
    if (params?.lot) q.set("lot", params.lot);
    const qs = q.toString();
    return request<import("./types").StandardWeight[]>(`/api/v1/metrology/weights${qs ? `?${qs}` : ""}`);
  },
  createStandardWeight: (body: Partial<import("./types").StandardWeight>) =>
    request<import("./types").StandardWeight>("/api/v1/metrology/weights", { method: "POST", body: JSON.stringify(body) }),
  updateStandardWeight: (id: string, body: Partial<import("./types").StandardWeight>) =>
    request<import("./types").StandardWeight>(`/api/v1/metrology/weights/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteStandardWeight: (id: string, reason: string) => remove<{ message: string }>(`/api/v1/metrology/weights/${id}`, reason),
  bulkImportStandardWeights: (weights: any[]) =>
    request<{ success: boolean; imported: number; updated: number; total: number; message: string }>("/api/v1/metrology/weights/bulk-import", {
      method: "POST",
      body: JSON.stringify({ weights })
    }),
  bulkUpdateStandardWeightLot: (ids: string[], lotName: string) =>
    request<{ success: boolean; count: number; message: string }>("/api/v1/metrology/weights/bulk-lot", {
      method: "POST",
      body: JSON.stringify({ ids, lotName })
    }),
  getStandardWeightHistory: (code: string) =>
    request<import("./types").StandardWeight[]>(`/api/v1/metrology/weights/history?code=${encodeURIComponent(code)}`),

  listMetrologyInstruments: (params?: { kind?: string; status?: string; search?: string }) => {
    const q = new URLSearchParams();
    if (params?.kind) q.set("kind", params.kind);
    if (params?.status) q.set("status", params.status);
    if (params?.search) q.set("search", params.search);
    const qs = q.toString();
    return request<import("./types").MetrologyInstrument[]>(`/api/v1/metrology/instruments${qs ? `?${qs}` : ""}`);
  },
  getMetrologyInstrument: (id: string) =>
    request<import("./types").MetrologyInstrument>(`/api/v1/metrology/instruments/${id}`),
  createMetrologyInstrument: (body: Partial<import("./types").MetrologyInstrument>) =>
    request<import("./types").MetrologyInstrument>("/api/v1/metrology/instruments", { method: "POST", body: JSON.stringify(body) }),
  updateMetrologyInstrument: (id: string, body: Partial<import("./types").MetrologyInstrument>) =>
    request<import("./types").MetrologyInstrument>(`/api/v1/metrology/instruments/${id}`, { method: "PUT", body: JSON.stringify(body) }),
  deleteMetrologyInstrument: (id: string, reason: string) => remove<void>(`/api/v1/metrology/instruments/${id}`, reason),

  calculateMetrologyRules: (body: {
    maxCapacity: number;
    minCapacity: number;
    divisionD: number;
    verificationIntervalE: number;
    accuracyClass: string;
    loadCellsCount: number;
    normative?: string;
    standardApplied?: string;
    platformType?: string;
    tare?: number;
    isInService?: boolean;
  }) =>
    request<{
      linearityPoints: import("./types").MetrologyTestPoint[];
      eccentricityConfig: import("./types").EccentricityConfig;
      repeatabilityConfig: { halfMaxLoad: number; fullMaxLoad: number; emt: number; recommendedRepetitions: number };
      recommendedLinearityPoints?: any[];
      standardApplied?: string;
      errorLimitTerm?: string;
      repeatabilityTerm?: string;
    }>("/api/v1/metrology/calculate-rules", { method: "POST", body: JSON.stringify(body) }),

  listCalibrationReports: (params?: { equipmentId?: string; customerId?: string; instructionCode?: string }) => {
    const q = new URLSearchParams();
    if (params?.equipmentId) q.set("equipmentId", params.equipmentId);
    if (params?.customerId) q.set("customerId", params.customerId);
    if (params?.instructionCode) q.set("instructionCode", params.instructionCode);
    const query = q.toString() ? `?${q.toString()}` : "";
    return request<import("./types").CalibrationReport[]>(`/api/v1/metrology/reports${query}`);
  },
  getCalibrationReport: (id: string) =>
    request<{
      report: import("./types").CalibrationReport;
      equipment?: import("./types").MetrologyEquipment;
      thermometer?: import("./types").MetrologyInstrument | null;
      amendments?: Array<{
        id: string;
        certificateNumber: string;
        reportStatus: string;
        amendmentReason?: string | null;
        createdAtUtc: string;
      }>;
      supersededReport?: { id: string; certificateNumber: string; reportStatus: string } | null;
    }>(`/api/v1/metrology/reports/${id}`),
  saveCalibrationReport: (body: Record<string, unknown>) =>
    request<import("./types").CalibrationReport>("/api/v1/metrology/reports", { method: "POST", body: JSON.stringify(body) }),

  listMetrologySignatories: () => request<MetrologySignatory[]>("/api/v1/metrology/signatories"),
  getMySignatory: () => request<MetrologySignatory | undefined>("/api/v1/metrology/signatories/me"),
  saveMySignatory: (body: { fullName: string; title?: string | null; license?: string | null; signatureBase64?: string | null }) =>
    request<MetrologySignatory>("/api/v1/metrology/signatories/me", { method: "PUT", body: JSON.stringify(body) }),
  /** Imagen de la firma como URL local (la API pide autenticación, no se puede usar la ruta directa en un img). */
  signatoryImageUrl: (userId: string) => requestBlob(`/api/v1/metrology/signatories/${userId}/signature`).then((blob) => URL.createObjectURL(blob)),
  getTruckScaleReport: (id: string) => request<import("./types/truckScale").TruckScaleReport>(`/api/v1/metrology/reports/${id}/truck-scale`),
  createTruckScaleReport: (body: import("./types/truckScale").TruckScaleInput) =>
    request<import("./types/truckScale").TruckScaleReport>("/api/v1/metrology/reports/truck-scale", { method: "POST", body: JSON.stringify(body) }),
  updateTruckScaleReport: (id: string, body: import("./types/truckScale").TruckScaleInput) =>
    request<import("./types/truckScale").TruckScaleReport>(`/api/v1/metrology/reports/${id}/truck-scale`, { method: "PUT", body: JSON.stringify(body) }),
  evaluateTruckScale: (data: import("./types/truckScale").TruckScaleData, testDate: string) =>
    request<import("./types/truckScale").TruckScaleEvaluation>(`/api/v1/metrology/truck-scale/evaluate?testDate=${encodeURIComponent(testDate)}`, { method: "POST", body: JSON.stringify(data) }),
  approveCalibrationReport: (id: string) =>
    request<import("./types").CalibrationReport>(`/api/v1/metrology/reports/${id}/approve`, { method: "POST", body: "{}" }),

  /** PG09 R2 — clona informe Issued en borrador de enmienda y marca el original Superseded. */
  amendCalibrationReport: (id: string, body: { amendmentReason: string } & Record<string, unknown>) =>
    request<import("./types").CalibrationReport>(`/api/v1/metrology/reports/${id}/amend`, {
      method: "POST",
      body: JSON.stringify(body)
    }),

  getCalibrationReportSgcTraceability: (id: string) =>
    request<{
      reportId: string;
      certificateNumber: string;
      reportStatus: string;
      instructionCode?: string;
      standardApplied?: string;
      performedBy?: string;
      approvedBy?: string;
      temperatureCelsius?: number;
      thermometer?: {
        id: string;
        code: string;
        kind: string;
        description?: string;
        certificateNumber?: string;
        traceabilityLab?: string;
        calibrationDate?: string | null;
        expirationDate?: string | null;
        status?: string;
      } | null;
      procedures: Array<{ code?: string; displayCode?: string; title?: string; version?: number }>;
      externalDocumentCodes: string[];
      weightsUsed: Array<{ code?: string; certificateNumber?: string; nominalValue?: number; unit?: string }>;
      qualityLinks: {
        tree: string;
        instruction?: string | null;
        procedurePg12: string;
        procedurePg09: string;
        procedurePg16?: string;
      };
    }>(`/api/v1/metrology/reports/${id}/sgc-traceability`),

  getMetrologySettings: () =>
    request<import("./types").MetrologyTenantSettings>("/api/v1/metrology/settings"),
  updateMetrologySettings: (body: { activityMode: import("./types").MetrologyActivityMode }) =>
    request<import("./types").MetrologyTenantSettings>("/api/v1/metrology/settings", {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  // ==========================================
  // Quality (ISO 17025)
  // ==========================================
  getQualityDashboard: () =>
    request<import("./types/quality").QualityDashboard>("/api/v1/quality/dashboard"),

  getQualityAuditTrail: (entityType: string, entityId: string) =>
    request<{
      entityType: string;
      entityId: string;
      rows: import("./types/quality").QualityAuditEventRow[];
    }>(`/api/v1/quality/audit/${encodeURIComponent(entityType)}/${entityId}`),

  getQualityPresentationStatus: () =>
    request<{
      active: boolean;
      sessionId?: string;
      startedAtUtc?: string;
      startedByName?: string;
    }>("/api/v1/quality/presentation/status"),

  startQualityPresentation: () =>
    request<{
      active: boolean;
      sessionId: string;
      startedAtUtc: string;
      startedByName: string;
      resumed?: boolean;
    }>("/api/v1/quality/presentation/start", { method: "POST", body: "{}" }),

  endQualityPresentation: (password: string) =>
    request<{ active: boolean; closed: number }>("/api/v1/quality/presentation/end", {
      method: "POST",
      body: JSON.stringify({ password })
    }),

  getQualityDocumentTree: () =>
    request<import("./types/quality").QualityDocumentTreeNode[]>("/api/v1/quality/documents/tree"),

  createQualityDocument: (body: {
    code: string;
    title: string;
    displayCode?: string;
    type?: "Manual" | "Procedure" | "Instruction" | "RecordTemplate" | "External";
    parentId?: string;
    sortOrder?: number;
    reviewPeriodMonths?: number;
    ownerRole?: string;
    iso17025Clauses?: string;
    recordKind?: string;
    linkedModule?: string;
    externalSource?: string;
    externalUrl?: string;
    changeSummary?: string;
    elaboratedBy?: string;
    elaboratedAt?: string;
    reviewedBy?: string;
    reviewedAt?: string;
    approvedBy?: string;
    approvedAt?: string;
    effectiveFrom?: string;
    publishedFileId?: string;
    sourceFileId?: string;
    versionNumber?: number;
    markCurrent?: boolean;
  }) =>
    request<{ id: string; code: string; displayCode: string; title: string; type: string; status: string }>(
      "/api/v1/quality/documents",
      { method: "POST", body: JSON.stringify(body) }
    ),

  getQualityDocument: (code: string) =>
    request<import("./types/quality").QualityDocumentDetail>(`/api/v1/quality/documents/${encodeURIComponent(code)}`),

  getQualityDocumentListPg01R01: () =>
    request<{ code: string; title: string; generatedAtUtc: string; recordVersion: number | null; rows: Array<Record<string, unknown>> }>(
      "/api/v1/quality/records/pg01-r01"
    ),

  getQualityDocumentListPg01R02: () =>
    request<import("./types/quality").QualityExternalDocumentList>(
      "/api/v1/quality/records/pg01-r02"
    ),

  uploadQualityExternalOriginal: async (code: string, file: File) => {
    const form = new FormData();
    form.append("file", file);
    const token = localStorage.getItem("leal_token");
    const tenantId = localStorage.getItem("leal_tenant_id");
    const headers: Record<string, string> = {};
    if (token) headers.Authorization = `Bearer ${token}`;
    if (tenantId) headers["X-Tenant-Id"] = tenantId;
    const response = await fetch(`/api/v1/quality/documents/${encodeURIComponent(code)}/external-original`, {
      method: "POST", headers, body: form
    });
    if (!response.ok) throw new Error(await errorBody(response) || `Error (${response.status})`);
    return response.json() as Promise<{ id: string; fileName: string }>;
  },

  listQualityMc01R01: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      rows: import("./types/quality").QualityConfidentialityCommitment[];
    }>("/api/v1/quality/records/mc01-r01"),

  createQualityMc01R01: (body: {
    personName: string;
    personEmail?: string;
    personRole?: string;
    organization?: string;
    signedAt?: string;
    signedFileId?: string;
    notes?: string;
    personUserId?: string;
  }) =>
    request<import("./types/quality").QualityConfidentialityCommitment>("/api/v1/quality/records/mc01-r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  cancelQualityMc01R01: (id: string) =>
    request<import("./types/quality").QualityConfidentialityCommitment>(
      `/api/v1/quality/records/mc01-r01/${id}`,
      { method: "DELETE" }
    ),

  listQualityMc01R02: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      rows: import("./types/quality").QualityConfidentialityCommitment[];
    }>("/api/v1/quality/records/mc01-r02"),

  createQualityMc01R02: (body: {
    personName: string;
    personEmail?: string;
    personRole?: string;
    organization?: string;
    signedAt?: string;
    signedFileId?: string;
    notes?: string;
    personUserId?: string;
  }) =>
    request<import("./types/quality").QualityConfidentialityCommitment>("/api/v1/quality/records/mc01-r02", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  cancelQualityMc01R02: (id: string) =>
    request<import("./types/quality").QualityConfidentialityCommitment>(
      `/api/v1/quality/records/mc01-r02/${id}`,
      { method: "DELETE" }
    ),

  listQualityMc01R03: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      recordVersion?: number | null;
      rows: import("./types/quality").QualityIndicator[];
    }>("/api/v1/quality/records/mc01-r03"),

  createQualityIndicator: (body: {
    name: string;
    objective?: string;
    formula?: string;
    targetValue?: number;
    targetUnit?: string;
    direction?: string;
    responsible?: string;
    frequency?: string;
    actions?: string;
    followUp?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityIndicator>("/api/v1/quality/records/mc01-r03", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityIndicator: (
    id: string,
    body: {
      name?: string;
      objective?: string;
      formula?: string;
      targetValue?: number;
      targetUnit?: string;
      direction?: string;
      responsible?: string;
      frequency?: string;
      actions?: string;
      followUp?: string;
      notes?: string;
      status?: string;
    }
  ) =>
    request<import("./types/quality").QualityIndicator>(`/api/v1/quality/records/mc01-r03/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  deactivateQualityIndicator: (id: string) =>
    request<import("./types/quality").QualityIndicator>(`/api/v1/quality/records/mc01-r03/${id}`, {
      method: "DELETE"
    }),

  createQualityIndicatorValue: (
    indicatorId: string,
    body: { period: string; value: number; notes?: string; recordedBy?: string }
  ) =>
    request<import("./types/quality").QualityIndicatorValue>(
      `/api/v1/quality/records/mc01-r03/${indicatorId}/values`,
      { method: "POST", body: JSON.stringify(body) }
    ),

  deleteQualityIndicatorValue: (indicatorId: string, valueId: string) =>
    request<void>(`/api/v1/quality/records/mc01-r03/${indicatorId}/values/${valueId}`, {
      method: "DELETE"
    }),

  listQualityMc01R05: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      rows: import("./types/quality").QualityInstitutionalNote[];
    }>("/api/v1/quality/records/mc01-r05"),

  createQualityMc01R05: (body: {
    subject: string;
    body?: string;
    issuedBy?: string;
    audience?: string;
    issuedAt?: string;
    fileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityInstitutionalNote>("/api/v1/quality/records/mc01-r05", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  cancelQualityMc01R05: (id: string) =>
    request<import("./types/quality").QualityInstitutionalNote>(
      `/api/v1/quality/records/mc01-r05/${id}`,
      { method: "DELETE" }
    ),

  listQualityPg11R01: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      rows: import("./types/quality").QualityMethodValidation[];
    }>("/api/v1/quality/records/pg11-r01"),

  createQualityPg11R01: (body: {
    methodCode: string;
    title: string;
    summary?: string;
    validatedBy?: string;
    validatedAt?: string;
    result?: string;
    fileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityMethodValidation>("/api/v1/quality/records/pg11-r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  cancelQualityPg11R01: (id: string) =>
    request<import("./types/quality").QualityMethodValidation>(
      `/api/v1/quality/records/pg11-r01/${id}`,
      { method: "DELETE" }
    ),

  listQualityPg03R01: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      overdueOpen?: number;
      rows: import("./types/quality").QualityComplaint[];
    }>("/api/v1/quality/records/pg03-r01"),

  getQualityComplaint: (id: string) =>
    request<import("./types/quality").QualityComplaint>(`/api/v1/quality/records/pg03-r01/${id}`),

  createQualityComplaint: (body: {
    partyName: string;
    description: string;
    receivedAt?: string;
    channel?: string;
    partyContact?: string;
    responsible?: string;
    evidenceFileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityComplaint>("/api/v1/quality/records/pg03-r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityComplaint: (
    id: string,
    body: {
      channel?: string;
      partyName?: string;
      partyContact?: string;
      description?: string;
      isValid?: boolean;
      validatedAt?: string;
      validationNotes?: string;
      investigation?: string;
      actions?: string;
      responsible?: string;
      communicatedAt?: string;
      closedAt?: string;
      linkedNonConformityId?: string;
      evidenceFileId?: string;
      notes?: string;
      status?: string;
    }
  ) =>
    request<import("./types/quality").QualityComplaint>(`/api/v1/quality/records/pg03-r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityComplaint: (id: string) =>
    request<import("./types/quality").QualityComplaint>(`/api/v1/quality/records/pg03-r01/${id}`, {
      method: "DELETE"
    }),

  listQualityPg07R01: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      overdueOpen?: number;
      rows: import("./types/quality").QualityNonConformity[];
    }>("/api/v1/quality/records/pg07-r01"),

  getQualityNonConformity: (id: string) =>
    request<import("./types/quality").QualityNonConformity>(`/api/v1/quality/records/pg07-r01/${id}`),

  createQualityNonConformity: (body: {
    kind: string;
    description: string;
    detectedAt?: string;
    origin?: string;
    immediateAction?: string;
    impactOnPreviousResults?: boolean;
    customerNotified?: boolean;
    responsible?: string;
    dueDate?: string;
    probability?: number;
    impact?: number;
    controls?: string;
    sourceComplaintId?: string;
    evidenceFileId?: string;
    notes?: string;
    treatmentDecision?: string;
    treatmentRationale?: string;
  }) =>
    request<import("./types/quality").QualityNonConformity>("/api/v1/quality/records/pg07-r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityNonConformity: (
    id: string,
    body: {
      kind?: string;
      origin?: string;
      detectedAt?: string;
      description?: string;
      immediateAction?: string;
      impactOnPreviousResults?: boolean;
      customerNotified?: boolean;
      rootCauseMethod?: string;
      rootCause?: string;
      correctiveAction?: string;
      responsible?: string;
      dueDate?: string;
      newDueDate?: string;
      effectivenessCheck?: string;
      effectivenessResult?: string;
      closedAt?: string;
      status?: string;
      probability?: number;
      impact?: number;
      controls?: string;
      residualLevel?: number;
      treatmentDecision?: string;
      treatmentRationale?: string;
      evidenceFileId?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityNonConformity>(`/api/v1/quality/records/pg07-r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  addQualityPg07Action: (id: string, body: {
    cause: string; action: string; responsible?: string; implementationDate: string;
  }) => request<import("./types/quality").QualityNonConformity>(
    `/api/v1/quality/records/pg07-r01/${id}/actions`, { method: "POST", body: JSON.stringify(body) }),

  updateQualityPg07Action: (id: string, actionId: string, body: {
    action: string; responsible?: string; implementationDate: string;
  }) => request<import("./types/quality").QualityNonConformity>(
    `/api/v1/quality/records/pg07-r01/${id}/actions/${actionId}`, { method: "PUT", body: JSON.stringify(body) }),

  evaluateQualityPg07Action: (id: string, actionId: string, body: {
    result: "Pending" | "Effective" | "NotEffective"; check?: string;
  }) => request<import("./types/quality").QualityNonConformity>(
    `/api/v1/quality/records/pg07-r01/${id}/actions/${actionId}/evaluate`, { method: "POST", body: JSON.stringify(body) }),

  cancelQualityNonConformity: (id: string) =>
    request<import("./types/quality").QualityNonConformity>(`/api/v1/quality/records/pg07-r01/${id}`, {
      method: "DELETE"
    }),

  listQualityPg04: () =>
    request<{
      code: string;
      title: string;
      recordKind?: string;
      generatedAtUtc: string;
      openCount?: number;
      rows: import("./types/quality").QualityInternalAudit[];
    }>("/api/v1/quality/records/pg04"),

  getQualityInternalAudit: (id: string) =>
    request<import("./types/quality").QualityInternalAudit>(`/api/v1/quality/records/pg04/${id}`),

  createQualityInternalAudit: (body: {
    programYear: number;
    plannedDate?: string;
    scope: string;
    criteria?: string;
    auditor: string;
    auditee?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityInternalAudit>("/api/v1/quality/records/pg04", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityInternalAudit: (
    id: string,
    body: {
      programYear?: number;
      plannedDate?: string;
      executedDate?: string;
      scope?: string;
      criteria?: string;
      auditor?: string;
      auditee?: string;
      planFileId?: string;
      reportFileId?: string;
      checklistFileId?: string;
      status?: "Planned" | "Done";
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityInternalAudit>(`/api/v1/quality/records/pg04/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityInternalAudit: (id: string) =>
    request<import("./types/quality").QualityInternalAudit>(`/api/v1/quality/records/pg04/${id}`, {
      method: "DELETE"
    }),

  getQualityPg06Summary: () =>
    request<import("./types/quality").QualityPg06Summary>("/api/v1/quality/records/pg06"),

  listQualityPg06R01: () =>
    request<{
      code: string;
      title: string;
      openCount?: number;
      rows: import("./types/quality").QualityTrainingPlanItem[];
    }>("/api/v1/quality/records/pg06/r01"),

  createQualityTraining: (body: {
    programYear: number;
    topic: string;
    plannedDate?: string;
    targetRoles?: string;
    interveningPersonnel?: string;
    trainingType?: "Internal" | "External";
    notes?: string;
  }) =>
    request<import("./types/quality").QualityTrainingPlanItem>("/api/v1/quality/records/pg06/r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityTraining: (
    id: string,
    body: {
      programYear?: number;
      topic?: string;
      targetRoles?: string;
    interveningPersonnel?: string;
    trainingType?: "Internal" | "External";
      plannedDate?: string;
      doneDate?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityTrainingPlanItem>(`/api/v1/quality/records/pg06/r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityTraining: (id: string) =>
    request<import("./types/quality").QualityTrainingPlanItem>(`/api/v1/quality/records/pg06/r01/${id}`, {
      method: "DELETE"
    }),

  listQualityPg06R02: () =>
    request<{
      code: string;
      title: string;
      rows: import("./types/quality").QualityPersonnelAuthorization[];
    }>("/api/v1/quality/records/pg06/r02"),

  getQualityPersonnelAuthorization: (id: string) =>
    request<import("./types/quality").QualityPersonnelAuthorization>(`/api/v1/quality/records/pg06/r02/${id}`),

  createQualityPersonnelAuthorization: (body: {
    userId: string;
    personName: string;
    method: string;
    trainingActions?: string;
    trainingStartDate?: string;
    validFrom?: string;
    trainingEvidence?: string;
    supervisedBy?: string;
    evidenceFileId?: string;
  }) =>
    request<import("./types/quality").QualityPersonnelAuthorization>("/api/v1/quality/records/pg06/r02", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityPersonnelAuthorization: (
    id: string,
    body: {
      personName?: string;
      method?: string;
      trainingActions?: string;
      trainingStartDate?: string;
      validFrom?: string;
      trainingEvidence?: string;
      supervisedBy?: string;
      evidenceFileId?: string;
      status?: string;
    }
  ) =>
    request<import("./types/quality").QualityPersonnelAuthorization>(`/api/v1/quality/records/pg06/r02/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  authorizeQualityPersonnel: (
    id: string,
    body?: { authorizedAt?: string; validFrom?: string; trainingActions?: string }
  ) =>
    request<import("./types/quality").QualityPersonnelAuthorization>(
      `/api/v1/quality/records/pg06/r02/${id}/authorize`,
      { method: "POST", body: JSON.stringify(body || {}) }
    ),

  cancelQualityPersonnelAuthorization: (id: string) =>
    request<import("./types/quality").QualityPersonnelAuthorization>(`/api/v1/quality/records/pg06/r02/${id}`, {
      method: "DELETE"
    }),

  listQualityPg06R03: () =>
    request<{
      code: string;
      title: string;
      rows: import("./types/quality").QualityCompetenceReview[];
    }>("/api/v1/quality/records/pg06/r03"),

  createQualityCompetenceReview: (body: {
    userId: string;
    personName: string;
    reviewYear: number;
    evaluator?: string;
    technicalScore?: number;
    personalScore?: number;
    conclusions?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityCompetenceReview>("/api/v1/quality/records/pg06/r03", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityCompetenceReview: (
    id: string,
    body: {
      personName?: string;
      reviewYear?: number;
      evaluator?: string;
      technicalScore?: number;
      personalScore?: number;
      conclusions?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityCompetenceReview>(`/api/v1/quality/records/pg06/r03/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityCompetenceReview: (id: string) =>
    request<import("./types/quality").QualityCompetenceReview>(`/api/v1/quality/records/pg06/r03/${id}`, {
      method: "DELETE"
    }),

  listQualityPg06R04: () =>
    request<{
      code: string;
      title: string;
      rows: import("./types/quality").QualityRoleAssignment[];
    }>("/api/v1/quality/records/pg06/r04"),

  createQualityRoleAssignment: (body: {
    role: string;
    userId: string;
    personName: string;
    since?: string;
    until?: string;
    substituteUserId?: string;
    substituteName?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityRoleAssignment>("/api/v1/quality/records/pg06/r04", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityRoleAssignment: (
    id: string,
    body: {
      role?: string;
      personName?: string;
      substituteUserId?: string;
      substituteName?: string;
      since?: string;
      until?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityRoleAssignment>(`/api/v1/quality/records/pg06/r04/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityRoleAssignment: (id: string) =>
    request<import("./types/quality").QualityRoleAssignment>(`/api/v1/quality/records/pg06/r04/${id}`, {
      method: "DELETE"
    }),

  getQualityPg05Summary: () =>
    request<import("./types/quality").QualityPg05Summary>("/api/v1/quality/records/pg05"),

  listQualityPg05R01: () =>
    request<{
      code: string;
      title: string;
      draftCount?: number;
      approvedCount?: number;
      rows: import("./types/quality").QualitySupplierEvaluation[];
    }>("/api/v1/quality/records/pg05/r01"),

  getQualitySupplierEvaluation: (id: string) =>
    request<import("./types/quality").QualitySupplierEvaluation>(`/api/v1/quality/records/pg05/r01/${id}`),

  createQualityPg05R01: (body: {
    supplierId: string;
    supplierName: string;
    supplierDocument?: string;
    serviceScope?: string;
    evaluatedAt?: string;
    criteria: import("./types/quality").QualitySupplierCriterion[];
    criteriaNotes?: string;
    strengths?: string;
    weaknesses?: string;
    validUntil?: string;
    evidenceFileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualitySupplierEvaluation>("/api/v1/quality/records/pg05/r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityPg05R01: (
    id: string,
    body: {
      supplierName?: string;
      supplierDocument?: string;
      serviceScope?: string;
      evaluatedAt?: string;
      criteria?: import("./types/quality").QualitySupplierCriterion[];
      criteriaNotes?: string;
      strengths?: string;
      weaknesses?: string;
      approvedBy?: string;
      approvedAt?: string;
      validUntil?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualitySupplierEvaluation>(`/api/v1/quality/records/pg05/r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityPg05R01: (id: string) =>
    request<import("./types/quality").QualitySupplierEvaluation>(`/api/v1/quality/records/pg05/r01/${id}`, {
      method: "DELETE"
    }),

  listQualityPg05R02: () =>
    request<{
      code: string;
      title: string;
      rows: import("./types/quality").QualityEnabledSupplierRow[];
    }>("/api/v1/quality/records/pg05/r02"),

  listQualityPg05R03: () =>
    request<{
      code: string;
      title: string;
      draftCount?: number;
      rows: import("./types/quality").QualitySupplierPerformanceReview[];
    }>("/api/v1/quality/records/pg05/r03"),

  createQualityPg05R03: (body: {
    supplierId: string;
    supplierName: string;
    evaluationId?: string;
    period?: string;
    reviewDate?: string;
    criteria: import("./types/quality").QualitySupplierCriterion[];
    comments?: string;
    reviewedBy?: string;
    evidenceFileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualitySupplierPerformanceReview>("/api/v1/quality/records/pg05/r03", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityPg05R03: (
    id: string,
    body: {
      supplierName?: string;
      evaluationId?: string;
      period?: string;
      reviewDate?: string;
      criteria?: import("./types/quality").QualitySupplierCriterion[];
      comments?: string;
      reviewedBy?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualitySupplierPerformanceReview>(`/api/v1/quality/records/pg05/r03/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityPg05R03: (id: string) =>
    request<import("./types/quality").QualitySupplierPerformanceReview>(`/api/v1/quality/records/pg05/r03/${id}`, {
      method: "DELETE"
    }),

  listQualityPg08R01: () =>
    request<{
      code: string;
      title: string;
      draftCount?: number;
      completedCount?: number;
      rows: import("./types/quality").QualityManagementReview[];
    }>("/api/v1/quality/records/pg08-r01"),

  getQualityManagementReview: (id: string) =>
    request<import("./types/quality").QualityManagementReview>(`/api/v1/quality/records/pg08-r01/${id}`),

  createQualityManagementReview: (body: {
    programYear: number;
    reviewDate?: string;
    attendees?: string;
    inputsNotes?: string;
    decisions?: string;
    actions?: string;
    followUp?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityManagementReview>("/api/v1/quality/records/pg08-r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityManagementReview: (
    id: string,
    body: {
      programYear?: number;
      reviewDate?: string;
      attendees?: string;
      inputsNotes?: string;
      decisions?: string;
      actions?: string;
      followUp?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityManagementReview>(`/api/v1/quality/records/pg08-r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  refreshQualityManagementReviewInputs: (id: string) =>
    request<import("./types/quality").QualityManagementReview>(
      `/api/v1/quality/records/pg08-r01/${id}/refresh-inputs`,
      { method: "POST" }
    ),

  cancelQualityManagementReview: (id: string) =>
    request<import("./types/quality").QualityManagementReview>(`/api/v1/quality/records/pg08-r01/${id}`, {
      method: "DELETE"
    }),

  listQualityPg09R03: () =>
    request<{
      code: string;
      title: string;
      draftCount?: number;
      receivedCount?: number;
      averageOverall?: number | null;
      rows: import("./types/quality").QualitySatisfactionSurvey[];
    }>("/api/v1/quality/records/pg09-r03"),

  getQualitySatisfactionSurvey: (id: string) =>
    request<import("./types/quality").QualitySatisfactionSurvey>(`/api/v1/quality/records/pg09-r03/${id}`),

  createQualitySatisfactionSurvey: (body: {
    customerName: string;
    surveyDate?: string;
    calibrationReportId?: string;
    certificateNumber?: string;
    customerId?: string;
    channel?: string;
    scorePunctuality?: number | null;
    scoreQuality?: number | null;
    scoreCommunication?: number | null;
    scoreOverall?: number | null;
    comments?: string;
    answersJson?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualitySatisfactionSurvey>("/api/v1/quality/records/pg09-r03", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualitySatisfactionSurvey: (
    id: string,
    body: {
      customerName?: string;
      surveyDate?: string;
      calibrationReportId?: string | null;
      certificateNumber?: string;
      customerId?: string | null;
      channel?: string;
      scorePunctuality?: number | null;
      scoreQuality?: number | null;
      scoreCommunication?: number | null;
      scoreOverall?: number | null;
      comments?: string;
      answersJson?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualitySatisfactionSurvey>(`/api/v1/quality/records/pg09-r03/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualitySatisfactionSurvey: (id: string) =>
    request<import("./types/quality").QualitySatisfactionSurvey>(`/api/v1/quality/records/pg09-r03/${id}`, {
      method: "DELETE"
    }),

  getQualityPg14Summary: () =>
    request<import("./types/quality").QualityPg14Summary>("/api/v1/quality/records/pg14"),

  listQualityPg14R04: () =>
    request<import("./types/quality").QualityPg14R04Response>("/api/v1/quality/records/pg14-r04"),

  listQualityPg14R03: () =>
    request<import("./types/quality").QualityPg14R03Response>("/api/v1/quality/records/pg14-r03"),

  listQualityEquipment: () =>
    request<{
      code: string;
      title: string;
      rows: import("./types/quality").QualityEquipment[];
    }>("/api/v1/quality/records/pg14/equipment"),

  getQualityEquipment: (id: string) =>
    request<import("./types/quality").QualityEquipment>(`/api/v1/quality/records/pg14/equipment/${id}`),

  createQualityEquipment: (body: {
    kind: string;
    code?: string;
    description?: string;
    brand?: string;
    model?: string;
    serialNumber?: string;
    plate?: string;
    parentEquipmentId?: string;
    fleetVehicleId?: string;
    location?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityEquipment>("/api/v1/quality/records/pg14/equipment", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityEquipment: (
    id: string,
    body: {
      kind?: string;
      description?: string;
      brand?: string;
      model?: string;
      serialNumber?: string;
      plate?: string;
      parentEquipmentId?: string | null;
      fleetVehicleId?: string | null;
      location?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityEquipment>(`/api/v1/quality/records/pg14/equipment/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  retireQualityEquipment: (id: string) =>
    request<import("./types/quality").QualityEquipment>(`/api/v1/quality/records/pg14/equipment/${id}`, {
      method: "DELETE"
    }),

  listQualityPg14R05: () =>
    request<{
      code: string;
      title: string;
      draftCount?: number;
      completedCount?: number;
      policy?: { intervalMonths: number; alertDays: number; referenceMassKg: number };
      schedule?: { weightId: string; code: string; mass?: string | null; isReferenceMass: boolean; lastDate?: string | null; nextDate?: string | null; status: "ok" | "due_soon" | "overdue" }[];
      rows: import("./types/quality").QualityIntermediateCheck[];
    }>("/api/v1/quality/records/pg14/r05"),

  getQualityIntermediateCheck: (id: string) =>
    request<import("./types/quality").QualityIntermediateCheck>(`/api/v1/quality/records/pg14/r05/${id}`),

  createQualityIntermediateCheck: (body: {
    checkDate?: string;
    weightUsed?: string;
    instrument?: string;
    equipmentId?: string;
    readings?: string;
    targetWeightId?: string;
    masterWeightId?: string;
    comparatorResolution?: number;
    readingA1?: number;
    readingB1?: number;
    readingB2?: number;
    readingA2?: number;
    result?: string;
    responsible?: string;
    evidenceFileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityIntermediateCheck>("/api/v1/quality/records/pg14/r05", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityIntermediateCheck: (
    id: string,
    body: {
      checkDate?: string;
      weightUsed?: string;
      instrument?: string;
      equipmentId?: string | null;
      readings?: string;
      targetWeightId?: string;
      masterWeightId?: string;
      comparatorResolution?: number;
      readingA1?: number;
      readingB1?: number;
      readingB2?: number;
      readingA2?: number;
      result?: string;
      responsible?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityIntermediateCheck>(`/api/v1/quality/records/pg14/r05/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityIntermediateCheck: (id: string) =>
    request<import("./types/quality").QualityIntermediateCheck>(`/api/v1/quality/records/pg14/r05/${id}`, {
      method: "DELETE"
    }),

  listQualityPg14R06: (year: number) =>
    request<{
      code: string;
      title: string;
      programYear: number;
      years: number[];
      activeCount?: number;
      overdueCount?: number;
      rows: import("./types/quality").QualityMaintenancePlanItem[];
    }>(`/api/v1/quality/records/pg14/r06?year=${year}`),

  getQualityMaintenancePlanItem: (id: string) =>
    request<import("./types/quality").QualityMaintenancePlanItem>(`/api/v1/quality/records/pg14/r06/${id}`),

  createQualityMaintenancePlanItem: (body: {
    equipmentId: string;
    assetSource: string;
    activity: string;
    /** Mes de la primera ejecución: desde ahí se programan 24 meses según la frecuencia. */
    firstDate: string;
    frequency?: string;
    responsible?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityMaintenancePlanItem>("/api/v1/quality/records/pg14/r06", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityMaintenancePlanItem: (
    id: string,
    body: {
      activity?: string;
      year?: number;
      month?: number;
      monthValue?: "-" | "P" | "R";
      frequency?: string;
      responsible?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityMaintenancePlanItem>(`/api/v1/quality/records/pg14/r06/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  listCalibrationCertificates: () =>
    request<{ rows: import("./types/quality").QualityCalibrationCertificate[]; missing: { number: string; laboratory: string; calibrationDate?: string | null; expirationDate?: string | null; assets: number }[] }>(
      "/api/v1/quality/records/pg17/certificates"),
  getCalibrationCertificate: (number: string) =>
    request<import("./types/quality").QualityCalibrationCertificate>(`/api/v1/quality/records/pg17/certificates/by-number/${encodeURIComponent(number)}`),
  saveCalibrationCertificate: (body: { number: string; laboratory?: string; calibrationDate?: string | null; expirationDate?: string | null; fileId?: string | null; notes?: string }) =>
    request<{ id: string; number: string }>("/api/v1/quality/records/pg17/certificates", { method: "POST", body: JSON.stringify(body) }),
  deleteCalibrationCertificate: (id: string) =>
    request<void>(`/api/v1/quality/records/pg17/certificates/${id}`, { method: "DELETE" }),

  cancelQualityMaintenancePlanItem: (id: string) =>
    request<import("./types/quality").QualityMaintenancePlanItem>(`/api/v1/quality/records/pg14/r06/${id}`, {
      method: "DELETE"
    }),

  listQualityEquipmentLogEntries: (params?: { assetSource?: string; assetId?: string }) => {
    const q = new URLSearchParams();
    if (params?.assetSource) q.set("assetSource", params.assetSource);
    if (params?.assetId) q.set("assetId", params.assetId);
    const qs = q.toString();
    return request<import("./types/quality").QualityEquipmentLogListResponse>(
      `/api/v1/quality/records/pg14/r01${qs ? `?${qs}` : ""}`
    );
  },

  getQualityEquipmentLogEntry: (id: string) =>
    request<import("./types/quality").QualityEquipmentLogEntry>(`/api/v1/quality/records/pg14/r01/${id}`),

  createQualityEquipmentLogEntry: (body: {
    assetSource: string;
    assetId: string;
    kind: string;
    eventDate?: string;
    assetCode?: string;
    assetDescription?: string;
    description?: string;
    certificateNumber?: string;
    verdict?: string;
    approvedByTechnicalDirector?: boolean;
    responsible?: string;
    evidenceFileId?: string;
    notes?: string;
  }) =>
    request<import("./types/quality").QualityEquipmentLogEntry>("/api/v1/quality/records/pg14/r01", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  updateQualityEquipmentLogEntry: (
    id: string,
    body: {
      eventDate?: string;
      kind?: string;
      description?: string;
      certificateNumber?: string;
      verdict?: string;
      approvedByTechnicalDirector?: boolean;
      responsible?: string;
      evidenceFileId?: string;
      status?: string;
      notes?: string;
    }
  ) =>
    request<import("./types/quality").QualityEquipmentLogEntry>(`/api/v1/quality/records/pg14/r01/${id}`, {
      method: "PUT",
      body: JSON.stringify(body)
    }),

  cancelQualityEquipmentLogEntry: (id: string) =>
    request<import("./types/quality").QualityEquipmentLogEntry>(`/api/v1/quality/records/pg14/r01/${id}`, {
      method: "DELETE"
    }),

  syncQualityEquipmentLogCalibrations: () =>
    request<{ created: number; skipped: number }>("/api/v1/quality/records/pg14/r01/sync-calibrations", {
      method: "POST"
    }),

  uploadQualityFile: async (file: File, role: "Published" | "Source" = "Published") => {
    const form = new FormData();
    form.append("file", file);
    form.append("role", role);
    const normalToken = typeof window !== "undefined" ? localStorage.getItem("leal_token") : null;
    const tenantId = typeof window !== "undefined" ? localStorage.getItem("leal_tenant_id") : null;
    const headers: Record<string, string> = {};
    if (normalToken) headers.Authorization = `Bearer ${normalToken}`;
    if (tenantId) headers["X-Tenant-Id"] = tenantId;
    const response = await fetch("/api/v1/quality/files", { method: "POST", headers, body: form });
    if (!response.ok) {
      const text = await errorBody(response);
      throw new Error(text || `Error (${response.status})`);
    }
    return response.json() as Promise<{ id: string; fileName: string; role: string; sha256: string }>;
  },

  attachQualityFile: (code: string, version: number, body: { fileId: string; role?: "Published" | "Source" }) =>
    request<import("./types/quality").QualityDocumentDetail["versions"][number]>(
      `/api/v1/quality/documents/${encodeURIComponent(code)}/versions/${version}/attach`,
      { method: "POST", body: JSON.stringify(body) }
    ),

  updateQualityVersion: (
    code: string,
    version: number,
    body: {
      changeSummary?: string;
      elaboratedBy?: string;
      elaboratedAt?: string;
      reviewedBy?: string;
      reviewedAt?: string;
      approvedBy?: string;
      approvedAt?: string;
      effectiveFrom?: string;
    }
  ) =>
    request<import("./types/quality").QualityDocumentDetail["versions"][number]>(
      `/api/v1/quality/documents/${encodeURIComponent(code)}/versions/${version}`,
      { method: "PATCH", body: JSON.stringify(body) }
    ),

  createQualityVersion: (
    code: string,
    body: {
      changeSummary?: string;
      elaboratedBy?: string;
      elaboratedAt?: string;
      publishedFileId?: string;
      sourceFileId?: string;
    }
  ) =>
    request<import("./types/quality").QualityDocumentDetail["versions"][number]>(
      `/api/v1/quality/documents/${encodeURIComponent(code)}/versions`,
      { method: "POST", body: JSON.stringify(body) }
    ),

  approveQualityVersion: (
    code: string,
    version: number,
    body?: { approvedBy?: string; approvedAt?: string; reviewedBy?: string }
  ) =>
    request<import("./types/quality").QualityDocumentDetail["versions"][number]>(
      `/api/v1/quality/documents/${encodeURIComponent(code)}/versions/${version}/approve`,
      { method: "POST", body: JSON.stringify(body ?? {}) }
    ),

  /** URL cruda (sin auth). Preferir downloadQualityFile para navegador. */
  downloadQualityFileUrl: (id: string) => `/api/v1/quality/files/${id}`,

  downloadQualityFile: async (id: string): Promise<{ blob: Blob; fileName: string }> => {
    const normalToken = typeof window !== "undefined" ? localStorage.getItem("leal_token") : null;
    const tenantId = typeof window !== "undefined" ? localStorage.getItem("leal_tenant_id") : null;
    const headers: Record<string, string> = {};
    if (normalToken) headers.Authorization = `Bearer ${normalToken}`;
    if (tenantId) headers["X-Tenant-Id"] = tenantId;
    const response = await fetch(`/api/v1/quality/files/${id}`, { headers });
    if (!response.ok) {
      const text = await errorBody(response);
      throw new Error(text || `Error al descargar (${response.status})`);
    }
    const blob = await response.blob();
    const disposition = response.headers.get("Content-Disposition") || "";
    const match = /filename\*?=(?:UTF-8''|")?([^\";]+)/i.exec(disposition);
    const fileName = match ? decodeURIComponent(match[1].replace(/"/g, "")) : `quality-${id}`;
    return { blob, fileName };
  },

  openQualityFile: async (id: string, mode: "open" | "download" = "open") => {
    const { blob, fileName } = await api.downloadQualityFile(id);
    const url = URL.createObjectURL(blob);
    if (mode === "download") {
      const a = document.createElement("a");
      a.href = url;
      a.download = fileName;
      document.body.appendChild(a);
      a.click();
      a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 30_000);
      return;
    }
    window.open(url, "_blank", "noopener,noreferrer");
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  }
};

