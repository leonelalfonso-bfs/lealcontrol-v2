import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../api/client";
import type { CustomerSummary, PurchaseInvoice } from "../api/types";
import { QuickCreateChequeModal } from "../components/QuickCreateChequeModal";
import { Modal } from "../components/ui/Modal";

import { CustomerPicker } from "../components/pickers";
import { todayAr, businessDate } from "../lib/dates";
import { documentLabel } from "../lib/documents";
import { pendingOf } from "../lib/purchasePayments";

type Account = {
  id: string;
  name: string;
  currency: string;
  type: string;
  balance: number;
  isActive: boolean;
};

type PaymentLine = {
  id: string;
  method: "BankTransfer" | "Cash" | "ChequeOwn" | "ChequeThirdParty" | "Retention";
  amount: number;
  currency: string;
  accountId?: string;
  bankMovementId?: string;
  chequeId?: string;
  conceptId?: string;
  retentionType?: string;
  retentionCertificate?: string;
  notes?: string;
};

/** Factura con su saldo pendiente de pago. */
type PendingInvoice = PurchaseInvoice & { pending: number };

type ImputationRow = {
  invoice: PendingInvoice;
  selected: boolean;
  /** En la moneda del pago; null = todo el saldo, a la cotización vigente. */
  amountImputed: number | null;
};

const round2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;

const money = (n: number, c = "ARS") =>
  new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);

const METHOD_LABELS: Record<PaymentLine["method"], string> = {
  BankTransfer: "Transferencia",
  Cash: "Efectivo",
  ChequeThirdParty: "Cheque cartera",
  ChequeOwn: "Cheque propio",
  Retention: "Retención"
};

const newLineId = () => Math.random().toString(36).substring(2, 9);

/** Factura o facturas (hasta 4, de la más vieja a la más nueva) cuyo saldo suma exactamente el importe; null si no hay. */
function invoicesForAmount(invoices: PendingInvoice[], amount: number): string[] | null {
  const cents = (n: number) => Math.round(n * 100);
  const target = cents(amount);
  const sorted = [...invoices].sort((a, b) => a.issueDate.localeCompare(b.issueDate)).slice(0, 15);
  const search = (start: number, remaining: number, chosen: PendingInvoice[]): string[] | null => {
    if (remaining === 0 && chosen.length > 0) return chosen.map((i) => i.id);
    if (remaining < 0 || chosen.length === 4) return null;
    for (let i = start; i < sorted.length; i++) {
      const found = search(i + 1, remaining - cents(sorted[i].pending), [...chosen, sorted[i]]);
      if (found) return found;
    }
    return null;
  };
  const single = sorted.find((i) => cents(i.pending) === target);
  return single ? [single.id] : search(0, target, []);
}

export function PaymentOrderFormPage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const initialSupplierId = searchParams.get("supplierId");
  const initialChequeId = searchParams.get("chequeId");
  const initialMovementId = searchParams.get("movementId");
  const initialAccountId = searchParams.get("accountId");
  const initialAmount = searchParams.get("amount");

  // Moneda del pago y cotización del día del pago (BNA divisa vendedor del día anterior; se puede cambiar).
  const [currency, setCurrency] = useState<"ARS" | "USD">("ARS");
  const [bnaRate, setBnaRate] = useState(0);
  const [rateInput, setRateInput] = useState("");
  const rate = Number(rateInput.replace(",", ".")) || bnaRate;

  const [suppliers, setSuppliers] = useState<CustomerSummary[]>([]);
  const [selectedSupplierId, setSelectedSupplierId] = useState<string>(initialSupplierId || "");
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [availableCheques, setAvailableCheques] = useState<any[]>([]);
  const [ownCheques, setOwnCheques] = useState<any[]>([]);
  const [availableMovements, setAvailableMovements] = useState<any[]>([]);
  const [movementConceptFilter, setMovementConceptFilter] = useState<string>("");
  const [movementAccountFilter, setMovementAccountFilter] = useState<string>("");
  const [loadingMovements, setLoadingMovements] = useState(false);
  const [concepts, setConcepts] = useState<any[]>([]);
  const [purchaseInvoices, setPurchaseInvoices] = useState<PendingInvoice[]>([]);
  const [createChequeLineId, setCreateChequeLineId] = useState<string | null>(null);
  const [lineEditorOpen, setLineEditorOpen] = useState(false);
  const [editingLineId, setEditingLineId] = useState<string | null>(null);
  const [draftLine, setDraftLine] = useState<PaymentLine | null>(null);
  const [draftAmountText, setDraftAmountText] = useState("");
  const [lineEditorError, setLineEditorError] = useState<string | null>(null);

  const [paymentDate, setPaymentDate] = useState<string>(
    todayAr()
  );
  const [notes, setNotes] = useState<string>("");
  useEffect(() => {
    let cancelled = false;
    setBnaRate(0);
    api.getBnaRate("divisa", paymentDate)
      .then((r) => { if (!cancelled) setBnaRate(r?.previous?.sell ?? 0); })
      .catch(() => undefined);
    return () => { cancelled = true; };
  }, [paymentDate]);

  // Imputations
  const [imputations, setImputations] = useState<ImputationRow[]>([]);

  // Payment Lines
  const [lines, setLines] = useState<PaymentLine[]>([]);

  // State
  const [loading, setLoading] = useState<boolean>(true);
  const [saving, setSaving] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);

  const loadAvailableMovements = async (accountId?: string, conceptId?: string) => {
    setLoadingMovements(true);
    try {
      const account = accountId && accountId.trim() ? accountId : undefined;
      const concept = conceptId && conceptId.trim() ? conceptId : undefined;
      const movs = await api.listPaymentAvailableMovements(account, concept);
      setAvailableMovements(Array.isArray(movs) ? movs : []);
    } catch {
      setAvailableMovements([]);
    } finally {
      setLoadingMovements(false);
    }
  };

  const expenseConcepts = useMemo(
    () => concepts.filter((c) => c.usableIn === "PaymentOrder" && (c.direction === "Expense" || c.direction === "Both")),
    [concepts]
  );

  const filteredAvailableMovements = useMemo(() => {
    const sameCurrency = availableMovements.filter((m) => (m.currency || "ARS") === currency);
    if (!movementAccountFilter) return sameCurrency;
    return sameCurrency.filter((m) => String(m.accountId || "") === movementAccountFilter);
  }, [availableMovements, movementAccountFilter, currency]);

  useEffect(() => {
    if (!movementConceptFilter) return;
    void loadAvailableMovements(movementAccountFilter || "", movementConceptFilter);
  }, [movementConceptFilter, movementAccountFilter]);

  // Load initial data
  useEffect(() => {
    async function init() {
      setLoading(true);
      try {
        const [dirRes, accRes, chqRes, invRes, concRes, ordersRes] = await Promise.all([
          api.listAllCustomers("supplier"),
          api.listFinanceAccounts().catch(() => [] as Account[]),
          api.listReceivedCheques().catch(() => [] as any[]),
          api.listPurchaseInvoices("", "").catch(() => [] as PurchaseInvoice[]),
          api.listFinanceConcepts().catch(() => [] as any[]),
          api.listPaymentOrders().catch(() => [] as any[])
        ]);

        const supps = (dirRes || []).filter((d) => d.isSupplier);
        setSuppliers(supps);
        setAccounts(accRes || []);
        const allCheques = chqRes || [];
        setAvailableCheques(
          allCheques.filter(
            (c) =>
              (c.status === 0 || c.status === "Available" || c.status === "En cartera") &&
              (c.direction == null || c.direction === "Received") &&
              // Solo se endosa lo que ya entró por un recibo de cobranza.
              !!c.collectionReceiptId
          )
        );
        setOwnCheques(
          allCheques.filter(
            (c) =>
              c.direction === "Issued" && !c.paymentOrderId &&
              (c.status === "Issued" || c.status === "Available" || c.status === "Emitido")
          )
        );
        // Solo lo que falta pagar: vigentes, con saldo; el monto a imputar propuesto es ese saldo.
        setPurchaseInvoices((invRes || [])
          .filter((inv) => inv.status !== "Cancelled" && !inv.invoiceType?.startsWith("NC"))
          .map((inv) => ({ ...inv, pending: pendingOf(inv, ordersRes || []) }))
          .filter((inv) => inv.pending > 0.01));
        const activeConcepts = (concRes || []).filter((c: any) => c.isActive);
        setConcepts(activeConcepts);
        const defaultPago = activeConcepts.find((c: any) => c.code === "PAGO_PROVEEDOR")
          || activeConcepts.find((c: any) => c.direction === "Expense");
        const defaultConceptId = defaultPago?.id || "";
        if (defaultConceptId) {
          setMovementConceptFilter(defaultConceptId);
        }

        // Initial default line: Bank Transfer with first active bank account or from query params
        if (initialMovementId) {
          const parsedAmount = initialAmount ? parseFloat(initialAmount) || 0 : 0;
          setLines([
            {
              id: newLineId(),
              method: "BankTransfer",
              amount: parsedAmount,
              currency: "ARS",
              accountId: initialAccountId || undefined,
              bankMovementId: initialMovementId,
              conceptId: defaultConceptId || undefined,
              notes: ""
            }
          ]);
          if (initialAccountId) setMovementAccountFilter(initialAccountId);
          void loadAvailableMovements(initialAccountId || "", defaultConceptId);
        } else if (initialChequeId) {
          // Desde la cartera: el cheque propio ya asignado al proveedor, o uno recibido para endosar, entra como medio de pago.
          const chq = allCheques.find((c) => c.id === initialChequeId
            && ((c.direction === "Issued" && !c.paymentOrderId) || (c.direction === "Received" && c.status === "Available")));
          const own = chq?.direction === "Issued";
          setLines(chq ? [{
            id: newLineId(),
            method: own ? "ChequeOwn" : "ChequeThirdParty",
            amount: chq.amount,
            currency: chq.currency || "ARS",
            chequeId: chq.id,
            notes: `${own ? "Cheque propio" : "Endoso cheque"} N° ${chq.checkNumber} - ${chq.bankName || "Banco"} - Vto: ${chq.dueDateUtc ? businessDate(chq.dueDateUtc) : "s/d"}`
          }] : []);
        } else {
          setLines([]);
          if (defaultConceptId) {
            void loadAvailableMovements("", defaultConceptId);
          }
        }
      } catch (e) {
        setError(e instanceof Error ? e.message : "Error al cargar datos maestros.");
      } finally {
        setLoading(false);
      }
    }
    void init();
  }, []);

  // Update imputations when supplier changes
  useEffect(() => {
    if (!selectedSupplierId) {
      setImputations([]);
      return;
    }

    const supplierInvoices = purchaseInvoices.filter(
      (inv) => inv.supplierId === selectedSupplierId
    );

    const rows: ImputationRow[] = supplierInvoices.map((inv) => ({
      invoice: inv,
      selected: false,
      amountImputed: null
    }));

    // Desde la conciliación (débito del banco con importe): propone la factura o las facturas pendientes que suman ese importe.
    const target = initialMovementId && initialAmount && selectedSupplierId === initialSupplierId ? Number(initialAmount) : 0;
    const proposal = target > 0 ? invoicesForAmount(rows.filter((r) => r.invoice.status === "Recorded" && r.invoice.currency !== "USD").map((r) => r.invoice), target) : null;
    setImputations(proposal ? rows.map((r) => (proposal.includes(r.invoice.id) ? { ...r, selected: true } : r)) : rows);
    if (proposal) setInfo(`Se propusieron ${proposal.length} factura(s) que suman el importe del débito del banco. Revisalas antes de guardar.`);
  }, [selectedSupplierId, purchaseInvoices]);

  const selectedSupplier = useMemo(
    () => suppliers.find((s) => s.id === selectedSupplierId),
    [suppliers, selectedSupplierId]
  );

  /** Saldo de la factura en la moneda del pago; null si no se puede pagar así (pesos con dólares, o falta la cotización). */
  const maxOf = (row: ImputationRow): number | null =>
    row.invoice.currency === "USD"
      ? currency === "USD" ? row.invoice.pending : rate > 1 ? round2(row.invoice.pending * rate) : null
      : currency === "ARS" ? row.invoice.pending : null;
  const amountOf = (row: ImputationRow) => row.amountImputed ?? maxOf(row) ?? 0;
  const usdOf = (row: ImputationRow) => row.amountImputed === null || amountOf(row) === maxOf(row) ? row.invoice.pending : round2(amountOf(row) / rate);
  const selectedRows = imputations.filter((i) => i.selected && maxOf(i) !== null);
  const paysDollarsInPesos = currency === "ARS" && selectedRows.some((i) => i.invoice.currency === "USD");
  /** Pesos de más (o de menos) contra la cotización de cada factura: lo documenta la ND o NC del proveedor. */
  const exchangeDifference = currency === "ARS"
    ? round2(selectedRows.filter((i) => i.invoice.currency === "USD" && (i.invoice.exchangeRate ?? 0) > 1)
      .reduce((sum, i) => sum + amountOf(i) - usdOf(i) * i.invoice.exchangeRate, 0))
    : 0;
  const changeCurrency = (next: "ARS" | "USD") => {
    setCurrency(next);
    setImputations((prev) => prev.map((r) => ({ ...r, selected: false, amountImputed: null })));
    setLines([]);
  };

  // Totals calculations
  const totalImputed = round2(selectedRows.reduce((sum, i) => sum + amountOf(i), 0));

  const totalPaymentLines = useMemo(
    () => round2(lines.reduce((sum, l) => sum + (Number(l.amount) || 0), 0)),
    [lines]
  );

  // El total es lo que se paga. Lo que pasa de las facturas queda a cuenta del proveedor, para aplicarlo después.
  const totalOrderAmount = Math.max(totalImputed, totalPaymentLines);
  const difference = totalImputed > 0 ? round2(totalPaymentLines - totalImputed) : 0;

  // Retención de Ganancias (RG 830): se calcula sola con el proveedor, las facturas y la fecha; el servidor la vuelve a calcular.
  const [withholding, setWithholding] = useState<{ amount: number; detail: string; code: string } | null>(null);
  const imputedKey = selectedRows.map((i) => `${i.invoice.id}:${amountOf(i)}`).join("|");
  // La retención se calcula siempre en pesos.
  const fx = currency === "USD" ? rate : 1;
  // Se retiene sobre todo lo que se paga, también sobre lo que queda a cuenta: la misma base que controla el servidor.
  const baseAmount = totalOrderAmount;
  useEffect(() => {
    if (!selectedSupplierId || baseAmount <= 0 || fx <= 0) { setWithholding(null); return; }
    const timer = setTimeout(() => {
      api.previewWithholding({
        supplierId: selectedSupplierId, date: new Date(paymentDate).toISOString(), amount: round2(baseAmount * fx),
        imputations: selectedRows.map((i) => ({ purchaseInvoiceId: i.invoice.id, amountImputed: round2(amountOf(i) * fx) }))
      }).then((res) => {
        const amount = res.applies ? res.amount : 0;
        setWithholding(res.applies ? { amount, detail: res.detail, code: res.code } : null);
        const lineAmount = round2(amount / fx);
        setLines((prev) => {
          const others = prev.filter((l) => l.retentionType !== "GAN");
          const current = prev.find((l) => l.retentionType === "GAN");
          if (amount <= 0) return current ? others : prev;
          if (current?.amount === lineAmount) return prev;
          return [...others, { id: current?.id || newLineId(), method: "Retention", amount: lineAmount, currency, retentionType: "GAN", notes: `Ganancias RG 830 · régimen ${res.applies ? res.code : ""}` }];
        });
      }).catch(() => setWithholding(null));
    }, 400);
    return () => clearTimeout(timer);
  }, [selectedSupplierId, paymentDate, imputedKey, baseAmount, fx]);

  // Handlers for Imputations
  const toggleSelectInvoice = (idx: number) => {
    setImputations((prev) => {
      const next = [...prev];
      const current = next[idx];
      const newSelected = !current.selected;
      next[idx] = {
        ...current,
        selected: newSelected,
        amountImputed: null
      };
      return next;
    });
  };

  const handleImputedAmountChange = (idx: number, val: number) => {
    setImputations((prev) => {
      const next = [...prev];
      next[idx] = {
        ...next[idx],
        amountImputed: val,
        selected: val > 0
      };
      return next;
    });
  };

  const handleSelectAllInvoices = () => {
    setImputations((prev) =>
      prev.map((r) => ({
        ...r,
        selected: maxOf(r) !== null,
        amountImputed: null
      }))
    );
  };

  // Handlers for Payment Lines
  const patchDraft = (patch: Partial<PaymentLine>) => {
    setDraftLine((prev) => {
      if (!prev) return prev;
      const updated = { ...prev, ...patch };
      if (patch.conceptId && updated.method === "BankTransfer") {
        setMovementConceptFilter(patch.conceptId);
      }
      return updated;
    });
  };

  const closeLineEditor = () => {
    setLineEditorOpen(false);
    setEditingLineId(null);
    setDraftLine(null);
    setDraftAmountText("");
    setLineEditorError(null);
  };

  const openLineEditor = (method: PaymentLine["method"], existing?: PaymentLine) => {
    const firstAcc = accounts.find((a) => a.isActive && a.currency === currency);
    const defaultConcept = concepts.find((c) => c.code === "PAGO_PROVEEDOR") || expenseConcepts[0];
    setLineEditorError(null);
    if (existing) {
      setEditingLineId(existing.id);
      setDraftLine({ ...existing });
      setDraftAmountText(existing.amount > 0 ? String(existing.amount) : "");
      if (existing.method === "BankTransfer") {
        void loadAvailableMovements(
          existing.accountId || movementAccountFilter || "",
          existing.conceptId || movementConceptFilter || defaultConcept?.id || ""
        );
      }
    } else {
      const remaining = Math.max(0, round2(totalImputed - totalPaymentLines));
      setEditingLineId(null);
      setDraftLine({
        id: newLineId(),
        method,
        amount: remaining,
        currency,
        accountId: firstAcc?.id,
        conceptId: defaultConcept?.id,
        retentionType: method === "Retention" ? "Ganancias" : undefined,
        notes: ""
      });
      setDraftAmountText(remaining > 0 ? String(remaining) : "");
      if (method === "BankTransfer") {
        void loadAvailableMovements(
          movementAccountFilter || "",
          movementConceptFilter || defaultConcept?.id || ""
        );
      }
    }
    setLineEditorOpen(true);
  };

  const saveLineEditor = () => {
    if (!draftLine) return;
    const parsedAmount = Number(String(draftAmountText).replace(",", "."));
    if (!(parsedAmount > 0)) {
      setLineEditorError("Indicá un importe mayor a cero.");
      return;
    }
    if (
      (draftLine.method === "ChequeThirdParty" || draftLine.method === "ChequeOwn") &&
      !draftLine.chequeId
    ) {
      setLineEditorError("Seleccioná o creá un cheque.");
      return;
    }
    if (draftLine.method === "BankTransfer" && draftLine.bankMovementId && !(draftLine.conceptId || movementConceptFilter)) {
      setLineEditorError("Elegí la cartera (concepto) para la transferencia vinculada.");
      return;
    }

    const toSave: PaymentLine = {
      ...draftLine,
      amount: parsedAmount,
      conceptId: draftLine.conceptId || movementConceptFilter || undefined
    };

    if (editingLineId) {
      setLines((prev) => prev.map((l) => (l.id === editingLineId ? { ...toSave, id: editingLineId } : l)));
    } else {
      setLines((prev) => [...prev, toSave]);
    }
    closeLineEditor();
  };

  const removeLine = (id: string) => {
    setLines((prev) => prev.filter((l) => l.id !== id));
  };

  const updateLine = (id: string, patch: Partial<PaymentLine>) => {
    setLines((prev) =>
      prev.map((l) => {
        if (l.id === id) {
          const updated = { ...l, ...patch };
          if (patch.conceptId && updated.method === "BankTransfer") {
            setMovementConceptFilter(patch.conceptId);
          }
          return updated;
        }
        return l;
      })
    );
  };

  const lineDetail = (line: PaymentLine) => {
    if (line.method === "Retention") {
      return [line.retentionType, line.retentionCertificate].filter(Boolean).join(" · ") || "Sin certificado";
    }
    if (line.method === "ChequeThirdParty" || line.method === "ChequeOwn") {
      return line.notes || "Cheque seleccionado";
    }
    const account = accounts.find((a) => a.id === line.accountId);
    const parts = [account?.name, line.notes].filter(Boolean);
    return parts.join(" · ") || "Sin detalle";
  };

  // Submit Handler
  const handleSave = async () => {
    if (!selectedSupplier) {
      setError("Por favor seleccione un proveedor.");
      return;
    }

    if (totalOrderAmount <= 0) {
      setError("El importe total de la orden de pago debe ser mayor a cero.");
      return;
    }

    const bankLineMissingWallet = lines.some(
      (l) =>
        l.method === "BankTransfer" &&
        l.bankMovementId &&
        !(l.conceptId || movementConceptFilter)
    );
    if (bankLineMissingWallet) {
      setError("Elegí la cartera (concepto) para cada transferencia bancaria vinculada.");
      return;
    }

    if (rate <= 1 && (currency === "USD" || imputations.some((i) => i.selected && i.invoice.currency === "USD"))) {
      setError("Indicá la cotización del dólar del día del pago.");
      return;
    }

    if (totalImputed > 0 && difference < -0.01) {
      setError(
        `Los medios de pago (${money(totalPaymentLines, currency)}) no alcanzan para el total imputado (${money(totalImputed, currency)}). Faltan ${money(-difference, currency)}: agregá un medio de pago o bajá lo que se imputa.`
      );
      return;
    }
    if (difference > 0.01 && !window.confirm(
      `Se pagan ${money(totalPaymentLines, currency)} y las facturas elegidas suman ${money(totalImputed, currency)}.\n\nQuedan ${money(difference, currency)} a cuenta de este proveedor, para aplicar después a otro comprobante. ¿Emitir la orden?`
    )) return;

    setSaving(true);
    setError(null);

    try {
      const payload = {
        supplierId: selectedSupplier.id,
        supplierName: selectedSupplier.tradeName || selectedSupplier.legalName || "Proveedor",
        supplierTaxId: selectedSupplier.documentNumber || "",
        paymentDateUtc: new Date(paymentDate).toISOString(),
        currency,
        paymentExchangeRate: currency === "USD" || paysDollarsInPesos ? rate : null,
        amount: totalOrderAmount,
        notes: notes || undefined,
        lines: lines.map((l) => ({
          method: l.method,
          amount: Number(l.amount) || 0,
          currency,
          accountId: l.accountId || null,
          bankMovementId: l.bankMovementId || null,
          chequeId: l.chequeId || null,
          conceptId: l.conceptId || movementConceptFilter || null,
          retentionType: l.retentionType || null,
          retentionCertificate: l.retentionCertificate || null,
          notes: l.notes || null
        })),
        imputations: selectedRows
          .filter((i) => amountOf(i) > 0)
          .map((i) => ({
            purchaseInvoiceId: i.invoice.id,
            invoiceNumber: `${String(i.invoice.pointOfSale).padStart(4, "0")}-${String(i.invoice.invoiceNumber).padStart(8, "0")}`,
            invoiceTotal: i.invoice.total || 0,
            amountImputed: amountOf(i),
            amountUsd: i.invoice.currency === "USD" && currency === "ARS" ? usdOf(i) : null
          }))
      };

      const result = await api.createPaymentOrder(payload);
      navigate(`/finanzas/pagos/${result.id}/imprimir`);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo emitir la orden de pago.");
      setSaving(false);
    }
  };

  return (
    <div className="page-wide" style={{ paddingBottom: 60 }}>
      {/* Header */}
      <div className="page-head">
        <div>
          <span className="eyebrow">FINANZAS · EMISIÓN DE PAGOS</span>
          <h1>Nueva Orden de Pago a Proveedor</h1>
          <p className="muted">
            Imputación de facturas de compra y desglose de medios de pago (transferencias, cheques y retenciones).
          </p>
        </div>
        <div className="toolbar" style={{ gap: 10 }}>
          <Link className="btn btn-outline" to="/finanzas/pagos">
            ← Cancelar / Volver
          </Link>
          <button className="btn" onClick={() => void handleSave()} disabled={saving || loading}>
            {saving ? "Emitiendo..." : "💾 Emitir Orden de Pago"}
          </button>
        </div>
      </div>

      {error && <div className="alert">{error}</div>}
      {info && <div className="alert ok">{info}</div>}
      {withholding && (
        <div className="alert ok">
          Retención de Ganancias (RG 830, régimen {withholding.code}): <strong>{money(withholding.amount)}</strong> · {withholding.detail}
          {withholding.amount > 0 && " Ya está agregada como medio de pago: ajustá la transferencia por el neto."}
        </div>
      )}

      <div className="grid-2" style={{ gap: 20, alignItems: "start" }}>
        {/* Left Column: Supplier & Invoices to Impute */}
        <div style={{ display: "flex", flexDirection: "column", gap: 20 }}>
          {/* Supplier Selector Card */}
          <section className="card pad">
            <h2 style={{ margin: "0 0 12px 0" }}>1. Proveedor y Fecha</h2>
            <div className="grid-2">
              <label>
                Proveedor
                <CustomerPicker
                  role="supplier"
                  value={selectedSupplierId}
                  onChange={(id) => setSelectedSupplierId(id)}
                  options={suppliers}
                  disabled={loading}
                />
              </label>

              <label>
                Fecha de Emisión / Pago
                <input
                  type="date"
                  value={paymentDate}
                  onChange={(e) => setPaymentDate(e.target.value)}
                />
              </label>

              <label>
                Moneda del pago
                <select value={currency} onChange={(e) => changeCurrency(e.target.value as "ARS" | "USD")}>
                  <option value="ARS">Pesos</option>
                  <option value="USD">Dólares</option>
                </select>
              </label>

              {(currency === "USD" || imputations.some((i) => i.invoice.currency === "USD")) && (
                <label>
                  Cotización del día del pago
                  <input inputMode="decimal" value={rateInput} placeholder={bnaRate ? String(bnaRate) : "Ej. 1050,50"}
                    onChange={(e) => setRateInput(e.target.value)} />
                  <small className="muted">{bnaRate && !rateInput ? "BNA divisa vendedor del día anterior. Podés cambiarla." : "La que acordaste con el proveedor."}</small>
                </label>
              )}

              <label style={{ gridColumn: "span 2" }}>
                Concepto / Observaciones
                <input
                  value={notes}
                  onChange={(e) => setNotes(e.target.value)}
                  placeholder="Ej.: Cancelación factura mensual de insumos de taller..."
                />
              </label>
            </div>

            {selectedSupplier && (
              <div
                style={{
                  marginTop: 12,
                  padding: 10,
                  background: "var(--lc-surface-2, var(--lc-surface-2))",
                  borderRadius: 6,
                  fontSize: "0.84rem",
                  display: "flex",
                  gap: 16,
                  flexWrap: "wrap"
                }}
              >
                <span>
                  <strong>Razón Social:</strong> {selectedSupplier.legalName || selectedSupplier.tradeName}
                </span>
                <span>
                  <strong>CUIT:</strong> {selectedSupplier.documentNumber || "No informado"}
                </span>
                <span>
                  <strong>Condición IVA:</strong> {selectedSupplier.taxCondition || "Resp. Inscripto"}
                </span>
              </div>
            )}
          </section>

          {/* Pending Invoices Card */}
          <section className="card pad">
            <div className="toolbar" style={{ justifyContent: "space-between", marginBottom: 12 }}>
              <div>
                <h2 style={{ margin: 0 }}>2. Facturas de Compra a Cancelar</h2>
                <p className="muted t-small" style={{ margin: 0 }}>
                  Seleccione las facturas que se cancelan total o parcialmente con este pago.
                </p>
              </div>
              {imputations.length > 0 && (
                <button
                  type="button"
                  className="btn btn-outline btn-sm"
                  onClick={handleSelectAllInvoices}
                >
                  ✓ Imputar todas
                </button>
              )}
            </div>

            {!selectedSupplierId ? (
              <p className="muted t-center" style={{ padding: 20 }}>
                Seleccione un proveedor para visualizar sus facturas de compra pendientes.
              </p>
            ) : imputations.length === 0 ? (
              <div className="t-center" style={{ padding: 20 }}>
                <p className="muted">
                  Este proveedor no tiene facturas de compra pendientes de pago.
                </p>
                <small className="muted">
                  Podés emitir la Orden de Pago como <strong>Pago a Cuenta / Anticipo</strong> cargando los medios de pago a la derecha.
                </small>
              </div>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th style={{ width: 40 }}></th>
                      <th>Comprobante</th>
                      <th>Fecha</th>
                      <th className="t-right">Total Factura</th>
                      <th className="t-right" style={{ width: 140 }}>Monto a Imputar</th>
                    </tr>
                  </thead>
                  <tbody>
                    {imputations.map((row, idx) => (
                      <tr
                        key={row.invoice.id}
                        style={{
                          background: row.selected ? "rgba(16, 185, 129, 0.05)" : undefined
                        }}
                      >
                        <td>
                          <input
                            type="checkbox"
                            checked={row.selected && maxOf(row) !== null}
                            disabled={maxOf(row) === null}
                            title={maxOf(row) !== null ? undefined : row.invoice.currency === "USD" ? "Indicá la cotización del día del pago" : "Una factura en pesos se paga en pesos"}
                            onChange={() => toggleSelectInvoice(idx)}
                          />
                        </td>
                        <td>
                          <strong>
                            {documentLabel(row.invoice.invoiceType || "A")} {String(row.invoice.pointOfSale).padStart(4, "0")}-{String(row.invoice.invoiceNumber).padStart(8, "0")}
                          </strong>
                        </td>
                        <td>{businessDate(row.invoice.issueDate)}</td>
                        <td className="t-right t-strong">
                          {money(row.invoice.total || 0, row.invoice.currency || "ARS")}
                          {row.invoice.pending < row.invoice.total - 0.01 && (
                            <div className="muted t-small" style={{ fontWeight: 400 }}>Saldo {money(row.invoice.pending, row.invoice.currency || "ARS")}</div>
                          )}
                          {row.invoice.currency === "USD" && (
                            <div className="muted t-small" style={{ fontWeight: 400 }}>TC factura $ {row.invoice.exchangeRate?.toLocaleString("es-AR")}</div>
                          )}
                        </td>
                        <td className="t-right">
                          <input className="t-right"
                            type="number"
                            step="0.01"
                            min="0"
                            max={maxOf(row) ?? undefined}
                            disabled={maxOf(row) === null}
                            value={maxOf(row) === null ? "" : amountOf(row)}
                            onChange={(e) =>
                              handleImputedAmountChange(idx, parseFloat(e.target.value) || 0)
                            }
                          />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <th className="t-right" colSpan={4}>
                        Total Facturas Imputadas:
                      </th>
                      <th className="t-right t-ok">
                        {money(totalImputed, currency)}
                      </th>
                    </tr>
                  </tfoot>
                </table>
              </div>
            )}
          </section>
        </div>

        {/* Right Column: Payment Methods & Balancing */}
        <div style={{ display: "flex", flexDirection: "column", gap: 20 }}>
          {/* Payment Methods Card */}
          <section className="card pad">
            <div className="toolbar" style={{ justifyContent: "space-between", marginBottom: 14, flexWrap: "wrap", gap: 8 }}>
              <div>
                <h2 style={{ margin: 0 }}>3. Medios de Pago y Valores</h2>
                <p className="muted t-small" style={{ margin: 0 }}>
                  Lista de lo cargado. Cada medio se edita en el mismo modal.
                </p>
              </div>
              <div className="toolbar" style={{ gap: 6, flexWrap: "wrap" }}>
                <button type="button" className="btn btn-outline btn-sm" onClick={() => openLineEditor("BankTransfer")}>
                  + Transferencia
                </button>
                <button type="button" className="btn btn-outline btn-sm" onClick={() => openLineEditor("Cash")}>
                  + Efectivo
                </button>
                <button type="button" className="btn btn-outline btn-sm" onClick={() => openLineEditor("ChequeThirdParty")}>
                  + Cheque Cartera
                </button>
                <button type="button" className="btn btn-outline btn-sm" onClick={() => openLineEditor("ChequeOwn")}>
                  + Cheque Propio
                </button>
                <button type="button" className="btn btn-outline btn-sm" onClick={() => openLineEditor("Retention")}>
                  + Retención
                </button>
              </div>
            </div>

            {lines.length === 0 ? (
              <p className="muted t-center" style={{ padding: 20 }}>
                Todavía no hay medios de pago. Usá los botones de arriba para agregar el primero.
              </p>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Medio</th>
                      <th>Detalle</th>
                      <th className="t-right">Importe</th>
                      <th style={{ width: 120 }}></th>
                    </tr>
                  </thead>
                  <tbody>
                    {lines.map((line) => (
                      <tr key={line.id}>
                        <td>
                          <strong>{METHOD_LABELS[line.method]}</strong>
                        </td>
                        <td>{lineDetail(line)}</td>
                        <td className="t-right t-strong">{money(line.amount, line.currency)}</td>
                        <td>
                          <div className="toolbar" style={{ gap: 4, justifyContent: "flex-end" }}>
                            <button
                              type="button"
                              className="btn btn-outline btn-sm"
                              onClick={() => openLineEditor(line.method, line)}
                            >
                              Editar
                            </button>
                            <button
                              type="button"
                              className="btn ghost btn-sm btn-outline danger"
                              onClick={() => removeLine(line.id)}
                              title="Eliminar"
                            >
                              ✕
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <th className="t-right" colSpan={2}>
                        Total medios:
                      </th>
                      <th className="t-right t-ok">{money(totalPaymentLines, currency)}</th>
                      <th />
                    </tr>
                  </tfoot>
                </table>
              </div>
            )}
          </section>

          {/* Balance & Summary Card */}
          <section
            className="card pad"
            style={{ borderTop: "4px solid var(--lc-info)" }}
          >
            <h2 style={{ margin: "0 0 14px 0" }}>4. Resumen de la Orden de Pago</h2>

            <div style={{ display: "flex", flexDirection: "column", gap: 8 }}>
              <div style={{ display: "flex", justifyContent: "space-between" }}>
                <span className="muted">Total Facturas Imputadas:</span>
                <strong>{money(totalImputed, currency)}</strong>
              </div>

              <div style={{ display: "flex", justifyContent: "space-between" }}>
                <span className="muted">Total Medios de Pago:</span>
                <strong>{money(totalPaymentLines, currency)}</strong>
              </div>

              <hr style={{ border: "none", borderTop: "1px solid var(--lc-line, var(--lc-line))", margin: "4px 0" }} />

              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
                <span className="t-strong" style={{ fontSize: "1.05rem" }}>Total Orden de Pago:</span>
                <span className="t-strong t-ok" style={{ fontSize: "1.3rem" }}>
                  {money(totalOrderAmount, currency)}
                </span>
              </div>
              {Math.abs(exchangeDifference) >= 0.01 && (
                <div className="alert ok" style={{ margin: "8px 0 0 0" }}>
                  El dólar {exchangeDifference > 0 ? "subió" : "bajó"} desde la factura: el proveedor tiene que mandar una nota de{" "}
                  {exchangeDifference > 0 ? "débito" : "crédito"} por <strong>{money(Math.abs(exchangeDifference))}</strong>.
                  Queda pendiente en su cuenta corriente hasta que la cargues.
                </div>
              )}

              {totalImputed > 0 && (
                <div style={{ marginTop: 8 }}>
                  {Math.abs(difference) <= 0.01 ? (
                    <div
                      className="badge ok t-center t-ok t-strong"
                      style={{ display: "block", padding: "8px 12px", background: "rgba(16, 185, 129, 0.15)" }}
                    >
                      ✓ Orden Balanceada: Imputación y Medios de Pago coinciden al 100%
                    </div>
                  ) : difference > 0 ? (
                    <div className="alert warn" style={{ margin: 0 }}>
                      Sobran <strong>{money(difference, currency)}</strong>: quedan <strong>a cuenta</strong> de este proveedor. Cuando llegue otro
                      comprobante (una factura o una nota de débito), se aplican desde su cuenta corriente, en “Anticipos”.
                    </div>
                  ) : (
                    <div
                      className="badge warn t-center t-danger t-strong"
                      style={{ display: "block", padding: "8px 12px", background: "rgba(239, 68, 68, 0.12)" }}
                    >
                      ⚠️ Faltan {money(Math.abs(difference), currency)} en medios de pago
                    </div>
                  )}
                </div>
              )}
            </div>

            <div style={{ marginTop: 20 }}>
              <button
                type="button"
                className="btn"
                style={{ width: "100%" }}
                disabled={saving || loading || !selectedSupplierId}
                onClick={() => void handleSave()}
              >
                {saving ? "Procesando Orden de Pago..." : "💾 Emitir Orden de Pago"}
              </button>
            </div>
          </section>
        </div>
      </div>

      <Modal
        open={lineEditorOpen && !!draftLine}
        onClose={closeLineEditor}
        title={editingLineId ? "Editar medio de pago" : "Agregar medio de pago"}
        contentStyle={{ maxWidth: 720, width: "100%" }}
        footer={(
          <>
            <button type="button" className="btn ghost" onClick={closeLineEditor}>
              Cancelar
            </button>
            <button type="button" className="btn btn-primary" onClick={saveLineEditor}>
              {editingLineId ? "Guardar cambios" : "Agregar a la lista"}
            </button>
          </>
        )}
      >
        {draftLine && (
          <div className="grid-2" style={{ gap: 10 }}>
            {lineEditorError && (
              <div className="alert" style={{ gridColumn: "span 2" }}>
                {lineEditorError}
              </div>
            )}

            <label>
              Medio de Pago
              <select
                value={draftLine.method}
                onChange={(e) => {
                  const method = e.target.value as PaymentLine["method"];
                  patchDraft({
                    method,
                    bankMovementId: undefined,
                    chequeId: undefined,
                    retentionType: method === "Retention" ? draftLine.retentionType || "Ganancias" : undefined
                  });
                  if (method === "BankTransfer") {
                    void loadAvailableMovements(
                      draftLine.accountId || movementAccountFilter || "",
                      draftLine.conceptId || movementConceptFilter || ""
                    );
                  }
                }}
              >
                <option value="BankTransfer">Transferencia Bancaria</option>
                <option value="Cash">Efectivo (Caja)</option>
                <option value="ChequeThirdParty">Cheque de Terceros (Endoso)</option>
                <option value="ChequeOwn">Cheque Propio Emitido</option>
                <option value="Retention">Retención Practicada</option>
              </select>
            </label>

            <label>
              Importe Abonado
              <input
                type="text"
                inputMode="decimal"
                value={draftAmountText}
                onChange={(e) => {
                  const raw = e.target.value.replace(",", ".");
                  if (raw !== "" && !/^\d*\.?\d*$/.test(raw)) return;
                  setDraftAmountText(raw);
                  const n = Number(raw);
                  patchDraft({ amount: raw === "" || Number.isNaN(n) ? 0 : n });
                }}
              />
            </label>

            {(draftLine.method === "BankTransfer" || draftLine.method === "Cash") && (
              <label style={{ gridColumn: "span 2" }}>
                Concepto de Pago (cartera) *
                <select
                  required
                  value={draftLine.conceptId || movementConceptFilter || ""}
                  onChange={(e) => {
                    const conceptId = e.target.value || undefined;
                    patchDraft({ conceptId, bankMovementId: undefined });
                    if (conceptId) setMovementConceptFilter(conceptId);
                  }}
                >
                  <option value="" disabled>
                    Elegí una cartera de egreso
                  </option>
                  {expenseConcepts.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.name} ({c.code})
                    </option>
                  ))}
                </select>
              </label>
            )}

            {(draftLine.method === "BankTransfer" || draftLine.method === "Cash") && (
              <label style={{ gridColumn: "span 2" }}>
                Cuenta Financiera de Origen
                <select
                  value={draftLine.accountId || ""}
                  onChange={(e) =>
                    patchDraft({ accountId: e.target.value || undefined, bankMovementId: undefined })
                  }
                >
                  <option value="">-- Seleccionar cuenta bancaria / caja --</option>
                  {accounts.filter((a) => a.currency === currency).map((a) => (
                    <option key={a.id} value={a.id}>
                      {a.name} ({a.currency}) - Saldo: {money(a.balance, a.currency)}
                    </option>
                  ))}
                </select>
              </label>
            )}

            {draftLine.method === "BankTransfer" && (
              <div className="box"
                style={{ gridColumn: "span 2" }}
              >
                <div
                  style={{
                    display: "flex",
                    justifyContent: "space-between",
                    alignItems: "center",
                    marginBottom: 6,
                    flexWrap: "wrap",
                    gap: 8
                  }}
                >
                  <span className="t-small t-strong t-accent">
                    Vincular transferencia del extracto (opcional)
                  </span>
                  <div style={{ display: "flex", alignItems: "center", gap: 8, flexWrap: "wrap" }}>
                    <label style={{ alignItems: "center", gap: 4 }}>
                      Cartera
                      <select
                        value={movementConceptFilter}
                        onChange={(e) => {
                          const conceptId = e.target.value;
                          setMovementConceptFilter(conceptId);
                          patchDraft({ bankMovementId: undefined, conceptId: conceptId || undefined });
                        }}
                      >
                        {expenseConcepts.map((c) => (
                          <option key={c.id} value={c.id}>
                            {c.name}
                          </option>
                        ))}
                      </select>
                    </label>
                    <label style={{ alignItems: "center", gap: 4 }}>
                      Cuenta
                      <select
                        value={movementAccountFilter}
                        onChange={(e) => {
                          setMovementAccountFilter(e.target.value);
                          patchDraft({
                            bankMovementId: undefined,
                            accountId: e.target.value || draftLine.accountId
                          });
                        }}
                      >
                        <option value="">Todas las cuentas</option>
                        {accounts
                          .filter((a) => a.isActive)
                          .map((a) => (
                            <option key={a.id} value={a.id}>
                              {a.name}
                            </option>
                          ))}
                      </select>
                    </label>
                  </div>
                </div>

                <select
                  value={draftLine.bankMovementId || ""}
                  onChange={(e) => {
                    const movId = e.target.value;
                    const mov = filteredAvailableMovements.find((m) => m.id === movId);
                    patchDraft({
                      bankMovementId: movId || undefined,
                      accountId: mov?.accountId || draftLine.accountId,
                      amount: mov ? Number(mov.amount) : draftLine.amount,
                      notes: mov ? mov.description : draftLine.notes,
                      conceptId: mov?.conceptId || draftLine.conceptId || movementConceptFilter || undefined
                    });
                    if (mov) setDraftAmountText(String(Number(mov.amount)));
                  }}
                  style={{ width: "100%" }}
                >
                  <option value="">
                    {loadingMovements
                      ? "Cargando movimientos…"
                      : filteredAvailableMovements.length === 0
                        ? "-- Sin movimientos confirmados disponibles --"
                        : `-- Elegí entre ${filteredAvailableMovements.length} movimiento(s) --`}
                  </option>
                  {filteredAvailableMovements.map((m) => (
                    <option key={m.id} value={m.id}>
                      {businessDate(m.operationDateUtc)} · {money(m.amount, m.currency)} · [
                      {m.conceptName || m.ConceptName || "Sin clasificar"}]
                      {m.accountName ? ` · ${m.accountName}` : ""} · {m.description}
                    </option>
                  ))}
                </select>
              </div>
            )}

            {draftLine.method === "ChequeThirdParty" && (
              <div style={{ gridColumn: "span 2" }}>
                <div className="toolbar" style={{ justifyContent: "space-between", marginBottom: 6, flexWrap: "wrap", gap: 8 }}>
                  <label style={{ margin: 0, flex: 1 }}>
                    Seleccionar Cheque de Cartera
                    <select
                      value={draftLine.chequeId || ""}
                      onChange={(e) => {
                        const chq = availableCheques.find((c) => c.id === e.target.value);
                        patchDraft({
                          chequeId: e.target.value || undefined,
                          amount: chq ? chq.amount : draftLine.amount,
                          notes: chq
                            ? `Cheque N° ${chq.checkNumber} - ${chq.bankName || "Banco"} - Vto: ${chq.dueDateUtc ? businessDate(chq.dueDateUtc) : "s/d"}`
                            : ""
                        });
                        if (chq) setDraftAmountText(String(chq.amount));
                      }}
                    >
                      <option value="">-- Elegir cheque disponible en cartera --</option>
                      {availableCheques.filter((c) => (c.currency || "ARS") === currency).map((c) => (
                        <option key={c.id} value={c.id}>
                          N° {c.checkNumber} | {c.bankName || "Banco"} | Venc:{" "}
                          {c.dueDateUtc ? businessDate(c.dueDateUtc) : "s/d"} |{" "}
                          {money(c.amount, c.currency)}
                        </option>
                      ))}
                    </select>
                  </label>
                  <span className="muted" style={{ alignSelf: "flex-end", fontSize: 12 }}>
                    ¿No aparece? Primero cargalo en el recibo de cobranza del cliente: solo se endosa lo que entró por un recibo.
                  </span>
                </div>
              </div>
            )}

            {draftLine.method === "ChequeOwn" && (
              <div style={{ gridColumn: "span 2" }}>
                <div className="toolbar" style={{ justifyContent: "space-between", marginBottom: 6, flexWrap: "wrap", gap: 8 }}>
                  <label style={{ margin: 0, flex: 1 }}>
                    Cheque propio emitido (cartera)
                    <select
                      value={draftLine.chequeId || ""}
                      onChange={(e) => {
                        const chq = ownCheques.find((c) => c.id === e.target.value);
                        patchDraft({
                          chequeId: e.target.value || undefined,
                          amount: chq ? chq.amount : draftLine.amount,
                          notes: chq
                            ? `Cheque propio N° ${chq.checkNumber} - ${chq.bankName || "Banco"} - Vto: ${chq.dueDateUtc ? businessDate(chq.dueDateUtc) : "s/d"}`
                            : draftLine.notes
                        });
                        if (chq) setDraftAmountText(String(chq.amount));
                      }}
                    >
                      <option value="">-- Elegir cheque emitido o crear uno nuevo --</option>
                      {ownCheques.filter((c) => (c.currency || "ARS") === currency).map((c) => (
                        <option key={c.id} value={c.id}>
                          N° {c.checkNumber} | {c.bankName || "Banco"} | Venc:{" "}
                          {c.dueDateUtc ? businessDate(c.dueDateUtc) : "s/d"} |{" "}
                          {money(c.amount, c.currency)}
                        </option>
                      ))}
                    </select>
                  </label>
                  <button
                    type="button"
                    className="btn btn-outline compact"
                    style={{ alignSelf: "flex-end" }}
                    onClick={() => {
                      setCreateChequeLineId(draftLine.id);
                    }}
                  >
                    + Nuevo cheque
                  </button>
                </div>
              </div>
            )}

            {draftLine.method === "Retention" && (
              <>
                <label>
                  Tipo de Retención
                  <select
                    value={draftLine.retentionType || "Ganancias"}
                    onChange={(e) => patchDraft({ retentionType: e.target.value })}
                  >
                    <option value="Ganancias">Ganancias (RG 830)</option>
                    <option value="IIBB">Ingresos Brutos (IIBB)</option>
                    <option value="IVA">IVA (RG 2854)</option>
                    <option value="SUSS">Seguridad Social (SUSS)</option>
                  </select>
                </label>
                <label>
                  N° Certificado Retención
                  <input
                    value={draftLine.retentionCertificate || ""}
                    onChange={(e) => patchDraft({ retentionCertificate: e.target.value })}
                    placeholder="Ej.: RET-2026-00014"
                  />
                </label>
              </>
            )}

            <label style={{ gridColumn: "span 2" }}>
              Referencia / Detalle
              <input
                value={draftLine.notes || ""}
                onChange={(e) => patchDraft({ notes: e.target.value })}
                placeholder="N° de transferencia, banco o nota..."
              />
            </label>
          </div>
        )}
      </Modal>

      <QuickCreateChequeModal
        open={!!createChequeLineId}
        direction="Issued"
        defaultAmount={
          createChequeLineId && draftLine && draftLine.id === createChequeLineId
            ? draftLine.amount
            : createChequeLineId
              ? lines.find((l) => l.id === createChequeLineId)?.amount
              : undefined
        }
        defaultCurrency={currency}
        onClose={() => setCreateChequeLineId(null)}
        onCreated={(ch) => {
          setOwnCheques((prev) => (prev.some((c) => c.id === ch.id) ? prev : [ch, ...prev]));
          const chequePatch = {
            chequeId: ch.id,
            amount: Number(ch.amount),
            notes: `Cheque propio N° ${ch.checkNumber} - ${ch.bankName || "Banco"} - Vto: ${ch.dueDateUtc ? businessDate(ch.dueDateUtc) : "s/d"}`
          };
          if (draftLine && createChequeLineId === draftLine.id) {
            patchDraft(chequePatch);
            setDraftAmountText(String(Number(ch.amount)));
          } else if (createChequeLineId) {
            updateLine(createChequeLineId, chequePatch);
          }
          setCreateChequeLineId(null);
        }}
      />
    </div>
  );
}
