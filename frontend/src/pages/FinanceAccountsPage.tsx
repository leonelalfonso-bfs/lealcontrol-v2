import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { fileToBase64, fileToText } from "../lib/files";
import { api } from "../api/client";
import { Modal } from "../components/ui/Modal";
import { ResetStatementModal } from "../components/finance/ResetStatementModal";
import { TreasuryResetModal } from "../components/finance/TreasuryResetModal";
import { useCan } from "../context/PermissionsContext";
import type { ReceivedCheque } from "../api/types/finance";
import { LinkPendingModal } from "../components/finance/LinkPendingModal";
import { useAuth } from "../context/AuthContext";
import { exportToExcel, type ExcelColumn } from "../components/ExcelTools";

import { askReason } from "../lib/askReason";
import { MovementLinks, linkText } from "../components/finance/MovementLinks";
import type { MovementLink } from "../api/types";
import { todayAr, addDaysAr, monthRangeAr, businessDate } from "../lib/dates";
type Account = {
  id: string;
  name: string;
  currency: string;
  type: string;
  bookingMode?: string;
  balance: number;
  isActive: boolean;
};

type Concept = {
  id: string;
  code: string;
  name: string;
  direction: string;
  usableIn?: string;
  isActive: boolean;
};

type Movement = {
  id: string;
  operationDateUtc: string;
  description: string;
  externalReference?: string;
  kind: string;
  amount: number;
  currency: string;
  reportedBalance?: number;
  systemBalance: number;
  difference?: number;
  conceptId?: string;
  conceptName?: string;
  classificationStatus?: string | number;
  reconciliationStatus?: string | number;
  origin?: string;
  linkedEntityId?: string | null;
  transferId?: string | null;
  links: MovementLink[];
};

const money = (n: number, c = "ARS") =>
  new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);

const statusLabel: Record<string, string> = {
  Confirmed: "Confirmado",
  Suggested: "Sugerido",
  Identified: "Identificado",
  PendingIdentification: "Pendiente",
  Imported: "Pendiente",
  Excluded: "Excluido"
};

const isConfirmedStatus = (s?: string | number) =>
  s === "Confirmed" || s === 4 || String(s) === "4";
const isSuggestedStatus = (s?: string | number) =>
  s === "Suggested" || s === 1 || String(s) === "1";
const isReconciledStatus = (s?: string | number) =>
  s === "Reconciled" || s === 2 || String(s) === "2";
const isExcludedStatus = (s?: string | number) =>
  s === "Excluded" || s === 3 || String(s) === "3";
/** Confirmado con un concepto que no lleva recibo ni orden de pago (gasto, impuesto…): no canceló ninguna factura. */
const isClosedAlone = (m: Movement) => isExcludedStatus(m.reconciliationStatus) && m.links.length === 0;
const isCreditKind = (k?: string | number) =>
  k === "Credit" || k === 0 || String(k) === "0";

function parseMovementDetails(description: string) {
  if (!description) return { mainDesc: "Movimiento", titular: "", cuit: "", extra: "" };
  const parts = description.split(" · ");
  const mainDesc = parts[0] || description;
  let titular = "";
  let cuit = "";
  let extra = "";

  for (let i = 1; i < parts.length; i++) {
    const p = parts[i];
    if (p.startsWith("Titular: ")) {
      titular = p.replace("Titular: ", "").trim();
    } else if (p.startsWith("CUIT: ")) {
      cuit = p.replace("CUIT: ", "").trim();
    } else if (p.startsWith("Canal: ") || p.startsWith("CBU: ")) {
      extra += (extra ? " · " : "") + p;
    } else {
      extra += (extra ? " · " : "") + p;
    }
  }

  return { mainDesc, titular, cuit, extra };
}

export function FinanceAccountsPage() {
  // Vincular o desvincular un cheque pide Finanzas en nivel Aprobar.
  const canApprove = useCan("finance", "Approve");
  const navigate = useNavigate();
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [concepts, setConcepts] = useState<Concept[]>([]);
  const [selectedAccount, setSelectedAccount] = useState<Account | null>(null);
  const [movements, setMovements] = useState<Movement[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [loadingMovements, setLoadingMovements] = useState(false);
  const [actionBusy, setActionBusy] = useState<string | null>(null);

  // Selection state for inline concept dropdowns: movementId -> conceptId
  const [inlineConcepts, setInlineConcepts] = useState<Record<string, string>>({});

  // Modal for rule creation & advanced classification
  const [modalMovement, setModalMovement] = useState<Movement | null>(null);
  const [resetOpen, setResetOpen] = useState(false);
  const [treasuryResetOpen, setTreasuryResetOpen] = useState(false);
  const { user } = useAuth();
  const isAdmin = user?.role === "Admin" || user?.role === "Administrador";
  const [modalConceptId, setModalConceptId] = useState("");
  const [modalCreateRule, setModalCreateRule] = useState(false);
  const [modalPattern, setModalPattern] = useState("");

  // Modal for Bank CSV Import / Update
  const [showImportModal, setShowImportModal] = useState(false);
  const [importCsv, setImportCsv] = useState("");
  const [importFileName, setImportFileName] = useState("");
  const [importBase64, setImportBase64] = useState("");
  const importSource = () => (importBase64 ? { fileBase64: importBase64, fileName: importFileName } : { csvContent: importCsv });
  const [importPreview, setImportPreview] = useState<any[]>([]);
  const [importSummary, setImportSummary] = useState<any | null>(null);
  const [importRequiresMapping, setImportRequiresMapping] = useState(false);
  const [importHeaders, setImportHeaders] = useState<string[]>([]);
  const [importLoading, setImportLoading] = useState(false);
  const [columnMap, setColumnMap] = useState({
    date: "",
    debit: "",
    credit: "",
    amount: "",
    tipo: "",
    description: "",
    reference: "",
    balance: ""
  });
  const [profileSaving, setProfileSaving] = useState(false);

  const [showAccountForm, setShowAccountForm] = useState(false);
  const [accountBusy, setAccountBusy] = useState(false);
  const [accountForm, setAccountForm] = useState({
    name: "",
    currency: "ARS",
    type: "Bank",
    openingBalance: "0",
    bookingMode: "Statement" as "Statement" | "Manual"
  });

  const [showManualMovement, setShowManualMovement] = useState(false);
  const [linkTarget, setLinkTarget] = useState<Movement | null>(null);
  const [cheques, setCheques] = useState<ReceivedCheque[]>([]);
  const [manualBusy, setManualBusy] = useState(false);
  const [manualForm, setManualForm] = useState({
    kind: "Credit" as "Credit" | "Debit",
    amount: "",
    operationDate: todayAr(),
    description: "",
    externalReference: ""
  });

  const [params] = useSearchParams();
  // Filters
  const [statusFilter, setStatusFilter] = useState<string>("all");
  const [startDate, setStartDate] = useState<string>("");
  const [endDate, setEndDate] = useState<string>("");
  const [searchQuery, setSearchQuery] = useState<string>("");
  const [conceptFilter, setConceptFilter] = useState<string>("all");

  useEffect(() => {
    Promise.all([
      api.listFinanceAccounts().catch(() => []),
      api.listFinanceConcepts().catch(() => [])
    ])
      .then(([accs, concs]) => {
        setAccounts(accs);
        setConcepts(concs.filter((c: Concept) => c.isActive));
        // Desde un cheque se llega a su movimiento: ?cuenta=…&fecha=AAAA-MM-DD
        const target = accs.find((a: Account) => a.id === params.get("cuenta"));
        const date = params.get("fecha") ?? "";
        if (target) void openAccount(target).then(() => { setStartDate(date); setEndDate(date); });
      })
      .catch((e) => setError(e.message));
  }, []);

  const isManualAccount = (a?: Account | null) =>
    (a?.bookingMode || "Statement") === "Manual";

  const reloadAccounts = async () => {
    const accs = await api.listFinanceAccounts();
    setAccounts(accs);
    return accs;
  };

  const createAccount = async () => {
    if (!accountForm.name.trim()) {
      setError("Ingresá un nombre para la cuenta.");
      return;
    }
    setAccountBusy(true);
    setError(null);
    try {
      const mode = accountForm.bookingMode;
      await api.createFinanceAccount({
        name: accountForm.name.trim(),
        currency: accountForm.currency,
        type: accountForm.type,
        openingBalance: Number(accountForm.openingBalance) || 0,
        bookingMode: mode
      });
      setAccountForm({ name: "", currency: "ARS", type: "Bank", openingBalance: "0", bookingMode: "Statement" });
      setShowAccountForm(false);
      await reloadAccounts();
      setSuccessMsg(
        mode === "Manual"
          ? "Cuenta creada en modo manual (movimientos uno a uno)."
          : "Cuenta creada en modo extracto bancario."
      );
      setTimeout(() => setSuccessMsg(null), 4000);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo crear la cuenta.");
    } finally {
      setAccountBusy(false);
    }
  };

  const createManualMovement = async () => {
    if (!selectedAccount) return;
    const amount = Number(String(manualForm.amount).replace(",", "."));
    if (!(amount > 0) || !manualForm.description.trim()) {
      setError("Importe y descripción son obligatorios.");
      return;
    }
    setManualBusy(true);
    setError(null);
    try {
      await api.createFinanceMovement({
        accountId: selectedAccount.id,
        kind: manualForm.kind,
        amount,
        currency: selectedAccount.currency,
        operationDateUtc: new Date(`${manualForm.operationDate}T12:00:00Z`).toISOString(),
        description: manualForm.description.trim(),
        externalReference: manualForm.externalReference.trim() || null
      });
      setShowManualMovement(false);
      setManualForm({
        kind: "Credit",
        amount: "",
        operationDate: todayAr(),
        description: "",
        externalReference: ""
      });
      setSuccessMsg("Expectativa registrada. Se matcheará al importar el extracto.");
      setTimeout(() => setSuccessMsg(null), 4000);
      await openAccount(selectedAccount);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo cargar el movimiento.");
    } finally {
      setManualBusy(false);
    }
  };

  const applyPreviewResult = (preview: any) => {
    if (Array.isArray(preview)) {
      setImportRequiresMapping(false);
      setImportHeaders([]);
      setImportPreview(preview);
      setImportSummary(null);
      return;
    }
    setImportRequiresMapping(!!preview.requiresMapping);
    setImportHeaders(preview.headers || []);
    setImportPreview(preview.rows || []);
    setImportSummary(preview.summary || null);
    if (preview.bank) {
      setSuccessMsg(`Extracto de ${preview.bank} reconocido: no hace falta mapear columnas.`);
      setTimeout(() => setSuccessMsg(null), 4000);
    }
    if (preview.requiresMapping && (preview.headers || []).length) {
      const headers: string[] = preview.headers;
      const guess = (names: string[]) => {
        const idx = headers.findIndex((h) => names.some((n) => h.toLowerCase().includes(n)));
        return idx >= 0 ? String(idx) : "";
      };
      setColumnMap({
        date: guess(["fecha", "date"]),
        debit: guess(["débito", "debito", "egreso"]),
        credit: guess(["crédito", "credito", "ingreso"]),
        amount: guess(["importe", "monto", "amount"]),
        tipo: guess(["tipo"]),
        description: guess(["descrip", "detalle", "concepto", "leyenda"]),
        reference: guess(["referen", "comprob", "operacion"]),
        balance: guess(["saldo", "balance"])
      });
    }
  };

  const saveColumnProfileAndPreview = async () => {
    if (!selectedAccount || (!importBase64 && !importCsv.trim())) return;
    if (columnMap.date === "") {
      setError("Indicá la columna de Fecha.");
      return;
    }
    if (columnMap.amount === "" && columnMap.debit === "" && columnMap.credit === "") {
      setError("Indicá Importe, Débito o Crédito.");
      return;
    }
    setProfileSaving(true);
    setError(null);
    try {
      const toIdx = (v: string) => (v === "" ? null : Number(v));
      await api.saveFinanceBankImportProfile({
        accountId: selectedAccount.id,
        name: `Perfil ${selectedAccount.name}`,
        delimiter: importCsv.includes(";") ? ";" : ",",
        columnMap: {
          date: toIdx(columnMap.date),
          debit: toIdx(columnMap.debit),
          credit: toIdx(columnMap.credit),
          amount: toIdx(columnMap.amount),
          tipo: toIdx(columnMap.tipo),
          description: toIdx(columnMap.description),
          reference: toIdx(columnMap.reference),
          balance: toIdx(columnMap.balance)
        }
      });
      const preview = await api.previewFinanceBankImport(selectedAccount.id, importSource());
      applyPreviewResult(preview);
      setSuccessMsg("Perfil de columnas guardado. Los próximos extractos usarán este mapeo.");
      setTimeout(() => setSuccessMsg(null), 4000);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo guardar el perfil.");
    } finally {
      setProfileSaving(false);
    }
  };

  const openAccount = async (account: Account) => {
    setSelectedAccount(account);
    setLoadingMovements(true);
    setError(null);
    setSuccessMsg(null);
    setStatusFilter("all");
    setStartDate("");
    setEndDate("");
    setSearchQuery("");
    setConceptFilter("all");
    try {
      // Sin los cheques la cuenta se ve igual; solo no se ofrece vincularlos desde el renglón.
      const [list, chequeList] = await Promise.all([api.listFinanceMovementDetails(account.id), api.listReceivedCheques().catch(() => [])]);
      setMovements(list);
      setCheques(chequeList);
      // Initialize inline concept selection
      const initConcepts: Record<string, string> = {};
      list.forEach((m: Movement) => {
        if (m.conceptId) initConcepts[m.id] = m.conceptId;
      });
      setInlineConcepts(initConcepts);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron cargar los movimientos.");
    } finally {
      setLoadingMovements(false);
    }
  };

  /** El renglón del banco puede ser un cheque ya entregado (débito) o en cartera (crédito) del mismo importe. */
  const mayBeCheque = (m: Movement) => canApprove && m.origin === "Imported" && !m.linkedEntityId && !m.transferId && cheques.some((c) =>
    !c.bankMovementId && c.amount === m.amount && c.currency === m.currency && (isCreditKind(m.kind)
      ? c.direction === "Received" && c.status === "Available" && !!c.collectionReceiptId
      : c.direction === "Issued" && c.status === "Issued" && !!c.paymentOrderId));

  const unlinkCheque = async (cheque: ReceivedCheque) => {
    if (!selectedAccount || !window.confirm(`¿Desvincular el cheque N° ${cheque.checkNumber} de este movimiento? El cheque vuelve a ${cheque.direction === "Issued" ? "Emitido; la orden de pago no cambia" : "cartera; el recibo no cambia"}.`)) return;
    try {
      await api.unlinkChequeFromBank(cheque.id);
      await openAccount(selectedAccount);
      setSuccessMsg(`Cheque N° ${cheque.checkNumber} desvinculado: el movimiento quedó libre para vincularlo de nuevo.`);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo desvincular.");
    }
  };

  // Otro renglón del extracto con el mismo importe en esos días: puede ser la misma operación importada dos veces.
  const twinOf = (x: (typeof movements)[number]) =>
    x.origin === "Imported" && !x.linkedEntityId && !x.transferId
      ? movements.find((m) => m.id !== x.id && m.origin === "Imported" && m.kind === x.kind && m.amount === x.amount
          && Math.abs(new Date(m.operationDateUtc).getTime() - new Date(x.operationDateUtc).getTime()) <= 5 * 86_400_000)
      : undefined;

  const removeDuplicate = async (x: (typeof movements)[number]) => {
    const twin = twinOf(x);
    if (!selectedAccount || !twin) return;
    const reason = askReason(`¿Sacar "${x.description}" del ${businessDate(x.operationDateUtc)} por ${money(x.amount, x.currency)}?\n\nQueda "${twin.description}" del ${businessDate(twin.operationDateUtc)}. Confirmá en el banco que la operación figura una sola vez.`);
    if (!reason) return;
    try {
      await api.removeBankDuplicate(x.id, reason);
      await openAccount(selectedAccount);
      setSuccessMsg("Listo: se sacó el renglón duplicado. Queda en Configuración → Historial de cambios.");
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo sacar.");
    }
  };

  const handleClassifyInline = async (movementId: string) => {
    const movement = movements.find((m) => m.id === movementId);
    if (movement && isReconciledStatus(movement.reconciliationStatus)) {
      setError("Este movimiento ya está conciliado con un recibo u orden de pago. No se puede reclasificar.");
      return;
    }
    const conceptId = inlineConcepts[movementId];
    if (!conceptId) {
      setError("Por favor seleccioná un concepto antes de confirmar.");
      return;
    }

    try {
      setActionBusy(movementId);
      setError(null);
      await api.classifyFinanceMovement(movementId, {
        financialConceptId: conceptId,
        confirm: true
      });

      const selectedConceptObj = concepts.find((c) => c.id === conceptId);
      const usable = selectedConceptObj?.usableIn || "";

      // Si hay un cheque de ese importe, el recibo o la orden ya existen: se vincula en lugar de crear otro.
      if (movement && (usable === "Receipt" || usable === "PaymentOrder") && mayBeCheque(movement)) {
        if (selectedAccount) await openAccount(selectedAccount);
        setLinkTarget(movement);
        return;
      }
      // Recibo / OP: abrir el formulario con el movimiento precargado.
      if (usable === "Receipt" && selectedAccount) {
        navigate(
          `/finanzas/cobranzas?movementId=${movementId}&accountId=${selectedAccount.id}&amount=${movement?.amount ?? ""}`
        );
        return;
      }
      if (usable === "PaymentOrder" && selectedAccount) {
        navigate(
          `/finanzas/pagos/nueva?movementId=${movementId}&accountId=${selectedAccount.id}&amount=${movement?.amount ?? ""}`
        );
        return;
      }

      // Solo movimiento (comisión, gastos bancarios, etc.): queda confirmado + excluido de cobro/OP.
      setMovements((prev) =>
        prev.map((m) =>
          m.id === movementId
            ? {
                ...m,
                conceptId,
                conceptName: selectedConceptObj?.name || m.conceptName,
                classificationStatus: "Confirmed",
                reconciliationStatus: usable === "MovementOnly" || usable === "Transfer" ? "Excluded" : m.reconciliationStatus
              }
            : m
        )
      );
      setSuccessMsg(
        usable === "MovementOnly" || usable === "Transfer"
          ? "Movimiento confirmado (concepto de solo tesorería; no requiere recibo ni OP)."
          : "Movimiento clasificado y confirmado correctamente."
      );
      setTimeout(() => setSuccessMsg(null), 4000);
      if (selectedAccount) await openAccount(selectedAccount);
    } catch (e: any) {
      setError(e instanceof Error ? e.message : "Error al clasificar el movimiento.");
    } finally {
      setActionBusy(null);
    }
  };

  const openClassifyModal = (m: Movement) => {
    setModalMovement(m);
    setModalConceptId(inlineConcepts[m.id] || m.conceptId || (concepts[0]?.id ?? ""));
    setModalCreateRule(false);
    // Suggest clean pattern from description
    const { titular, mainDesc } = parseMovementDetails(m.description);
    const patternSuggestion = titular || mainDesc.split(/[\s\-_/:]+/)[0] || m.description;
    setModalPattern(patternSuggestion.toUpperCase());
  };

  const handleSaveModalClassification = async () => {
    if (!modalMovement || !modalConceptId) return;
    if (isReconciledStatus(modalMovement.reconciliationStatus)) {
      setError("Este movimiento ya está conciliado con un recibo u orden de pago. No se puede reclasificar.");
      return;
    }

    try {
      setActionBusy(modalMovement.id);
      setError(null);

      await api.classifyFinanceMovement(modalMovement.id, {
        financialConceptId: modalConceptId,
        confirm: true
      });

      if (modalCreateRule && modalPattern.trim()) {
        try {
          await api.createFinanceConceptRule({
            financialConceptId: modalConceptId,
            accountId: selectedAccount?.id,
            matchMode: "Contains",
            pattern: modalPattern.trim(),
            priority: 100,
            isActive: true
          });
        } catch {
          // ignore rule error
        }
      }

      const selectedConceptObj = concepts.find((c) => c.id === modalConceptId);
      const usable = selectedConceptObj?.usableIn || "";
      const movementId = modalMovement.id;
      const amount = modalMovement.amount;
      setModalMovement(null);
      if ((usable === "Receipt" || usable === "PaymentOrder") && mayBeCheque(modalMovement)) {
        if (selectedAccount) await openAccount(selectedAccount);
        setLinkTarget(modalMovement);
        return;
      }

      if (usable === "Receipt" && selectedAccount) {
        navigate(`/finanzas/cobranzas?movementId=${movementId}&accountId=${selectedAccount.id}&amount=${amount}`);
        return;
      }
      if (usable === "PaymentOrder" && selectedAccount) {
        navigate(`/finanzas/pagos/nueva?movementId=${movementId}&accountId=${selectedAccount.id}&amount=${amount}`);
        return;
      }

      setSuccessMsg(
        usable === "MovementOnly" || usable === "Transfer"
          ? "Movimiento confirmado (concepto de solo tesorería; no requiere recibo ni OP)."
          : "Movimiento confirmado y regla registrada para futuros extractos."
      );
      setTimeout(() => setSuccessMsg(null), 4000);
      if (selectedAccount) await openAccount(selectedAccount);
    } catch (e: any) {
      setError(e instanceof Error ? e.message : "Error al guardar clasificación.");
    } finally {
      setActionBusy(null);
    }
  };

  const handleApplyRules = async () => {
    if (!selectedAccount) return;
    try {
      setActionBusy("apply-rules");
      setError(null);
      const res = await api.applyFinanceConceptRules();
      // Reload movements
      const list = await api.listFinanceMovementDetails(selectedAccount.id);
      setMovements(list);
      const initConcepts: Record<string, string> = {};
      list.forEach((m: Movement) => {
        if (m.conceptId) initConcepts[m.id] = m.conceptId;
      });
      setInlineConcepts(initConcepts);
      setSuccessMsg(
        `Reglas aplicadas: ${res.suggested} sugeridos / actualizados, ${res.pending} pendientes.`
      );
      setTimeout(() => setSuccessMsg(null), 5000);
    } catch (e: any) {
      setError(e instanceof Error ? e.message : "Error al aplicar reglas de tesorería.");
    } finally {
      setActionBusy(null);
    }
  };

  // CSV Import handlers
  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setImportFileName(file.name);
    const base64 = await fileToBase64(file);
    setImportBase64(base64);
    setImportCsv(/\.xlsx?$/i.test(file.name) ? "" : await fileToText(file));
    if (!selectedAccount) return;
    try {
      setImportLoading(true);
      const preview = await api.previewFinanceBankImport(selectedAccount.id, { fileBase64: base64, fileName: file.name });
      applyPreviewResult(preview);
    } catch (err: any) {
      setError(err.message || "Error al previsualizar extracto.");
    } finally {
      setImportLoading(false);
    }
  };

  const handleConfirmImport = async () => {
    if (!selectedAccount || (!importBase64 && !importCsv.trim())) return;
    if (importRequiresMapping) {
      setError("Primero mapeá las columnas del CSV y guardá el perfil.");
      return;
    }
    setImportLoading(true);
    setError(null);
    try {
      const res = await api.confirmFinanceBankImport(selectedAccount.id, importSource());
      setShowImportModal(false);
      setImportCsv("");
      setImportFileName("");
      setImportBase64("");
      setImportPreview([]);
      setImportSummary(null);
      setImportRequiresMapping(false);
      const matched = res.matchedSystem || 0;
      setSuccessMsg(
        `Extracto procesado: ${res.imported} nuevos, ${res.updated || 0} actualizados, ${res.duplicates} duplicados` +
          (matched ? `, ${matched} matcheados con expectativas del sistema` : "") +
          "."
      );
      await openAccount(selectedAccount);
    } catch (err: any) {
      setError(err.message || "Error al importar extracto.");
    } finally {
      setImportLoading(false);
    }
  };

  // Unique list of concepts present in movements for filter dropdown
  const uniqueConcepts = useMemo(() => {
    const set = new Set<string>();
    movements.forEach((m) => {
      if (m.conceptName) set.add(m.conceptName);
    });
    return Array.from(set).sort();
  }, [movements]);

  // Filtered movements based on classification, date range, search query and concept
  const filteredMovements = useMemo(() => {
    return movements.filter((m) => {
      // Classification filter
      if (statusFilter === "Pending" && (isConfirmedStatus(m.classificationStatus) || isExcludedStatus(m.reconciliationStatus))) return false;
      if (statusFilter === "Suggested" && !isSuggestedStatus(m.classificationStatus)) return false;
      if (statusFilter === "ClosedAlone" && !isClosedAlone(m)) return false;
      if (statusFilter === "Confirmed" && !(isConfirmedStatus(m.classificationStatus) || isExcludedStatus(m.reconciliationStatus))) return false;

      // Concept filter
      if (conceptFilter !== "all" && m.conceptName !== conceptFilter) return false;

      // Date range filter
      if (startDate) {
        const mDate = m.operationDateUtc.slice(0, 10);
        if (mDate < startDate) return false;
      }
      if (endDate) {
        const mDate = m.operationDateUtc.slice(0, 10);
        if (mDate > endDate) return false;
      }

      // Search query (leyenda, comprobante, concepto y a qué está vinculado)
      if (searchQuery.trim()) {
        const q = searchQuery.toLowerCase();
        const descMatch = m.description?.toLowerCase().includes(q);
        const refMatch = m.externalReference?.toLowerCase().includes(q);
        const concMatch = m.conceptName?.toLowerCase().includes(q);
        const linkMatch = m.links.some((l) => linkText(l).toLowerCase().includes(q));
        if (!descMatch && !refMatch && !concMatch && !linkMatch) return false;
      }

      return true;
    });
  }, [movements, statusFilter, conceptFilter, startDate, endDate, searchQuery]);

  // Total summary of filtered movements
  const { filteredCredits, filteredDebits } = useMemo(
    () =>
      filteredMovements.reduce(
        (acc, m) => {
          if (m.kind === "Credit") acc.filteredCredits += m.amount;
          else acc.filteredDebits += m.amount;
          return acc;
        },
        { filteredCredits: 0, filteredDebits: 0 }
      ),
    [filteredMovements]
  );

  const filteredNet = filteredCredits - filteredDebits;

  // Export to Excel
  const handleExportExcel = () => {
    if (!selectedAccount) return;

    const fileName = `extracto-${selectedAccount.name.toLowerCase().replace(/[^a-z0-9]+/g, "-")}-${todayAr()}`;

    const columns: ExcelColumn<Movement>[] = [
      {
        key: "operationDateUtc",
        header: "Fecha",
        value: (row) => businessDate(row.operationDateUtc)
      },
      {
        key: "description",
        header: "Leyenda Extracto",
        value: (row) => row.description
      },
      {
        key: "externalReference",
        header: "Referencia Externa",
        value: (row) => row.externalReference || ""
      },
      {
        key: "conceptName",
        header: "Concepto Tesorería",
        value: (row) => row.conceptName || "Sin identificar"
      },
      {
        key: "classificationStatus",
        header: "Estado",
        value: (row) => statusLabel[row.classificationStatus || "Imported"] || row.classificationStatus || "Pendiente"
      },
      {
        key: "links",
        header: "Vinculado a",
        value: (row) => row.links.map(linkText).join(" · ")
      },
      {
        key: "kind",
        header: "Tipo",
        value: (row) => (row.kind === "Credit" ? "Ingreso" : "Egreso")
      },
      {
        key: "income",
        header: `Ingreso (${selectedAccount.currency})`,
        value: (row) => (row.kind === "Credit" ? row.amount : 0)
      },
      {
        key: "expense",
        header: `Egreso (${selectedAccount.currency})`,
        value: (row) => (row.kind === "Debit" ? row.amount : 0)
      },
      {
        key: "systemBalance",
        header: `Saldo Sistema (${selectedAccount.currency})`,
        value: (row) => row.systemBalance
      },
      {
        key: "reportedBalance",
        header: `Saldo Extracto (${selectedAccount.currency})`,
        value: (row) => (row.reportedBalance == null ? "" : row.reportedBalance)
      }
    ];

    void exportToExcel(fileName, filteredMovements, columns);
  };

  const setDatePreset = (preset: "thisMonth" | "lastMonth" | "last30Days" | "all") => {
    if (preset === "all") {
      setStartDate("");
      setEndDate("");
    } else if (preset === "thisMonth" || preset === "lastMonth") {
      const range = monthRangeAr(preset === "lastMonth" ? 1 : 0);
      setStartDate(range.from);
      setEndDate(range.to);
    } else if (preset === "last30Days") {
      setStartDate(addDaysAr(-30));
      setEndDate(todayAr());
    }
  };

  const pendingBankCount = movements.filter((m) => m.reconciliationStatus === "PendingBank").length;

  const findPendingPairs = async () => {
    if (!selectedAccount) return;
    setError(null);
    setSuccessMsg(null);
    try {
      const preview = await api.previewPendingMatches(selectedAccount.id);
      if (preview.length === 0) {
        setSuccessMsg("No hay parejas seguras para unir. Para los casos dudosos usá 🔗 en el renglón del banco.");
        return;
      }
      const detail = preview.slice(0, 8).map((p) => `• ${businessDate(p.importedDateUtc)} ${money(p.amount, selectedAccount.currency)}: ${p.systemDescription}`).join("\n");
      if (!window.confirm(`Se van a unir ${preview.length} movimiento(s) pendiente(s) con su renglón del extracto:\n${detail}${preview.length > 8 ? "\n…" : ""}\n\n¿Continuar?`)) return;
      const result = await api.applyPendingMatches(selectedAccount.id);
      setSuccessMsg(`Se unieron ${result.joined} movimiento(s): cada uno quedó una sola vez, conciliado.`);
      await openAccount(selectedAccount);
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudieron buscar las parejas.");
    }
  };

  if (selectedAccount) {
    const totalConfirmed = movements.filter(
      (m) => isConfirmedStatus(m.classificationStatus) || isExcludedStatus(m.reconciliationStatus)
    ).length;
    const totalSuggested = movements.filter((m) => isSuggestedStatus(m.classificationStatus)).length;
    const totalPending = movements.length - totalConfirmed - totalSuggested;

    return (
      <div className="page-wide" style={{ paddingBottom: 60 }}>
        {/* Page Head */}
        <div className="page-head">
          <div>
            <span className="eyebrow">FINANZAS · TESORERÍA & EXTRACTOS</span>
            <h1>{selectedAccount.name}</h1>
            <p className="muted">
              {isManualAccount(selectedAccount)
                ? "Cuenta manual · carga de movimientos uno a uno y clasificación."
                : "Detalle bancario · identificación de titulares/CUITs, clasificación progresiva y conciliación."}
              {" · "}
              <strong>{isManualAccount(selectedAccount) ? "Modo manual" : "Modo extracto"}</strong>
            </p>
          </div>
          <div className="toolbar" style={{ gap: 10 }}>
            <button className="btn btn-outline" onClick={() => setSelectedAccount(null)}>
              ← Volver a Cuentas
            </button>
            {pendingBankCount > 0 && !isManualAccount(selectedAccount) && (
              <button
                type="button"
                className="btn btn-outline"
                title="Une los movimientos “Pendiente banco” con su renglón del extracto ya importado"
                onClick={() => void findPendingPairs()}
              >
                🔗 Buscar parejas pendientes ({pendingBankCount})
              </button>
            )}
            {movements.length === 0 && (
              <button
                type="button"
                className="btn btn-outline"
                title="Borrar esta cuenta (solo si no tiene nada registrado)"
                onClick={() => {
                  if (!window.confirm(`¿Borrar la cuenta "${selectedAccount.name}"? No se puede deshacer.`)) return;
                  void (async () => {
                    try {
                      await api.deleteFinanceAccount(selectedAccount.id);
                      setSelectedAccount(null);
                      setSuccessMsg(`Cuenta "${selectedAccount.name}" borrada.`);
                      await reloadAccounts();
                    } catch (err) {
                      setError(err instanceof Error ? err.message : "No se pudo borrar la cuenta.");
                    }
                  })();
                }}
              >
                🗑 Borrar cuenta
              </button>
            )}
            {isManualAccount(selectedAccount) ? (
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => setShowManualMovement(true)}
              >
                + Cargar movimiento
              </button>
            ) : (
              <>
                <button
                  type="button"
                  className="btn btn-outline"
                  onClick={() => setShowManualMovement(true)}
                  title="Expectativa del sistema (PendingBank) hasta que llegue el extracto"
                >
                  + Expectativa manual
                </button>
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => {
                    setShowImportModal(true);
                    setImportCsv("");
                    setImportFileName("");
                    setImportBase64("");
                    setImportPreview([]);
                    setImportSummary(null);
                    setImportRequiresMapping(false);
                  }}
                >
                  Importar extracto CSV
                </button>
                <button
                  type="button"
                  className="btn btn-outline"
                  onClick={() => setResetOpen(true)}
                  title="Borrar los movimientos importados para volver a cargar el extracto desde cero"
                >
                  ♻ Reiniciar extracto
                </button>
              </>
            )}
            <button
              type="button"
              className="btn btn-outline"
              onClick={handleApplyRules}
              disabled={actionBusy !== null}
              title="Ejecutar motor de reglas para identificar movimientos automáticamente"
            >
              ⚙ Aplicar Reglas
            </button>
            <button
              type="button"
              className="btn btn-outline"
              onClick={handleExportExcel}
              disabled={filteredMovements.length === 0}
              title="Descargar extracto en Excel con los filtros aplicados"
            >
              📊 Excel ({filteredMovements.length})
            </button>
          </div>
        </div>

        {error && (
          <div className="alert" style={{ marginBottom: 16 }}>
            ⚠️ {error}
          </div>
        )}

        {successMsg && (
          <div
            className="alert"
            style={{ marginBottom: 16 }}
          >
            ✓ {successMsg}
          </div>
        )}

        {/* KPIs Summary Cards */}
        <div className="kpi kpi-4" style={{ marginBottom: 20 }}>
          <div className="card">
            <span className="muted">Saldo Actual en Sistema</span>
            <h3 style={{ margin: "4px 0 0 0", color: selectedAccount.balance < 0 ? "var(--lc-danger)" : "var(--lc-ink)" }}>
              {money(selectedAccount.balance, selectedAccount.currency)}
            </h3>
          </div>
          <div className="card">
            <span className="muted">Total Ingresos (Filtro)</span>
            <h3 style={{ margin: "4px 0 0 0" }}>
              +{money(filteredCredits, selectedAccount.currency)}
            </h3>
          </div>
          <div className="card">
            <span className="muted">Total Egresos (Filtro)</span>
            <h3 style={{ margin: "4px 0 0 0" }}>
              −{money(filteredDebits, selectedAccount.currency)}
            </h3>
          </div>
          <div className="card">
            <span className="muted">Clasificación de Tesorería</span>
            <div style={{ display: "flex", gap: 10, marginTop: 4 }}>
              <span className="t-ok t-strong">
                ✓ {totalConfirmed} confirmados
              </span>
              <span className="t-warn t-strong">
                ⏳ {totalPending + totalSuggested} pendientes
              </span>
            </div>
          </div>
        </div>

        {/* Filter Panel */}
        <section className="card pad" style={{ marginBottom: 16 }}>
          <div style={{ display: "flex", flexWrap: "wrap", gap: 14, alignItems: "flex-end" }}>
            {/* Search Input */}
            <label style={{ flex: "1 1 260px" }}>
              Buscar titular, CUIT, factura, orden o recibo
              <input
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder="Ej.: CONSORCIO, 30716480107, KRAFT, IIBB..."
                style={{ width: "100%" }}
              />
            </label>

            {/* Classification Status Filter */}
            <label style={{ flex: "0 1 180px" }}>
              Estado / Clasificación
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                style={{ width: "100%" }}
              >
                <option value="all">🔍 Todos ({movements.length})</option>
                <option value="Pending">⏳ Pendientes ({totalPending})</option>
                <option value="Suggested">🟡 Sugeridos ({totalSuggested})</option>
                <option value="Confirmed">✓ Confirmados ({totalConfirmed})</option>
                <option value="ClosedAlone">🚫 Cerrados sin pago ni cobro ({movements.filter(isClosedAlone).length})</option>
              </select>
            </label>

            {/* Concept Filter */}
            {uniqueConcepts.length > 0 && (
              <label style={{ flex: "0 1 200px" }}>
                Concepto de Tesorería
                <select
                  value={conceptFilter}
                  onChange={(e) => setConceptFilter(e.target.value)}
                  style={{ width: "100%" }}
                >
                  <option value="all">🏷️ Todos los conceptos</option>
                  {uniqueConcepts.map((c) => (
                    <option key={c} value={c}>
                      {c}
                    </option>
                  ))}
                </select>
              </label>
            )}

            {/* Date Range: Start */}
            <label style={{ flex: "0 1 140px" }}>
              Fecha Desde
              <input
                type="date"
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                style={{ width: "100%" }}
              />
            </label>

            {/* Date Range: End */}
            <label style={{ flex: "0 1 140px" }}>
              Fecha Hasta
              <input
                type="date"
                value={endDate}
                onChange={(e) => setEndDate(e.target.value)}
                style={{ width: "100%" }}
              />
            </label>

            {/* Date Presets */}
            <div className="toolbar" style={{ gap: 6, paddingBottom: 2 }}>
              <button
                type="button"
                className="btn btn-outline compact"
                onClick={() => setDatePreset("thisMonth")}
                title="Filtrar movimientos del mes en curso"
              >
                Este Mes
              </button>
              <button
                type="button"
                className="btn btn-outline compact"
                onClick={() => setDatePreset("last30Days")}
                title="Últimos 30 días"
              >
                30 días
              </button>
              <button
                type="button"
                className="btn ghost compact"
                onClick={() => setDatePreset("all")}
                title="Limpiar rango de fechas"
              >
                Todo
              </button>
            </div>
          </div>
        </section>

        {/* Movements Table */}
        <section className="card pad">
          <div className="toolbar" style={{ justifyContent: "space-between", marginBottom: 14 }}>
            <div>
              <h2 style={{ margin: 0 }}>Movimientos Bancarios</h2>
              <p className="muted t-small" style={{ margin: 0 }}>
                Mostrando {filteredMovements.length} de {movements.length} movimientos.
              </p>
            </div>
            <div className="toolbar" style={{ gap: 8 }}>
              <button
                type="button"
                className="btn btn-outline compact"
                onClick={handleExportExcel}
                disabled={filteredMovements.length === 0}
              >
                📥 Descargar Excel
              </button>
            </div>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Fecha</th>
                  <th>Movimiento / Leyenda</th>
                  <th>Titular / Contraparte</th>
                  <th>Concepto Tesorería</th>
                  <th>Estado / Vinculado a</th>
                  <th>Tipo</th>
                  <th className="t-right">Importe</th>
                  <th className="t-right">Saldo sistema</th>
                  <th className="t-right" title="Saldo que informa el extracto del banco en ese renglón">Saldo extracto</th>
                  <th className="t-center" style={{ width: "160px" }}>Acción Clasificar</th>
                </tr>
              </thead>
              <tbody>
                {loadingMovements ? (
                  <tr>
                    <td colSpan={10} className="muted t-center">
                      Cargando movimientos...
                    </td>
                  </tr>
                ) : filteredMovements.length === 0 ? (
                  <tr>
                    <td colSpan={10} className="muted t-center">
                      No hay movimientos que coincidan con los filtros aplicados.
                    </td>
                  </tr>
                ) : (
                  filteredMovements.map((x) => {
                    const isConfirmed = isConfirmedStatus(x.classificationStatus);
                    const isSuggested = isSuggestedStatus(x.classificationStatus);
                    const isReconciled = isReconciledStatus(x.reconciliationStatus);
                    const isExcluded = isExcludedStatus(x.reconciliationStatus);
                    const isDone = isConfirmed || isReconciled || isExcluded;
                    const isPending = !isDone;
                    const { mainDesc, titular, cuit, extra } = parseMovementDetails(x.description);
                    const conceptMeta = concepts.find((c) => c.id === (inlineConcepts[x.id] || x.conceptId));
                    const usable = conceptMeta?.usableIn || "";
                    const linkedCheque = cheques.find((c) => c.bankMovementId === x.id && ["Debited", "Credited"].includes(c.status));

                    return (
                      <tr
                        key={x.id}
                        style={{
                          background: isDone ? "rgba(16, 185, 129, 0.05)" : undefined,
                          borderLeft: isDone
                            ? "3px solid #10b981"
                            : isSuggested
                              ? "3px solid #f59e0b"
                              : "3px solid #cbd5e1"
                        }}
                      >
                        <td>{businessDate(x.operationDateUtc)}</td>
                        <td>
                          <strong>{mainDesc}</strong>
                          <small className="muted t-small" style={{ display: "block" }}>
                            {x.externalReference ? `Comprobante N° ${x.externalReference}` : extra || "Sin comprobante"}
                          </small>
                        </td>
                        <td>
                          {titular ? (
                            <div>
                              <strong style={{ display: "block" }}>
                                {titular}
                              </strong>
                              {cuit && (
                                <small className="t-info t-small t-mono t-strong">
                                  CUIT: {cuit}
                                </small>
                              )}
                            </div>
                          ) : (
                            <span className="muted t-small">—</span>
                          )}
                        </td>
                        <td>
                          {isDone ? (
                            <span className="t-strong t-ok">
                              🏷️ {x.conceptName || "Identificado"}
                            </span>
                          ) : (
                            <div style={{ display: "flex", gap: "4px", alignItems: "center" }}>
                              <select
                                value={inlineConcepts[x.id] || x.conceptId || ""}
                                onChange={(e) =>
                                  setInlineConcepts({ ...inlineConcepts, [x.id]: e.target.value })
                                }
                                style={{ border: isSuggested ? "1px solid #f59e0b" : "1px solid var(--lc-line)", background: isSuggested ? "#fffbeb" : "white", maxWidth: "180px" }}
                              >
                                <option value="">⏳ Sin identificar</option>
                                {concepts.map((c) => (
                                  <option key={c.id} value={c.id}>
                                    {c.name}
                                  </option>
                                ))}
                              </select>
                            </div>
                          )}
                        </td>
                        <td>
                          {isReconciled ? (
                            <span
                              className="badge ok t-info t-strong t-small"
                              style={{ background: "rgba(14, 165, 233, 0.15)", padding: "2px 8px", borderRadius: 12 }}
                            >
                              🔗 Conciliado
                            </span>
                          ) : isExcluded || (isConfirmed && (usable === "MovementOnly" || usable === "Transfer")) ? (
                            <span
                              className="badge ok t-ok t-strong t-small"
                              style={{ background: "rgba(16, 185, 129, 0.15)", padding: "2px 8px", borderRadius: 12 }}
                            >
                              ✓ Confirmado
                            </span>
                          ) : isConfirmed ? (
                            <span
                              className="badge ok t-ok t-strong t-small"
                              style={{ background: "rgba(16, 185, 129, 0.15)", padding: "2px 8px", borderRadius: 12 }}
                            >
                              ✓ Confirmado
                            </span>
                          ) : isSuggested ? (
                            <span
                              className="badge warn t-warn t-strong t-small"
                              style={{ background: "rgba(245, 158, 11, 0.15)", padding: "2px 8px", borderRadius: 12 }}
                            >
                              🟡 Sugerido
                            </span>
                          ) : (
                            <span
                              className="badge off muted t-small"
                              style={{ background: "rgba(100, 116, 139, 0.12)", fontWeight: 500, padding: "2px 8px", borderRadius: 12 }}
                            >
                              ⏳ Pendiente
                            </span>
                          )}
                          <MovementLinks movement={x} closedAlone={isClosedAlone(x)} />
                        </td>
                        <td>
                          <span className="t-strong t-small"
                            style={{ color: x.kind === "Credit" ? "#059669" : "#dc2626" }}
                          >
                            {x.kind === "Credit" ? "Ingreso" : "Egreso"}
                          </span>
                        </td>
                        <td className="t-right t-mono t-strong"
                          style={{ color: x.kind === "Credit" ? "#059669" : "#dc2626", whiteSpace: "nowrap" }}
                        >
                          {x.kind === "Credit" ? "+" : "−"}
                          {money(x.amount, x.currency)}
                        </td>
                        <td className="t-right t-mono t-strong"
                        >
                          {money(x.systemBalance, x.currency)}
                        </td>
                        <td className="t-right t-mono"
                          title={x.reportedBalance != null && Math.abs(x.systemBalance - x.reportedBalance) > 0.01
                            ? `Diferencia con el sistema: ${money(x.systemBalance - x.reportedBalance, x.currency)}` : undefined}
                        >
                          {x.reportedBalance == null ? (
                            x.reconciliationStatus === "PendingBank" ? (
                              <span className="muted t-small" title="Movimiento cargado en el sistema, pendiente de aparecer en el extracto del banco">
                                Pendiente banco
                              </span>
                            ) : (
                              <span className="muted">—</span>
                            )
                          ) : (
                            <span className="t-strong" style={{ color: Math.abs(x.systemBalance - x.reportedBalance) > 0.01 ? "var(--lc-danger)" : "var(--lc-ok)" }}>
                              {money(x.reportedBalance, x.currency)}
                            </span>
                          )}
                        </td>
                        <td className="t-center">
                          {isPending ? (
                            <div style={{ display: "flex", gap: "4px", justifyContent: "center" }}>
                              <button
                                type="button"
                                className="btn compact"
                                disabled={actionBusy === x.id || !(inlineConcepts[x.id] || x.conceptId)}
                                onClick={() => handleClassifyInline(x.id)}
                                title="Confirmar clasificación de este movimiento"
                              >
                                {actionBusy === x.id ? "..." : "✓ Confirmar"}
                              </button>
                              <button
                                type="button"
                                className="btn ghost compact"
                                onClick={() => openClassifyModal(x)}
                                title="Abrir opciones avanzadas o crear regla automática"
                              >
                                ⚙
                              </button>
                            </div>
                          ) : isReconciled ? (
                            <span className="t-small t-ok t-strong" style={{ background: "rgba(16, 185, 129, 0.1)", padding: "3px 8px", borderRadius: "6px" }}>
                              ✓ Conciliado
                            </span>
                          ) : isExcluded || usable === "MovementOnly" || usable === "Transfer" ? (
                            <span className="t-small t-ok t-strong"
                              style={{ background: "rgba(16, 185, 129, 0.1)", padding: "3px 8px", borderRadius: "6px" }}
                              title="Concepto de solo movimiento: no genera recibo ni orden de pago"
                            >
                              ✓ Cerrado
                            </span>
                          ) : (
                            <div style={{ display: "flex", gap: "4px", justifyContent: "center", alignItems: "center" }}>
                              {isCreditKind(x.kind) ? (
                                <Link
                                  to={`/finanzas/cobranzas?movementId=${x.id}&accountId=${selectedAccount.id}&amount=${x.amount}`}
                                  className="btn compact"
                                  style={{ display: "inline-flex", alignItems: "center" }}
                                  title="Registrar cobro imputando esta transferencia"
                                >
                                  💳 Cobrar
                                </Link>
                              ) : (
                                <Link
                                  to={`/finanzas/pagos/nueva?movementId=${x.id}&accountId=${selectedAccount.id}&amount=${x.amount}`}
                                  className="btn compact"
                                  style={{ display: "inline-flex", alignItems: "center" }}
                                  title="Registrar orden de pago imputando este egreso"
                                >
                                  💸 Pagar
                                </Link>
                              )}
                              <button
                                type="button"
                                className="btn ghost compact"
                                onClick={() => openClassifyModal(x)}
                                title="Cambiar concepto o crear regla"
                              >
                                ✏️
                              </button>
                            </div>
                          )}
                          {isClosedAlone(x) && !isPending && (
                            <button type="button" className="btn ghost compact" style={{ marginLeft: 4 }} onClick={() => openClassifyModal(x)}
                              title="¿Era el pago o el cobro de una factura? Cambiá el concepto (por ejemplo, Pago a proveedor) y registralo">
                              ✏️ Cambiar
                            </button>
                          )}
                          {canApprove && linkedCheque && (
                            <button type="button" className="btn ghost compact" style={{ marginLeft: 4 }} onClick={() => void unlinkCheque(linkedCheque)}
                              title={`Vinculado al cheque N° ${linkedCheque.checkNumber}: deshacer el vínculo`}>
                              Desvincular
                            </button>
                          )}
                          {canApprove && isPending && twinOf(x) && (
                            <button type="button" className="btn ghost compact" style={{ marginLeft: 4 }} onClick={() => void removeDuplicate(x)}
                              title="Hay otro renglón del extracto con el mismo importe en esos días. Si el banco lo muestra una sola vez, sacá el que sobra">
                              Es un duplicado
                            </button>
                          )}
                          {mayBeCheque(x) ? (
                            <button type="button" className="btn compact" style={{ marginLeft: 4 }} onClick={() => setLinkTarget(x)}
                              title={isCreditKind(x.kind) ? "Hay un cheque en cartera de este importe: vincularlo lo deja Acreditado" : "Hay un cheque emitido de este importe, ya en una orden de pago: vincularlo lo deja Debitado"}>
                              🎫 Es un cheque
                            </button>
                          ) : x.origin === "Imported" && !x.linkedEntityId && !x.transferId && pendingBankCount > 0 && (
                            <button
                              type="button"
                              className="btn ghost compact"
                              style={{ marginLeft: 4 }}
                              title="Vincular con un movimiento “Pendiente banco” (cobro, depósito de cheque o pago)"
                              onClick={() => setLinkTarget(x)}
                            >
                              🔗
                            </button>
                          )}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </section>

        <LinkPendingModal
          accountId={selectedAccount.id}
          row={linkTarget}
          onClose={() => setLinkTarget(null)}
          onDone={(message) => { setSuccessMsg(message); void openAccount(selectedAccount); }}
        />
        <ResetStatementModal
          account={resetOpen ? selectedAccount : null}
          onClose={() => setResetOpen(false)}
          onDone={() => void openAccount(selectedAccount)}
        />

        <Modal
          open={showImportModal}
          onClose={() => setShowImportModal(false)}
          title={`Importar extracto bancario (${selectedAccount.name})`}
          contentStyle={{ maxWidth: 820, maxHeight: "90vh", overflowY: "auto" }}
          footer={(
            <>
              <button type="button" className="btn ghost" onClick={() => setShowImportModal(false)}>
                Cancelar
              </button>
              <button
                type="button"
                className="btn btn-primary"
                disabled={importLoading || (!importBase64 && !importCsv.trim()) || importRequiresMapping}
                onClick={handleConfirmImport}
              >
                {importLoading ? "Procesando…" : "Confirmar importación"}
              </button>
            </>
          )}
        >
              <p className="muted t-small" style={{ marginTop: 0 }}>
                Subí el CSV del banco. Si el formato no se reconoce, mapeás las columnas una sola vez.
                También podés descargar la <strong>plantilla LealControl</strong> (Fecha;Tipo;Importe;Descripcion;Referencia;Saldo).
              </p>

              <div style={{ display: "flex", gap: 8, flexWrap: "wrap", marginBottom: 14 }}>
                <button
                  type="button"
                  className="btn btn-outline"
                  onClick={() => void api.downloadFinanceBankTemplate().catch((e) => setError(e.message))}
                >
                  Descargar plantilla CSV
                </button>
              </div>

              <div style={{ display: "flex", flexDirection: "column", gap: 12, marginBottom: 16 }}>
                <label>
                  <strong>Seleccionar archivo CSV:</strong>
                  <input
                    type="file"
                    accept=".csv,.txt,.xls,.xlsx"
                    onChange={handleFileChange}
                    style={{ marginTop: 6, display: "block" }}
                  />
                </label>

                <label>
                  <strong>O pegar contenido CSV:</strong>
                  <textarea
                    rows={4}
                    value={importCsv}
                    onChange={async (e) => {
                      const text = e.target.value;
                      setImportCsv(text);
                      setImportBase64("");
                      if (text.trim()) {
                        try {
                          const preview = await api.previewFinanceBankImport(selectedAccount.id, { csvContent: text });
                          applyPreviewResult(preview);
                        } catch {
                          setImportPreview([]);
                          setImportSummary(null);
                        }
                      }
                    }}
                    placeholder="Pegar filas del CSV aquí..."
                    style={{ width: "100%" }}
                  />
                </label>
              </div>

              {importRequiresMapping && (
                <div style={{ marginBottom: 16, padding: 12, border: "1px solid var(--lc-warn-bg)", background: "var(--lc-warn-bg)", borderRadius: 8 }}>
                  <h4 style={{ margin: "0 0 8px 0" }}>Mapear columnas (se guarda para esta cuenta)</h4>
                  <p className="muted t-small" style={{ marginTop: 0 }}>
                    Encabezados detectados: {(importHeaders || []).join(" · ") || "—"}
                  </p>
                  <div className="grid-2" style={{ gap: 10 }}>
                    {(
                      [
                        ["date", "Fecha *"],
                        ["description", "Descripción / detalle"],
                        ["debit", "Débito / egreso"],
                        ["credit", "Crédito / ingreso"],
                        ["amount", "Importe único"],
                        ["tipo", "Tipo (Credito/Debito)"],
                        ["reference", "Referencia / nro operación"],
                        ["balance", "Saldo (opcional)"]
                      ] as const
                    ).map(([key, label]) => (
                      <label key={key}>
                        {label}
                        <select
                          value={(columnMap as any)[key]}
                          onChange={(e) => setColumnMap({ ...columnMap, [key]: e.target.value })}
                        >
                          <option value="">—</option>
                          {importHeaders.map((h, idx) => (
                            <option key={`${h}-${idx}`} value={String(idx)}>
                              {idx}: {h || `(columna ${idx})`}
                            </option>
                          ))}
                        </select>
                      </label>
                    ))}
                  </div>
                  <div className="toolbar" style={{ justifyContent: "flex-end", marginTop: 12 }}>
                    <button
                      type="button"
                      className="btn btn-primary"
                      disabled={profileSaving}
                      onClick={() => void saveColumnProfileAndPreview()}
                    >
                      {profileSaving ? "Guardando…" : "Guardar perfil y previsualizar"}
                    </button>
                  </div>
                </div>
              )}

              {importSummary && !importRequiresMapping && (
                <div className="t-small" style={{ display: "flex", gap: 12, flexWrap: "wrap", marginBottom: 12 }}>
                  <span>Nuevas: <strong>{(importSummary.valid || 0) - (importSummary.duplicates || 0) - (importSummary.systemMatches || 0) - (importSummary.ambiguousMatches || 0)}</strong></span>
                  <span>Duplicadas: <strong>{importSummary.duplicates || 0}</strong></span>
                  <span>Match sistema: <strong>{importSummary.systemMatches || 0}</strong></span>
                  {(importSummary.ambiguousMatches || 0) > 0 && (
                    <span className="t-warn">Ambiguas: <strong>{importSummary.ambiguousMatches}</strong></span>
                  )}
                  {(importSummary.rejected || 0) > 0 && (
                    <span className="t-danger">Rechazadas: <strong>{importSummary.rejected}</strong></span>
                  )}
                </div>
              )}

              {importPreview.length > 0 && !importRequiresMapping && (
                <div style={{ marginBottom: 16 }}>
                  <h4 style={{ margin: "0 0 8px 0" }}>Vista previa ({importPreview.length} filas):</h4>
                  <div className="table-wrap" style={{ maxHeight: 260, overflowY: "auto" }}>
                    <table>
                      <thead>
                        <tr>
                          <th>Fecha</th>
                          <th>Movimiento</th>
                          <th>Estado</th>
                          <th>Tipo</th>
                          <th className="t-right">Importe</th>
                        </tr>
                      </thead>
                      <tbody>
                        {importPreview.slice(0, 20).map((row, idx) => (
                          <tr key={idx}>
                            <td>{row.operationDateUtc ? businessDate(row.operationDateUtc) : "—"}</td>
                            <td>
                              <strong>{row.description}</strong>
                              {row.externalReference && (
                                <small className="muted t-small" style={{ display: "block" }}>
                                  Ref: {row.externalReference}
                                </small>
                              )}
                              {row.status === "match" && row.matchedSystemDateUtc && (
                                <small className="t-small t-info" style={{ display: "block", marginTop: 2 }}>
                                  Matchea con movimiento del sistema del{" "}
                                  {businessDate(row.matchedSystemDateUtc)}
                                  {row.matchedSystemDescription ? ` · ${row.matchedSystemDescription}` : ""}
                                </small>
                              )}
                              {row.error && (
                                <small className="t-danger" style={{ display: "block" }}>{row.error}</small>
                              )}
                            </td>
                            <td>
                              <span className="t-small t-strong" style={{ color:
                                  row.status === "match" ? "#0369a1"
                                    : row.status === "duplicate" ? "#64748b"
                                      : row.status === "ambiguous" ? "#b45309"
                                        : row.status === "error" ? "#dc2626"
                                          : "#059669" }}>
                                {row.status === "match" ? "Match sistema"
                                  : row.status === "duplicate" ? "Duplicada"
                                    : row.status === "ambiguous" ? "Ambiguo"
                                      : row.status === "error" ? "Error"
                                        : "Nueva"}
                              </span>
                            </td>
                            <td>{row.kind === 0 || row.kind === "Credit" ? "Ingreso" : "Egreso"}</td>
                            <td className="t-right t-strong" style={{ color: row.kind === 0 || row.kind === "Credit" ? "#059669" : "#dc2626" }}>
                              {money(row.amount || 0, selectedAccount.currency)}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  {importPreview.length > 20 && (
                    <small className="muted" style={{ display: "block", marginTop: 4 }}>
                      … y {importPreview.length - 20} filas más.
                    </small>
                  )}
                </div>
              )}

        </Modal>

        <Modal
          open={!!modalMovement}
          onClose={() => setModalMovement(null)}
          title="🏷️ Clasificar Movimiento Bancario"
          contentStyle={{ maxWidth: 500 }}
          footer={modalMovement ? (
            <>
              <button type="button" className="btn ghost" onClick={() => setModalMovement(null)}>
                Cancelar
              </button>
              <button
                type="button"
                className="btn btn-primary"
                disabled={actionBusy !== null || !modalConceptId}
                onClick={handleSaveModalClassification}
              >
                {actionBusy === modalMovement.id ? "Guardando..." : "✓ Confirmar Clasificación"}
              </button>
            </>
          ) : undefined}
        >
              {modalMovement ? (
              <>
              <div className="box t-small" style={{ marginBottom: "16px" }}>
                <div><strong>Fecha:</strong> {businessDate(modalMovement.operationDateUtc)}</div>
                <div><strong>Leyenda extracto:</strong> {modalMovement.description}</div>
                <div>
                  <strong>Importe:</strong>{" "}
                  <span className="t-strong" style={{ color: modalMovement.kind === "Credit" ? "#059669" : "#dc2626" }}>
                    {modalMovement.kind === "Credit" ? "+" : "−"}{money(modalMovement.amount, modalMovement.currency)}
                  </span>
                </div>
              </div>

              <div style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
                <label>
                  <strong>Concepto de Tesorería *</strong>
                  <select
                    value={modalConceptId}
                    onChange={(e) => setModalConceptId(e.target.value)}
                    style={{ width: "100%", marginTop: "4px" }}
                  >
                    <option value="">-- Seleccionar concepto --</option>
                    {concepts.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name} ({c.code})
                      </option>
                    ))}
                  </select>
                </label>

                <label style={{ gap: "8px", alignItems: "center", marginTop: 4 }}>
                  <input
                    type="checkbox"
                    checked={modalCreateRule}
                    onChange={(e) => setModalCreateRule(e.target.checked)}
                  />
                  <span>Crear regla para clasificar automáticamente en el futuro</span>
                </label>

                {modalCreateRule && (
                  <div className="t-small" style={{ padding: "10px", background: "var(--lc-warn-bg)", borderRadius: "6px", border: "1px solid var(--lc-warn-bg)" }}>
                    <label>
                      <strong>Texto a reconocer en futuros extractos:</strong>
                      <input
                        type="text"
                        value={modalPattern}
                        onChange={(e) => setModalPattern(e.target.value.toUpperCase())}
                        style={{ width: "100%", marginTop: "4px" }}
                      />
                    </label>
                    <small className="muted" style={{ display: "block", marginTop: "4px" }}>
                      Cada vez que un extracto contenga este texto en <em>{selectedAccount.name}</em>, se sugerirá este concepto automáticamente.
                    </small>
                  </div>
                )}
              </div>
              </>
              ) : null}
        </Modal>

        <Modal
          open={showManualMovement}
          onClose={() => setShowManualMovement(false)}
          title={
            isManualAccount(selectedAccount)
              ? `+ Cargar movimiento (${selectedAccount.name})`
              : `+ Expectativa bancaria (${selectedAccount.name})`
          }
          footer={(
            <>
              <button type="button" className="btn ghost" onClick={() => setShowManualMovement(false)}>
                Cancelar
              </button>
              <button
                type="button"
                className="btn btn-primary"
                disabled={manualBusy}
                onClick={() => void createManualMovement()}
              >
                {manualBusy ? "Guardando…" : "Guardar"}
              </button>
            </>
          )}
        >
          <p className="muted" style={{ marginTop: 0 }}>
            {isManualAccount(selectedAccount)
              ? "Cuenta en modo manual: cada movimiento se carga acá y luego se clasifica."
              : "Se registra como expectativa del sistema (PendingBank). Al importar el extracto se matchea por importe, fecha ±2 días y referencia — no se duplica."}
          </p>
          <div className="grid-2" style={{ gap: 12 }}>
            <label>
              Tipo
              <select
                value={manualForm.kind}
                onChange={(e) =>
                  setManualForm({ ...manualForm, kind: e.target.value as "Credit" | "Debit" })
                }
              >
                <option value="Credit">Ingreso (crédito)</option>
                <option value="Debit">Egreso (débito)</option>
              </select>
            </label>
            <label>
              Importe
              <input
                value={manualForm.amount}
                onChange={(e) => setManualForm({ ...manualForm, amount: e.target.value })}
                inputMode="decimal"
              />
            </label>
            <label>
              Fecha
              <input
                type="date"
                value={manualForm.operationDate}
                onChange={(e) => setManualForm({ ...manualForm, operationDate: e.target.value })}
              />
            </label>
            <label>
              Referencia externa {!isManualAccount(selectedAccount) ? "(recomendada)" : ""}
              <input
                value={manualForm.externalReference}
                onChange={(e) => setManualForm({ ...manualForm, externalReference: e.target.value })}
                placeholder="Nro de operación / transferencia"
              />
            </label>
            <label style={{ gridColumn: "1 / -1" }}>
              Descripción *
              <input
                value={manualForm.description}
                onChange={(e) => setManualForm({ ...manualForm, description: e.target.value })}
                placeholder="Ej.: Transferencia cobro cliente / Pago sueldos"
              />
            </label>
          </div>
        </Modal>
      </div>
    );
  }

  return (
    <div className="page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">FINANZAS · TESORERÍA</span>
          <h1>Bancos y Cajas</h1>
          <p className="muted">
            Creá cuentas en modo extracto o manual. El modo se elige al alta y no se mezcla.
          </p>
        </div>
        <div className="toolbar">
          <button className="btn" onClick={() => setShowAccountForm((v) => !v)}>
            {showAccountForm ? "Cerrar" : "+ Nueva cuenta"}
          </button>
          {isAdmin && (
            <button className="btn btn-outline" onClick={() => setTreasuryResetOpen(true)} title="Borrar operaciones de prueba y dejar los saldos de las cuentas en cero">
              ⚠ Reiniciar Compras y Finanzas
            </button>
          )}
        </div>
      </div>
      <TreasuryResetModal
        open={treasuryResetOpen}
        onClose={() => setTreasuryResetOpen(false)}
        onDone={() => { setSuccessMsg("Compras y Finanzas reiniciadas. Las cuentas y billeteras quedaron con saldo cero."); void reloadAccounts(); }}
      />
      {error && <div className="alert">{error}</div>}
      {successMsg && <div className="alert">{successMsg}</div>}
      {showAccountForm && (
        <section className="card pad" style={{ marginBottom: 22 }}>
          <h2>Nueva cuenta financiera</h2>
          <div className="grid-2">
            <label>
              Nombre
              <input
                value={accountForm.name}
                onChange={(e) => setAccountForm({ ...accountForm, name: e.target.value })}
                placeholder="Banco Galicia - Cuenta corriente"
              />
            </label>
            <label>
              Tipo
              <select
                value={accountForm.type}
                onChange={(e) => setAccountForm({ ...accountForm, type: e.target.value })}
              >
                <option value="Bank">Banco</option>
                <option value="Cash">Caja</option>
                <option value="Wallet">Billetera virtual</option>
                <option value="Investment">Inversión</option>
              </select>
            </label>
            <label>
              Moneda
              <select
                value={accountForm.currency}
                onChange={(e) => setAccountForm({ ...accountForm, currency: e.target.value })}
              >
                <option>ARS</option>
                <option>USD</option>
                <option>EUR</option>
              </select>
            </label>
            <label>
              Saldo inicial
              <input
                type="number"
                value={accountForm.openingBalance}
                onChange={(e) => setAccountForm({ ...accountForm, openingBalance: e.target.value })}
              />
            </label>
            <label style={{ gridColumn: "1 / -1" }}>
              Cómo vas a cargar movimientos *
              <select
                value={accountForm.bookingMode}
                onChange={(e) =>
                  setAccountForm({
                    ...accountForm,
                    bookingMode: e.target.value as "Statement" | "Manual"
                  })
                }
              >
                <option value="Statement">Con extracto bancario (CSV / importación)</option>
                <option value="Manual">Manual (movimientos uno a uno)</option>
              </select>
            </label>
          </div>
          <p className="muted t-small" style={{ marginTop: 10 }}>
            {accountForm.bookingMode === "Manual"
              ? "No podrás importar extractos. Solo carga manual de movimientos."
              : "Importás extractos CSV. También podés cargar expectativas manuales que se matchean al importar."}
          </p>
          <div className="toolbar" style={{ justifyContent: "flex-end", marginTop: 14 }}>
            <button className="btn btn-outline" onClick={() => setShowAccountForm(false)}>
              Cancelar
            </button>
            <button className="btn" disabled={accountBusy} onClick={() => void createAccount()}>
              Guardar cuenta
            </button>
          </div>
        </section>
      )}
      <div className="account-cards">
        {accounts.map((x) => (
          <button className="account-card" key={x.id} onClick={() => void openAccount(x)}>
            <div className="account-card-title">
              <span className="account-icon">▦</span>
              <strong>{x.name}</strong>
            </div>
            <span className="muted">
              {x.type} · {x.currency} · {isManualAccount(x) ? "Manual" : "Extracto"}
            </span>
            <div className="account-card-footer">
              <strong className={x.balance < 0 ? "negative" : ""}>{money(x.balance, x.currency)}</strong>
              <span>Ver cuenta →</span>
            </div>
          </button>
        ))}
      </div>
    </div>
  );
}
