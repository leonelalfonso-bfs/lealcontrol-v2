import { Navigate, Route, Routes, useLocation, useParams } from "react-router-dom";
import { Suspense, useEffect, useState, type ReactNode } from "react";
import { api } from "./api/client";
import { useAuth } from "./context/AuthContext";
import { usePermissions } from "./context/PermissionsContext";
import { usePresentationMode } from "./context/PresentationModeContext";
import { tenantTitle } from "./utils/tenantLabel";
import { ProtectedRoute } from "./components/ProtectedRoute";
import { useCommunicationsBrowserNotifications } from "./hooks/useCommunicationsBrowserNotifications";
import {
  AccountFormPage,
  AccountingDashboardPage,
  AccountingHelpPage,
  VatBooksPage,
  JournalBookPage,
  FixedAssetsPage,
  InflationAdjustmentPage,
  AccountingStudyPortalPage,
  BankReconciliationPage,
  CalibrationReportFormPage,
  TruckScaleReportPage,
  TruckScaleReportPrintPage,
  MetrologySignatoriesPage,
  MetrologyHelpPage,
  CalibrationReportPrintPage,
  CalibrationReportsPage,
  CashFlowPage,
  ChartOfAccountsPage,
  ChequePortfolioPage,
  CollectionReceiptsWorkspacePage,
  CrmHelpPage,
  CurrentAccountsPage,
  CustomerDetailPage,
  CustomerFormPage,
  CustomersPage,
  DirectoryHelpPage,
  DirectoryPage,
  CommunicationsSettingsPage,
  MyNoticesPage,
  FleetPeoplePage,
  FleetPersonPage,
  DocumentTemplatesPage,
  EmployeeFormPage,
  EmployeesListPage,
  PeoplePage,
  ChangeHistoryPage,
  DocumentNumbersPage,
  HrContractorsPage,
  HrDocumentTypesPage,
  HrTrainingsPage,
  HrPlantAccessPage,
  HrPlantAccessOrderPage,
  ExecutiveDashboardPage,
  FinanceAccountsPage,
  FinanceConceptsPage,
  FinanceHelpPage,
  FinancePage,
  FinanceReconciliationPage,
  FinanceWithholdingsPage,
  FinanceWithholdingCertificatePage,
  FinanceSufferedTaxesPage,
  FinancePaymentBatchesPage,
  FinanceInvestmentFundsPage,
  FinanceWalletsPage,
  FinanceExpenseReportPage,
  FinanceExpenseReportPrintPage,
  FleetFuelLogsPage,
  FleetHelpPage,
  PlantAccessPacketPage,
  CompanyDocumentsPage,
  FleetMaintenancePage,
  FleetCostsPage,
  ServiceOrdersPage,
  ServiceOrderPage,
  ServiceAgendaPage,
  ServiceOrderReportPage,
  ConfigurationHelpPage,
  FleetVehicleFormPage,
  FleetVehiclesListPage,
  GeneralLedgerPage,
  GrainContractDetailPage,
  GrainContractFormPage,
  GrainContractsPage,
  GrainDeliveriesPage,
  GrainFixationsPage,
  GrainPositionPage,
  GrainsDashboardPage,
  HoyPage,
  HumanResourcesDashboardPage,
  HumanResourcesHelpPage,
  InboxPage,
  InventoryHelpPage,
  InventoryPage,
  InvoiceFormPage,
  InvoicePrintPage,
  InvoicesPage,
  JournalEntriesPage,
  JournalEntryFormPage,
  JournalTemplateFormPage,
  JournalTemplatesPage,
  LandingPage,
  LeadsPage,
  LoginPage,
  MetrologyDashboardPage,
  MetrologyScopePage,
  MetrologyEquipmentFormPage,
  MetrologyEquipmentPage,
  MetrologyInstrumentFormPage,
  MetrologyInstrumentsPage,
  QualityDashboardPage,
  QualityHelpPage,
  QualityDocumentDetailPage,
  QualityDocumentsPage,
  QualityMc01R01Page,
  QualityMc01R02Page,
  QualityMc01R03Page,
  QualityMc01R03PrintPage,
  QualityMc01R05Page,
  QualityPg11R01Page,
  QualityPg03R01Page,
  QualityComplaintPrintPage,
  QualityPg07R01Page,
  QualityNonConformityPrintPage,
  QualityPg04Page,
  QualityInternalAuditPrintPage,
  QualityPg05Page,
  QualitySupplierEvaluationPrintPage,
  QualityPg06Page,
  QualityPersonnelAuthorizationPrintPage,
  QualityPg08R01Page,
  QualityManagementReviewPrintPage,
  QualityPg09R03Page,
  QualitySatisfactionSurveyPrintPage,
  QualityPg14Page,
  QualityTraceabilityPage,
  QualityIntermediateCheckPrintPage,
  QualityMaintenancePlanPrintPage,
  QualityEquipmentLogPrintPage,
  QualityPg14ListPrintPage,
  QualityMaintenanceProgramPrintPage,
  QualityRecordsHubPage,
  QualityLinkedItPage,
  QualityPg01R01Page,
  QualityInternalDocumentsPrintPage,
  QualityPg01R02Page,
  QualityExternalDocumentsPrintPage,
  OpportunitiesPage,
  OpportunityDetailPage,
  OrderDetailPage,
  OrderPrintPage,
  OrderFormPage,
  OrdersPage,
  OrgChartPage,
  OrganizationPositionFormPage,
  PaymentOrderFormPage,
  PaymentOrderPrintPage,
  PaymentOrdersPage,
  PayrollListPage,
  PayrollSettingsPage,
  PayrollRunPage,
  WorkCertificatePrintPage,
  PayrollConceptsPage,
  VacationsPage,
  PayslipPrintPage,
  AgreementsPage,
  AgreementDetailPage,
  PositionJobDescriptionPage,
  ProcedureManualFormPage,
  ProcedureManualsPage,
  ProductFormPage,
  ProductionCostsPage,
  ProductionFlowPage,
  ProductionHelpPage,
  ProductionOrderDetailPage,
  ProductionOrdersPage,
  ProductionPage,
  ProductionReportsPage,
  ProductionSetupPage,
  ProductionVariantsPage,
  ProductsPage,
  PurchaseArcaImportPage,
  PurchaseHelpPage,
  PurchaseInvoiceFormPage,
  PurchaseInvoicePrintPage,
  PurchaseInvoicesPage,
  PurchaseOrderFormPage,
  PurchaseOrderPrintPage,
  PurchaseOrdersPage,
  PurchaseReceptionFormPage,
  PurchaseReceptionsPage,
  PurchaseReportsPage,
  PurchaseRequestDetailPage,
  PurchaseRequestFormPage,
  PurchaseRequestsPage,
  PurchasesDashboardPage,
  QuoteFormPage,
  QuotePrintPage,
  HistoricalQuotesPage,
  HistoricalQuoteDetailPage,
  QuotesPage,
  RemitoFormPage,
  ReceiptPrintPage,
  RemitoPrintPage,
  RemitosPage,
  RemitoReturnsPage,
  ReplyTemplatesPage,
  ReportsPage,
  SalesDashboardPage,
  SalesHelpPage,
  SettingsPage,
  StandardWeightFormPage,
  StandardWeightsPage,
  StandardWeightsPrintPage,
  StyleShowcasePage,
  SuperAdminDashboardPage,
  SuperAdminDemoRequestsPage,
  SuperAdminLoginPage,
  SuperAdminPlansPage,
  SuperAdminSettingsPage,
  SuperAdminTenantsPage,
  SuppliersPage,
  TrialBalancePage,
  ChunkLoadErrorBoundary
} from "./app/lazyPages";
import { AppShell } from "./components/shell/AppShell";
import { RedirectKeepingQuery } from "./components/RedirectKeepingQuery";
import { DEVELOPMENT_ACCESS, resolveActiveModule, resolveAllowedModuleIds, visibleModules } from "./app/moduleRegistry";

/** Pantallas de Ventas que también consulta quien hace el trabajo. */
const SERVICE_WORK_PATHS = ["/ventas/agenda", "/ventas/ordenes-servicio"];

function PageFallback() {
  return (
    <div style={{ padding: 40, textAlign: "center", color: "var(--lc-ink-2, #64748b)" }}>
      Cargando…
    </div>
  );
}

/** Choferes y técnicos pasaron de Flota a RRHH: la dirección vieja con id lleva a la nueva. */
function FleetPersonRedirect() {
  const { id } = useParams();
  return <Navigate to={`/rrhh/choferes-tecnicos/${id ?? ""}`} replace />;
}

function ServiceOrderRedirect() {
  const rest = useParams()["*"];
  return <RedirectKeepingQuery to={`/ventas/ordenes-servicio${rest ? `/${rest}` : ""}`} />;
}

function QuoteSavedRedirect() {
  const { id } = useParams();
  return <Navigate to={`/presupuestos/${id}/imprimir`} replace />;
}

function withPageSuspense(node: ReactNode) {
  return (
    <ChunkLoadErrorBoundary>
      <Suspense fallback={<PageFallback />}>{node}</Suspense>
    </ChunkLoadErrorBoundary>
  );
}

export function App() {
  const location = useLocation();
  const { user, tenant, availableTenants, switchTenant, logout } = useAuth();
  const {
    active: presentationActive,
    loading: presentationLoading,
    start: startPresentation,
    end: endPresentation
  } = usePresentationMode();

  const [companyLogo, setCompanyLogo] = useState<string | null>(null);
  const [companyName, setCompanyName] = useState("Empresa");
  const [exitPresentationOpen, setExitPresentationOpen] = useState(false);
  const [exitPassword, setExitPassword] = useState("");
  const [exitError, setExitError] = useState<string | null>(null);
  const [communicationsEnabled, setCommunicationsEnabled] = useState(false);

  useEffect(() => {
    let mounted = true;
    const refresh = () => {
      void api.getPublicFeatures()
        .then((features) => { if (mounted) setCommunicationsEnabled(features.communicationsInboxEnabled); })
        .catch(() => { if (mounted) setCommunicationsEnabled(false); });
    };
    refresh();
    window.addEventListener("focus", refresh);
    window.addEventListener("communications-feature-changed", refresh);
    return () => {
      mounted = false;
      window.removeEventListener("focus", refresh);
      window.removeEventListener("communications-feature-changed", refresh);
    };
  }, []);

  useEffect(() => {
    if (!user || !tenant?.id) return;
    void api
      .getCompanySettings()
      .then((settings) => {
        setCompanyLogo(settings.logoUrl || null);
        setCompanyName(settings.tradeName || settings.legalName || "Empresa");
      })
      .catch(() => undefined);
  }, [user, tenant?.id]);

  const activeCompanyName = (companyName && companyName !== "Empresa" ? companyName : null)
    || (tenant ? tenantTitle(tenant) : companyName);

  const userRole = user?.role || "Comercial";
  // Los módulos visibles salen de los permisos del servidor (perfil + excepciones), que se
  // actualizan sin volver a iniciar sesión; mientras cargan, de lo que trajo el login.
  const { permissions } = usePermissions();
  const allowedModuleIds = resolveAllowedModuleIds(
    userRole,
    permissions ? JSON.stringify(permissions.allowedModules.length ? permissions.allowedModules : ["none"]) : user?.allowedModulesJson,
    communicationsEnabled
  ).filter((id) => id !== "administracion" || !permissions || permissions.isSuperAdmin || permissions.modules.administration !== "None");

  // Quien no vende pero hace el trabajo (Flota o Metrología) ve de Ventas solo la agenda y las órdenes, para consultar.
  const seesOnlyServiceWork = !allowedModuleIds.includes("ventas") && (allowedModuleIds.includes("flota") || allowedModuleIds.includes("metrologia"));

  const allMods = visibleModules(DEVELOPMENT_ACCESS);
  // Datos sensibles: sin "importes" no hay Finanzas ni Contabilidad; sin "costos", ni Compras ni
  // costos de fabricación; sin "sueldos", no hay liquidaciones (el servidor igual los rechaza).
  const sensitive = permissions && !permissions.isSuperAdmin ? permissions.sensitive : null;
  const hiddenModules = new Set<string>([
    ...(sensitive && !sensitive.amounts ? ["finanzas", "contabilidad"] : []),
    ...(sensitive && !sensitive.costs ? ["compras"] : [])
  ]);
  const hiddenItems = new Set<string>([
    ...(sensitive && !sensitive.costs ? ["/produccion/costos"] : []),
    ...(sensitive && !sensitive.salaries ? ["/rrhh/liquidaciones", "/rrhh/sueldos/configuracion", "/rrhh/sueldos/conceptos", "/rrhh/convenios"] : [])
  ]);
  const modules = allMods
    .filter((m) => m.id === "inicio" || allowedModuleIds.includes(m.id) || (m.id === "ventas" && seesOnlyServiceWork))
    .map((m) => (m.id === "ventas" && seesOnlyServiceWork
      ? { ...m, defaultPath: SERVICE_WORK_PATHS[0], items: m.items.filter((item) => SERVICE_WORK_PATHS.includes(item.path)) }
      : m))
    .filter((m) => !hiddenModules.has(m.id))
    .map((m) => (m.items.some((item) => hiddenItems.has(item.path)) ? { ...m, items: m.items.filter((item) => !hiddenItems.has(item.path)) } : m))
    .filter((m) => !presentationActive || m.id === "inicio" || m.id === "calidad" || m.id === "metrologia");
  const activeModule = resolveActiveModule(location.pathname, DEVELOPMENT_ACCESS);
  const activeModuleId = activeModule.id;
  const hasCommunications = !!user && allowedModuleIds.includes("comunicaciones") && !presentationActive;
  const canTogglePresentation =
    !!user && (allowedModuleIds.includes("calidad") || activeModuleId === "calidad" || activeModuleId === "metrologia");
  useCommunicationsBrowserNotifications(hasCommunications);
  const [communicationsUnread, setCommunicationsUnread] = useState(0);
  useEffect(() => {
    if (!hasCommunications) {
      setCommunicationsUnread(0);
      return;
    }
    const loadUnread = () => {
      void api.getCommunicationsNotificationSummary()
        .then((summary) => setCommunicationsUnread((summary.unreadTotal || 0) + (summary.needsResponseCount || 0)))
        .catch(() => setCommunicationsUnread(0));
    };
    loadUnread();
    const interval = window.setInterval(loadUnread, 30000);
    return () => window.clearInterval(interval);
  }, [hasCommunications]);

  if (location.pathname === "/login") {
    return withPageSuspense(<LoginPage />);
  }

  if (location.pathname === "/landing" || location.pathname === "/demo") {
    return withPageSuspense(<LandingPage />);
  }

  if (location.pathname.startsWith("/superadmin")) {
    if (location.pathname === "/superadmin/login") {
      return withPageSuspense(<SuperAdminLoginPage />);
    }
    if (location.pathname === "/superadmin/tenants") {
      return withPageSuspense(<SuperAdminTenantsPage />);
    }
    if (location.pathname === "/superadmin/planes") {
      return withPageSuspense(<SuperAdminPlansPage />);
    }
    if (location.pathname === "/superadmin/demos") {
      return withPageSuspense(<SuperAdminDemoRequestsPage />);
    }
    if (location.pathname === "/superadmin/configuracion") {
      return withPageSuspense(<SuperAdminSettingsPage />);
    }
    return withPageSuspense(<SuperAdminDashboardPage />);
  }

  return (
    <ProtectedRoute>
      <>
      <AppShell
        modules={modules}
        activeModule={activeModule}
        allowedModuleIds={allowedModuleIds}
        companyName={activeCompanyName}
        companyLogo={companyLogo}
        tenant={tenant}
        availableTenants={availableTenants}
        onSwitchTenant={(id) => switchTenant(id)}
        userId={user?.id ?? ""}
        userName={user?.fullName ?? ""}
        userRole={user?.role ?? ""}
        onLogout={logout}
        hasCommunications={hasCommunications}
        communicationsUnread={communicationsUnread}
        presentation={{
          canToggle: canTogglePresentation,
          active: presentationActive,
          loading: presentationLoading,
          onToggle: () => {
            if (presentationActive) {
              setExitError(null);
              setExitPassword("");
              setExitPresentationOpen(true);
            } else {
              void startPresentation().catch((err) => window.alert(err instanceof Error ? err.message : String(err)));
            }
          }
        }}
      >
          <main className="main">
            <ChunkLoadErrorBoundary>
            <Suspense fallback={<PageFallback />}>
            <Routes>
              {/* Style Showcase & Theme Preview */}
              <Route path="/estilos" element={<StyleShowcasePage />} />

              {/* Main Executive ERP Dashboard */}
              <Route path="/" element={<ExecutiveDashboardPage />} />

              {/* CRM & Directory Routes */}
              <Route path="/crm" element={<HoyPage />} />
              <Route path="/directorio" element={<DirectoryPage />} />
              <Route path="/directorio/ayuda" element={<DirectoryHelpPage />} />
              <Route path="/clientes" element={<CustomersPage />} />
              <Route path="/clientes/nuevo" element={<CustomerFormPage />} />
              <Route path="/clientes/:id" element={<CustomerDetailPage />} />
              <Route path="/clientes/:id/editar" element={<CustomerFormPage />} />
              <Route path="/prospectos" element={<LeadsPage />} />
              <Route path="/oportunidades" element={<OpportunitiesPage />} />
              <Route path="/oportunidades/:id" element={<OpportunityDetailPage />} />
              <Route path="/crm/ayuda" element={<CrmHelpPage />} />

              {/* Sales & Commercial Routes */}
              <Route path="/ventas" element={<SalesDashboardPage />} />
              <Route path="/productos" element={<ProductsPage />} />
              <Route path="/productos/nuevo" element={<ProductFormPage />} />
              <Route path="/productos/:id/editar" element={<ProductFormPage />} />
              <Route path="/presupuestos" element={<QuotesPage />} />
              <Route path="/presupuestos/historicos" element={<HistoricalQuotesPage />} />
              <Route path="/presupuestos/historicos/:id" element={<HistoricalQuoteDetailPage />} />
              <Route path="/presupuestos/nuevo" element={<QuoteFormPage />} />
              <Route path="/presupuestos/:id/editar" element={<QuoteFormPage />} />
              <Route path="/presupuestos/:id/imprimir" element={<QuotePrintPage />} />
              <Route path="/presupuestos/:id" element={<QuoteSavedRedirect />} />
              <Route path="/pedidos" element={<OrdersPage />} />
              <Route path="/pedidos/nuevo" element={<OrderFormPage />} />
              <Route path="/pedidos/:id" element={<OrderDetailPage />} />
              <Route path="/pedidos/:id/imprimir" element={<OrderPrintPage />} />
              <Route path="/pedidos/:id/editar" element={<OrderFormPage />} />
              <Route path="/remitos" element={<RemitosPage />} />
              <Route path="/remitos/nuevo" element={<RemitoFormPage />} />
              <Route path="/remitos/:id/imprimir" element={<RemitoPrintPage />} />
              <Route path="/remitos/:id/devoluciones" element={<RemitoReturnsPage />} />
              <Route path="/facturas" element={<InvoicesPage />} />
              <Route path="/facturas/nueva" element={<InvoiceFormPage />} />
              <Route path="/facturas/:id/imprimir" element={<InvoicePrintPage />} />
              <Route path="/ventas/ayuda" element={<SalesHelpPage />} />

              {/* Purchases Module Routes */}
              <Route path="/compras" element={<PurchasesDashboardPage />} />
              <Route path="/compras/reportes" element={<PurchaseReportsPage />} />
              <Route path="/compras/ayuda" element={<PurchaseHelpPage />} />
              <Route path="/compras/solicitudes" element={<PurchaseRequestsPage />} />
              <Route path="/compras/solicitudes/nueva" element={<PurchaseRequestFormPage />} />
              <Route path="/compras/solicitudes/:id" element={<PurchaseRequestDetailPage />} />
              <Route path="/compras/ordenes" element={<PurchaseOrdersPage />} />
              <Route path="/compras/ordenes/nueva" element={<PurchaseOrderFormPage />} />
              <Route path="/compras/ordenes/:id/imprimir" element={<PurchaseOrderPrintPage />} />
              <Route path="/compras/recepciones" element={<PurchaseReceptionsPage />} />
              <Route path="/compras/recepciones/nueva" element={<PurchaseReceptionFormPage />} />
              <Route path="/compras/facturas" element={<PurchaseInvoicesPage />} />
              <Route path="/compras/facturas/nueva" element={<PurchaseInvoiceFormPage />} />
              <Route path="/compras/facturas/:id" element={<PurchaseInvoicePrintPage />} />
              <Route path="/compras/facturas/:id/imprimir" element={<PurchaseInvoicePrintPage />} />
              <Route path="/compras/arca" element={<PurchaseArcaImportPage />} />

              {/* Inventory & Suppliers Routes */}
              <Route path="/proveedores" element={<SuppliersPage />} />
              <Route path="/proveedores/nuevo" element={<CustomerFormPage />} />
              <Route path="/inventario" element={<InventoryPage />} />
              <Route path="/inventario/ayuda" element={<InventoryHelpPage />} />
              <Route path="/produccion" element={<ProductionPage />} />
              <Route path="/produccion/ayuda" element={<ProductionHelpPage />} />
              <Route path="/produccion/flujo" element={<ProductionFlowPage />} />
              <Route path="/produccion/variantes" element={<ProductionVariantsPage />} />
              <Route path="/produccion/costos" element={<ProductionCostsPage />} />
              <Route path="/produccion/reportes" element={<ProductionReportsPage />} />
              <Route path="/produccion/rutas" element={<ProductionSetupPage />} />
              <Route path="/produccion/centros" element={<ProductionSetupPage />} />
              <Route path="/produccion/ordenes" element={<ProductionOrdersPage />} />
              <Route path="/produccion/ordenes/:id" element={<ProductionOrderDetailPage />} />
              <Route path="/finanzas" element={<FinancePage />} />
              <Route path="/finanzas/bancos" element={<FinanceAccountsPage />} />
              <Route path="/finanzas/conciliacion" element={<FinanceReconciliationPage />} />
              <Route path="/finanzas/retenciones" element={<FinanceWithholdingsPage />} />
              <Route path="/finanzas/sufridas" element={<FinanceSufferedTaxesPage />} />
              <Route path="/finanzas/lotes-de-pago" element={<FinancePaymentBatchesPage />} />
              <Route path="/finanzas/fondos" element={<FinanceInvestmentFundsPage />} />
              <Route path="/finanzas/billeteras" element={<FinanceWalletsPage />} />
              <Route path="/finanzas/rendiciones/:id" element={<FinanceExpenseReportPage />} />
              <Route path="/finanzas/rendiciones/:id/imprimir" element={<FinanceExpenseReportPrintPage />} />
              <Route path="/finanzas/retenciones/:id/certificado" element={<FinanceWithholdingCertificatePage />} />
              <Route path="/finanzas/conceptos" element={<FinanceConceptsPage />} />
              <Route path="/finanzas/echeqs" element={<ChequePortfolioPage />} />
              <Route path="/finanzas/cobranzas/:id/imprimir" element={<ReceiptPrintPage />} />
              <Route path="/finanzas/cobranzas" element={<CollectionReceiptsWorkspacePage />} />
              <Route path="/finanzas/pagos" element={<PaymentOrdersPage />} />
              <Route path="/finanzas/pagos/nueva" element={<PaymentOrderFormPage />} />
              <Route path="/finanzas/ordenes-pago/nuevo" element={<PaymentOrderFormPage />} />
              <Route path="/finanzas/ordenes-pago/nueva" element={<PaymentOrderFormPage />} />
              <Route path="/finanzas/pagos/:id/imprimir" element={<PaymentOrderPrintPage />} />

              <Route path="/finanzas/cuenta-corriente" element={<CurrentAccountsPage />} />
              <Route path="/finanzas/cashflow" element={<CashFlowPage />} />
              <Route path="/finanzas/ayuda" element={<FinanceHelpPage />} />

              {/* Human Resources & Payroll Routes */}
              <Route path="/rrhh" element={<HumanResourcesDashboardPage />} />
              <Route path="/rrhh/organigrama" element={<OrgChartPage />} />
              <Route path="/rrhh/organigrama/puestos/nuevo" element={<OrganizationPositionFormPage />} />
              <Route path="/rrhh/organigrama/puestos/:id" element={<OrganizationPositionFormPage />} />
              <Route path="/rrhh/organigrama/puestos/:id/descripcion" element={<PositionJobDescriptionPage />} />
              <Route path="/rrhh/manuales" element={<ProcedureManualsPage />} />
              <Route path="/rrhh/manuales/nuevo" element={<ProcedureManualFormPage />} />
              <Route path="/rrhh/manuales/:id" element={<ProcedureManualFormPage />} />
              <Route path="/rrhh/empleados" element={<EmployeesListPage />} />
              <Route path="/rrhh/personas" element={<PeoplePage />} />
              <Route path="/rrhh/contratados" element={<HrContractorsPage key="contratados" />} />
              <Route path="/rrhh/recibos-firmados" element={<HrContractorsPage key="recibos" receipts />} />
              <Route path="/rrhh/capacitaciones" element={<HrTrainingsPage />} />
              <Route path="/rrhh/ingresos-planta" element={<HrPlantAccessPage />} />
              <Route path="/rrhh/ingresos-planta/:orderId" element={<HrPlantAccessOrderPage />} />
              <Route path="/rrhh/tipos-documento" element={<HrDocumentTypesPage />} />
              <Route path="/rrhh/choferes-tecnicos" element={<FleetPeoplePage />} />
              <Route path="/rrhh/choferes-tecnicos/:id" element={<FleetPersonPage />} />
              <Route path="/rrhh/empleados/nuevo" element={<EmployeeFormPage />} />
              <Route path="/rrhh/empleados/:id" element={<EmployeeFormPage />} />
              <Route path="/rrhh/liquidaciones" element={<PayrollListPage />} />
              <Route path="/rrhh/liquidaciones/:id" element={<PayrollRunPage />} />
              <Route path="/rrhh/liquidaciones/:id/recibos/:pid" element={<PayslipPrintPage />} />
              <Route path="/rrhh/liquidaciones/:id/certificado" element={<WorkCertificatePrintPage />} />
              <Route path="/rrhh/sueldos/configuracion" element={<PayrollSettingsPage />} />
              <Route path="/rrhh/sueldos/conceptos" element={<PayrollConceptsPage />} />
              <Route path="/rrhh/vacaciones" element={<VacationsPage />} />
              <Route path="/rrhh/convenios" element={<AgreementsPage />} />
              <Route path="/rrhh/convenios/:id" element={<AgreementDetailPage />} />
              <Route path="/rrhh/ayuda" element={<HumanResourcesHelpPage />} />

              {/* Fleet Management Routes */}
              <Route path="/flota" element={<FleetVehiclesListPage />} />
              <Route path="/flota/vehiculos/nuevo" element={<FleetVehicleFormPage />} />
              <Route path="/flota/vehiculos/:id" element={<FleetVehicleFormPage />} />
              {/* Choferes y técnicos son personas: viven en RRHH. Direcciones viejas de Flota. */}
              <Route path="/flota/personas" element={<Navigate to="/rrhh/choferes-tecnicos" replace />} />
              <Route path="/flota/personas/:id" element={<FleetPersonRedirect />} />
              <Route path="/flota/mantenimiento" element={<FleetMaintenancePage />} />
              <Route path="/flota/combustible" element={<FleetFuelLogsPage />} />
              <Route path="/flota/costos" element={<FleetCostsPage />} />
              <Route path="/ventas/agenda" element={<ServiceAgendaPage />} />
              <Route path="/ventas/ordenes-servicio" element={<ServiceOrdersPage />} />
              <Route path="/ventas/ordenes-servicio/nueva" element={<ServiceOrderPage />} />
              <Route path="/ventas/ordenes-servicio/:id" element={<ServiceOrderPage />} />
              <Route path="/ventas/ordenes-servicio/:id/informe" element={<ServiceOrderReportPage />} />
              {/* Hasta diciembre de 2026 eran de Flota: los enlaces viejos siguen andando. */}
              <Route path="/flota/agenda" element={<RedirectKeepingQuery to="/ventas/agenda" />} />
              <Route path="/flota/ordenes/*" element={<ServiceOrderRedirect />} />
              <Route path="/flota/ayuda" element={<FleetHelpPage />} />
              <Route path="/rrhh/legajo-ingreso-planta" element={<PlantAccessPacketPage />} />
              <Route path="/rrhh/documentacion-empresa" element={<CompanyDocumentsPage />} />

              {/* Grains & Agriculture Brokerage Routes */}
              <Route path="/cereales" element={<GrainsDashboardPage />} />
              <Route path="/cereales/contratos" element={<GrainContractsPage />} />
              <Route path="/cereales/contratos/nuevo" element={<GrainContractFormPage />} />
              <Route path="/cereales/contratos/:id" element={<GrainContractDetailPage />} />
              <Route path="/cereales/fijaciones" element={<GrainFixationsPage />} />
              <Route path="/cereales/entregas" element={<GrainDeliveriesPage />} />
              <Route path="/cereales/posicion" element={<GrainPositionPage />} />

              {/* Accounting & Fiscal Routes */}
              <Route path="/contabilidad" element={<AccountingDashboardPage />} />
              <Route path="/contabilidad/modelos" element={<JournalTemplatesPage />} />
              <Route path="/contabilidad/modelos/nuevo" element={<JournalTemplateFormPage />} />
              <Route path="/contabilidad/modelos/:id" element={<JournalTemplateFormPage />} />
              <Route path="/contabilidad/plan-cuentas" element={<ChartOfAccountsPage />} />
              <Route path="/contabilidad/plan-cuentas/nuevo" element={<AccountFormPage />} />
              <Route path="/contabilidad/plan-cuentas/:id" element={<AccountFormPage />} />
              <Route path="/contabilidad/asientos" element={<JournalEntriesPage />} />
              <Route path="/contabilidad/asientos/nuevo" element={<JournalEntryFormPage />} />
              <Route path="/contabilidad/asientos/:id" element={<JournalEntryFormPage />} />
              <Route path="/contabilidad/mayor" element={<GeneralLedgerPage />} />
              <Route path="/contabilidad/sumas-saldos" element={<TrialBalancePage />} />
              <Route path="/contabilidad/conciliacion" element={<BankReconciliationPage />} />
              <Route path="/contabilidad/portal-estudio" element={<AccountingStudyPortalPage />} />
              <Route path="/contabilidad/ajuste-inflacion" element={<InflationAdjustmentPage />} />
              <Route path="/contabilidad/bienes-de-uso" element={<FixedAssetsPage />} />
              <Route path="/contabilidad/libro-diario" element={<JournalBookPage />} />
              <Route path="/contabilidad/libros-iva" element={<VatBooksPage />} />
              <Route path="/contabilidad/ayuda" element={<AccountingHelpPage />} />

              {/* Metrology & Quality Professional Routes */}
              <Route path="/metrologia" element={<MetrologyDashboardPage />} />
              <Route path="/metrologia/alcance" element={<MetrologyScopePage />} />
              <Route path="/metrologia/equipos" element={<MetrologyEquipmentPage />} />
              <Route path="/metrologia/equipos/nuevo" element={<MetrologyEquipmentFormPage />} />
              <Route path="/metrologia/equipos/:id" element={<MetrologyEquipmentFormPage />} />
              <Route path="/metrologia/patrones" element={<StandardWeightsPage />} />
              <Route path="/metrologia/patrones/nuevo" element={<StandardWeightFormPage />} />
              <Route path="/metrologia/patrones/imprimir" element={<StandardWeightsPrintPage />} />
              <Route path="/metrologia/patrones/:id" element={<StandardWeightFormPage />} />
              <Route path="/metrologia/instrumentos" element={<MetrologyInstrumentsPage />} />
              <Route path="/metrologia/instrumentos/nuevo" element={<MetrologyInstrumentFormPage />} />
              <Route path="/metrologia/instrumentos/:id" element={<MetrologyInstrumentFormPage />} />
              <Route path="/metrologia/ensayos/nuevo" element={<CalibrationReportFormPage />} />
              <Route path="/metrologia/informes/camionera/nuevo" element={<TruckScaleReportPage />} />
              <Route path="/metrologia/ayuda" element={<MetrologyHelpPage />} />
              <Route path="/metrologia/informes/camionera/:id/imprimir" element={<TruckScaleReportPrintPage />} />
              <Route path="/metrologia/firmas" element={<MetrologySignatoriesPage />} />
              <Route path="/metrologia/informes/camionera/:id" element={<TruckScaleReportPage />} />
              <Route path="/metrologia/informes" element={<CalibrationReportsPage />} />
              <Route path="/metrologia/informes/:id/imprimir" element={<CalibrationReportPrintPage />} />

              <Route path="/calidad" element={<QualityDashboardPage />} />
              <Route path="/calidad/ayuda" element={<QualityHelpPage />} />
              <Route path="/calidad/documentos" element={<QualityDocumentsPage />} />
              <Route path="/calidad/documentos/:code" element={<QualityDocumentDetailPage />} />
              <Route path="/calidad/registros" element={<QualityRecordsHubPage />} />
              <Route path="/calidad/registros/pg01-r01" element={<QualityPg01R01Page />} />
              <Route path="/calidad/registros/pg01-r01/pdf" element={<QualityInternalDocumentsPrintPage />} />
              <Route path="/calidad/registros/pg01-r02" element={<QualityPg01R02Page />} />
              <Route path="/calidad/registros/pg01-r02/pdf" element={<QualityExternalDocumentsPrintPage />} />
              <Route path="/calidad/registros/mc01-r01" element={<QualityMc01R01Page />} />
              <Route path="/calidad/registros/mc01-r02" element={<QualityMc01R02Page />} />
              <Route path="/calidad/registros/indicadores" element={<QualityMc01R03Page />} />
              <Route path="/calidad/registros/mc01-r03" element={<QualityMc01R03Page />} />
              <Route path="/calidad/registros/mc01-r03/pdf" element={<QualityMc01R03PrintPage />} />
              <Route path="/calidad/registros/mc01-r05" element={<QualityMc01R05Page />} />
              <Route path="/calidad/registros/pg11-r01" element={<QualityPg11R01Page />} />
              <Route path="/calidad/registros/quejas" element={<QualityPg03R01Page />} />
              <Route path="/calidad/registros/pg03-r01" element={<QualityPg03R01Page />} />
              <Route path="/calidad/registros/quejas/:id/pdf" element={<QualityComplaintPrintPage />} />
              <Route path="/calidad/registros/nc" element={<QualityPg07R01Page />} />
              <Route path="/calidad/registros/pg07-r01" element={<QualityPg07R01Page />} />
              <Route path="/calidad/registros/nc/:id/pdf" element={<QualityNonConformityPrintPage />} />
              <Route path="/calidad/registros/auditorias" element={<QualityPg04Page />} />
              <Route path="/calidad/registros/pg04" element={<QualityPg04Page />} />
              <Route path="/calidad/registros/auditorias/:id/pdf" element={<QualityInternalAuditPrintPage />} />
              <Route path="/calidad/registros/proveedores" element={<QualityPg05Page />} />
              <Route path="/calidad/registros/pg05" element={<QualityPg05Page />} />
              <Route path="/calidad/registros/proveedores/:id/pdf" element={<QualitySupplierEvaluationPrintPage />} />
              <Route path="/calidad/registros/personal" element={<QualityPg06Page />} />
              <Route path="/calidad/registros/pg06" element={<QualityPg06Page />} />
              <Route path="/calidad/registros/personal/autorizacion/:id/pdf" element={<QualityPersonnelAuthorizationPrintPage />} />
              <Route path="/calidad/registros/revision-direccion" element={<QualityPg08R01Page />} />
              <Route path="/calidad/registros/pg08-r01" element={<QualityPg08R01Page />} />
              <Route path="/calidad/registros/revision-direccion/:id/pdf" element={<QualityManagementReviewPrintPage />} />
              <Route path="/calidad/registros/encuestas" element={<QualityPg09R03Page />} />
              <Route path="/calidad/registros/pg09-r03" element={<QualityPg09R03Page />} />
              <Route path="/calidad/registros/encuestas/:id/pdf" element={<QualitySatisfactionSurveyPrintPage />} />
              <Route path="/calidad/registros/equipos" element={<QualityPg14Page />} />
              <Route path="/calidad/trazabilidad" element={<QualityTraceabilityPage />} />
              <Route path="/calidad/registros/pg14" element={<QualityPg14Page />} />
              <Route path="/calidad/registros/equipos/r06/pdf" element={<QualityMaintenanceProgramPrintPage />} />
              <Route path="/calidad/registros/equipos/:record/pdf" element={<QualityPg14ListPrintPage />} />
              <Route path="/calidad/registros/equipos/verificacion/:id/pdf" element={<QualityIntermediateCheckPrintPage />} />
              <Route path="/calidad/registros/equipos/mantenimiento/:id/pdf" element={<QualityMaintenancePlanPrintPage />} />
              <Route path="/calidad/registros/equipos/hoja-vida/:source/:assetId/pdf" element={<QualityEquipmentLogPrintPage />} />
              <Route path="/calidad/registros/it/:itCode/:record" element={<QualityLinkedItPage />} />

              {/* Reports & Settings Routes */}
              <Route path="/reportes" element={<ReportsPage />} />
              <Route path="/mi-perfil/avisos" element={<MyNoticesPage />} />
              <Route path="/configuracion" element={<SettingsPage section="general" />} />
              <Route path="/configuracion/arca" element={<SettingsPage section="arca" />} />
              <Route path="/configuracion/bancos" element={<SettingsPage section="banks" />} />
              <Route path="/configuracion/documentos" element={<DocumentTemplatesPage />} />
              <Route path="/configuracion/comunicaciones" element={<CommunicationsSettingsPage messagingEnabled={communicationsEnabled && hasCommunications} />} />
              <Route path="/configuracion/usuarios" element={<SettingsPage section="users" />} />
              <Route path="/configuracion/personas" element={<PeoplePage />} />
              <Route path="/configuracion/numeracion" element={<DocumentNumbersPage />} />
              <Route path="/configuracion/historial" element={<ChangeHistoryPage />} />
              <Route path="/configuracion/respaldo" element={<SettingsPage section="backup" />} />
              {/* Direcciones viejas: el retorno de OAuth del correo puede traer ?oauth=… */}
              <Route path="/configuracion/plantillas" element={<RedirectKeepingQuery to="/configuracion/documentos" />} />
              <Route path="/configuracion/correo" element={<RedirectKeepingQuery to="/configuracion/comunicaciones" />} />
              <Route path="/configuracion/ayuda" element={<ConfigurationHelpPage />} />
              <Route path="/comunicaciones" element={communicationsEnabled && hasCommunications ? <InboxPage /> : <Navigate to="/" replace />} />
              <Route path="/comunicaciones/canales" element={<Navigate to="/configuracion/comunicaciones?canal=mensajeria" replace />} />
              <Route path="/comunicaciones/plantillas" element={communicationsEnabled && hasCommunications ? <ReplyTemplatesPage /> : <Navigate to="/" replace />} />
            </Routes>
            </Suspense>
            </ChunkLoadErrorBoundary>
          </main>
      </AppShell>

        {exitPresentationOpen && (
          <div className="modal-backdrop" role="presentation" onClick={() => setExitPresentationOpen(false)}>
            <div
              className="card pad"
              role="dialog"
              aria-modal="true"
              style={{ maxWidth: 420, margin: "12vh auto", background: "var(--lc-surface)" }}
              onClick={(e) => e.stopPropagation()}
            >
              <h3 style={{ marginTop: 0 }}>Salir del modo presentación</h3>
              <p className="muted" style={{ fontSize: 13 }}>
                Por seguridad, reingresá tu contraseña. Así el auditor no puede desactivar el modo solo.
              </p>
              <label style={{ display: "block", fontSize: 13, marginBottom: 4 }}>Contraseña</label>
              <input
                type="password"
                value={exitPassword}
                onChange={(e) => setExitPassword(e.target.value)}
                autoFocus
                style={{ width: "100%", marginBottom: 8 }}
                onKeyDown={(e) => {
                  if (e.key === "Enter") {
                    void endPresentation(exitPassword)
                      .then(() => {
                        setExitPresentationOpen(false);
                        setExitPassword("");
                      })
                      .catch((err) => setExitError(err instanceof Error ? err.message : String(err)));
                  }
                }}
              />
              {exitError && <p style={{ color: "#b91c1c", fontSize: 13 }}>{exitError}</p>}
              <div style={{ display: "flex", gap: 8, justifyContent: "flex-end", marginTop: 12 }}>
                <button type="button" className="btn ghost" onClick={() => setExitPresentationOpen(false)}>
                  Cancelar
                </button>
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={presentationLoading || !exitPassword}
                  onClick={() => {
                    void endPresentation(exitPassword)
                      .then(() => {
                        setExitPresentationOpen(false);
                        setExitPassword("");
                      })
                      .catch((err) => setExitError(err instanceof Error ? err.message : String(err)));
                  }}
                >
                  Salir
                </button>
              </div>
            </div>
          </div>
        )}
      </>
    </ProtectedRoute>
  );
}
