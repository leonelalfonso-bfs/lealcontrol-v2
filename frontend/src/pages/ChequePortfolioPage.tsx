import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useCan } from "../context/PermissionsContext";
import { api } from "../api/client";
import type { ChequeLinks, CustomerSummary } from "../api/types";
import { LinkList, linkText } from "../components/finance/MovementLinks";
import { CustomerPicker } from "../components/pickers";
import { exportWorkbook } from "../components/ExcelTools";
import { DataTable } from "../components/ui/DataTable";
import { Modal } from "../components/ui/Modal";

import { todayAr, businessDate } from "../lib/dates";
type Cheque = {
  id: string;
  checkNumber: string;
  amount: number;
  currency: string;
  issuerName?: string;
  bankName?: string;
  dueDateUtc?: string;
  status: string;
  direction: string;
  notes?: string;
  supplierId?: string | null;
  paymentOrderId?: string | null; bankMovementId?: string | null;
  customerId?: string | null;
  collectionReceiptId?: string | null;
  receivedFrom?: string | null;
};

type Account = { id: string; name: string; currency: string; type: string };

const money = (n: number, c = "ARS") => new Intl.NumberFormat("es-AR", { style: "currency", currency: c }).format(n);
const labels: Record<string, string> = {
  Available: "En cartera",
  Issued: "Emitido",
  Deposited: "Depositado",
  Presented: "Presentado",
  Credited: "Acreditado",
  Debited: "Debitado",
  UsedForPayment: "Endosado / aplicado",
  Rejected: "Rechazado",
  Expired: "Vencido",
  Cancelled: "Anulado"
};

/** Los que todavía no terminaron: ni cobrados, ni pagados, ni entregados, ni anulados. */
const OPEN = ["Available", "Issued", "Deposited", "Presented"];
/** Lo que falta hacer: el recibido que no entró por un recibo, o el emitido que no salió por una orden de pago. */
const needsDocument = (x: Cheque) => x.direction === "Issued" ? x.status === "Issued" && !x.paymentOrderId : x.status === "Available" && !x.collectionReceiptId;
/** Primero lo que falta hacer, después lo pendiente y al final lo terminado. */
const rank = (x: Cheque) => (needsDocument(x) ? 0 : OPEN.includes(x.status) ? 1 : 2);
const bankText = (x: Cheque, bank: NonNullable<ChequeLinks["bank"]>) =>
  `${x.status === "Deposited" || x.status === "Presented" ? "Depositado" : x.direction === "Issued" ? "Debitado" : "Acreditado"} el ${businessDate(bank.date)}`;
const plain = (s: string) => s.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
const noFilters = { search: "", from: "", to: "" };

export function ChequePortfolioPage() {
  // Conciliar o desvincular un cheque pide Finanzas en nivel Aprobar.
  const canApprove = useCan("finance", "Approve");
  const [rows, setRows] = useState<Cheque[]>([]);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [suppliers, setSuppliers] = useState<CustomerSummary[]>([]);
  const [customers, setCustomers] = useState<CustomerSummary[]>([]);
  // Depósito: a qué cuenta bancaria y qué día (el crédito del extracto lo concilia la bandeja).
  const [depositing, setDepositing] = useState<{ cheque: Cheque; accountId: string; date: string } | null>(null);
  const navigate = useNavigate();
  const [tab, setTab] = useState<"Received" | "Issued">("Received");
  const [links, setLinks] = useState<Record<string, ChequeLinks>>({});
  /** "" = todos, "todo" = falta el recibo o la orden de pago, "open" = pendientes, o un estado. */
  const [statusFilter, setStatusFilter] = useState("");
  const [filters, setFilters] = useState(noFilters);
  const [onlyOverdue, setOnlyOverdue] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showCreate, setShowCreate] = useState(false);
  const [form, setForm] = useState({
    checkNumber: "",
    amount: "",
    currency: "ARS",
    issuerName: "",
    supplierId: "",
    customerId: "",
    bankName: "",
    issueDate: todayAr(),
    dueDate: "",
    notes: ""
  });
  const received = useRef<HTMLInputElement>(null);
  const issued = useRef<HTMLInputElement>(null);

  const load = async () => {
    const [c, a] = await Promise.all([api.listReceivedCheques(), api.listFinanceAccounts()]);
    setRows(c);
    setAccounts(a.filter((x) => x.type === "Bank" && x.isActive));
    // Sin los vínculos la cartera se usa igual.
    const found = await api.listChequeLinks().catch(() => []);
    setLinks(Object.fromEntries(found.map((l) => [l.chequeId, l])));
  };

  useEffect(() => {
    void api.listAllCustomers("").then((all) => {
      setSuppliers(all.filter((x) => x.isSupplier));
      setCustomers(all.filter((x) => x.isCustomer));
    }).catch(() => { setSuppliers([]); setCustomers([]); });
  }, []);

  const customerName = (id?: string | null) => customers.find((c) => c.id === id)?.legalName;

  const assignCustomer = async (cheque: Cheque, customerId: string) => {
    setBusy(true);
    setError(null);
    try {
      await api.assignChequeCustomer(cheque.id, customerId || null);
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo asignar el cliente.");
    } finally {
      setBusy(false);
    }
  };

  const assignSupplier = async (cheque: Cheque, supplierId: string) => {
    setBusy(true);
    setError(null);
    try {
      await api.assignChequeSupplier(cheque.id, supplierId || null);
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo asignar el proveedor.");
    } finally {
      setBusy(false);
    }
  };

  useEffect(() => { void load().catch((e) => setError(e.message)); }, []);

  const createManual = async () => {
    const amount = Number(form.amount.replace(",", "."));
    if (!form.checkNumber.trim() || !(amount > 0)) {
      setError("Número e importe son obligatorios.");
      return;
    }
    if (!form.issueDate || !form.dueDate) {
      setError("Fecha de emisión y fecha de vencimiento (pago) son obligatorias.");
      return;
    }
    if (form.dueDate < form.issueDate) {
      setError("El vencimiento no puede ser anterior a la fecha de emisión.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await api.createReceivedCheque({
        checkNumber: form.checkNumber.trim(),
        amount,
        currency: form.currency || "ARS",
        issuerName: form.issuerName.trim() || (tab === "Issued" ? suppliers.find((s) => s.id === form.supplierId)?.legalName : "") || null,
        supplierId: tab === "Issued" && form.supplierId ? form.supplierId : null,
        customerId: tab === "Received" && form.customerId ? form.customerId : null,
        bankName: form.bankName.trim() || null,
        issueDateUtc: new Date(`${form.issueDate}T12:00:00Z`).toISOString(),
        dueDateUtc: new Date(`${form.dueDate}T12:00:00Z`).toISOString(),
        notes: form.notes.trim() || null,
        direction: tab
      });
      setShowCreate(false);
      setForm({
        checkNumber: "",
        amount: "",
        currency: "ARS",
        issuerName: "",
        supplierId: "",
        customerId: "",
        bankName: "",
        issueDate: todayAr(),
        dueDate: "",
        notes: ""
      });
      await load();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo crear el cheque.");
    } finally {
      setBusy(false);
    }
  };

  const importFile = async (file: File, direction: "received" | "issued") => {
    setBusy(true);
    try {
      const content = await file.text();
      const r = direction === "received" ? await api.importReceivedCheques(content) : await api.importIssuedCheques(content);
      await load();
      alert(`Importados: ${r.imported}. Duplicados: ${r.duplicates}.`);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo importar el archivo.");
    } finally {
      setBusy(false);
    }
  };

  const today = todayAr();
  /** A quién se le entregó o de quién se recibió. */
  const party = (x: Cheque) => (x.direction === "Issued" ? suppliers.find((s) => s.id === x.supplierId)?.legalName : customerName(x.customerId) || x.receivedFrom) || "";
  /** Recibo, orden de pago y banco en una línea: para buscar y para el Excel. */
  const linkedTo = (x: Cheque) => {
    const l = links[x.id];
    return l ? [...l.documents.map(linkText), l.bank && `${bankText(x, l.bank)} · ${l.bank.accountName}`].filter(Boolean).join(" · ") : "";
  };
  const visible = useMemo(() => {
    const words = plain(filters.search).split(/\s+/).filter(Boolean);
    return rows
      .filter((x) => x.direction === tab)
      .filter((x) => !statusFilter || (statusFilter === "todo" ? needsDocument(x) : statusFilter === "open" ? OPEN.includes(x.status) : x.status === statusFilter))
      .filter((x) => !onlyOverdue || (x.dueDateUtc && x.dueDateUtc.slice(0, 10) < today && OPEN.includes(x.status)))
      .filter((x) => !filters.from || (x.dueDateUtc && x.dueDateUtc.slice(0, 10) >= filters.from))
      .filter((x) => !filters.to || (x.dueDateUtc && x.dueDateUtc.slice(0, 10) <= filters.to))
      .filter((x) => {
        if (words.length === 0) return true;
        // El importe se busca como se escribe: 150000, 150.000 o 150.000,50.
        const text = plain([x.checkNumber, x.issuerName, party(x), x.bankName, x.notes, linkedTo(x), x.amount.toFixed(2).replace(".", ","), money(x.amount, x.currency)].filter(Boolean).join(" "));
        return words.every((w) => text.includes(w));
      })
      // Lo que falta hacer y lo pendiente, por el vencimiento más próximo; lo terminado, por el más reciente.
      .sort((a, b) => rank(a) - rank(b) || (rank(a) === 2 ? -1 : 1) * (a.dueDateUtc ?? "9999").localeCompare(b.dueDateUtc ?? "9999"));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [rows, tab, statusFilter, onlyOverdue, today, filters, suppliers, customers, links]);
  const todoCount = rows.filter((x) => x.direction === tab && needsDocument(x)).length;
  const totals = visible.reduce<Record<string, number>>((sum, x) => ({ ...sum, [x.currency]: (sum[x.currency] ?? 0) + x.amount }), {});
  const filtering = !!(filters.search || filters.from || filters.to || statusFilter || onlyOverdue);

  /** Lo que se ve en pantalla, con los filtros puestos. Una hoja por moneda, para que el total sirva. */
  const downloadExcel = async () => {
    const issued = tab === "Issued";
    try {
      await exportWorkbook(`cheques-${issued ? "emitidos" : "recibidos"}-${today}`, Object.keys(totals).sort().map((currency) => ({
        name: currency === "ARS" ? "Pesos" : currency === "USD" ? "Dólares" : currency,
        columns: [
          { header: "Número", width: 16 }, { header: "Titular", width: 30 }, { header: issued ? "Entregado a" : "Recibido de", width: 34 }, { header: "Banco", width: 24 },
          { header: "Vencimiento", width: 14, format: "dd/mm/yyyy" }, { header: "Importe", width: 18, format: "#,##0.00", total: true }, { header: "Estado", width: 20 }, { header: "Vinculado a", width: 60 }, { header: "Notas", width: 50 }
        ],
        rows: visible.filter((x) => x.currency === currency).map((x) => [x.checkNumber, x.issuerName ?? "", party(x), x.bankName ?? "",
          x.dueDateUtc ? new Date(`${x.dueDateUtc.slice(0, 10)}T00:00:00Z`) : null, x.amount, labels[x.status] ?? x.status, linkedTo(x), x.notes ?? ""])
      })));
    } catch {
      setError("No se pudo generar el Excel. Probá de nuevo.");
    }
  };

  const overdueCount = rows.filter((x) => x.dueDateUtc && x.dueDateUtc.slice(0, 10) < today && ["Available", "Issued"].includes(x.status)).length;

  const deposit = (cheque: Cheque) => {
    const options = accounts.filter((a) => a.currency === cheque.currency);
    if (options.length === 0) return alert(`Creá una cuenta bancaria en ${cheque.currency} primero.`);
    setDepositing({ cheque, accountId: options[0].id, date: todayAr() });
  };

  const confirmDeposit = async () => {
    if (!depositing) return;
    setBusy(true);
    try {
      await api.depositCheque(depositing.cheque.id, {
        bankAccountId: depositing.accountId,
        depositDateUtc: new Date(`${depositing.date}T12:00:00Z`).toISOString()
      });
      setDepositing(null);
      await load();
    } catch (e) {
      alert(e instanceof Error ? e.message : "No se pudo depositar.");
    } finally {
      setBusy(false);
    }
  };

  const reject = async (cheque: Cheque) => {
    const note = window.prompt("Motivo del rechazo:");
    if (note === null) return;
    setBusy(true);
    try {
      await api.rejectCheque(cheque.id, { rejectDateUtc: new Date().toISOString(), note: note || undefined });
      await load();
    } catch (e) {
      alert(e instanceof Error ? e.message : "No se pudo rechazar.");
    } finally {
      setBusy(false);
    }
  };

  const cancel = async (cheque: Cheque) => {
    const reason = window.prompt("Motivo de anulación:");
    if (!reason?.trim()) return;
    setBusy(true);
    try {
      await api.cancelCheque(cheque.id, reason.trim());
      await load();
    } catch (e) {
      alert(e instanceof Error ? e.message : "No se pudo anular.");
    } finally {
      setBusy(false);
    }
  };

  const undoDeposit = async (cheque: Cheque) => {
    if (!window.confirm(`¿Deshacer el depósito del cheque N° ${cheque.checkNumber}? Se borra el ingreso que se anotó en el banco y el cheque vuelve a cartera.`)) return;
    setBusy(true);
    try {
      await api.undoChequeDeposit(cheque.id);
      await load();
    } catch (e) {
      alert(e instanceof Error ? e.message : "No se pudo deshacer el depósito.");
    } finally {
      setBusy(false);
    }
  };

  const unlink = async (cheque: Cheque) => {
    if (!window.confirm(`¿Desvincular el cheque N° ${cheque.checkNumber} del movimiento del banco? ${cheque.direction === "Issued" ? "Vuelve a Emitido; la orden de pago no cambia." : "Deja de estar Acreditado; el recibo no cambia."}`)) return;
    setBusy(true);
    try {
      await api.unlinkChequeFromBank(cheque.id);
      await load();
    } catch (e) {
      alert(e instanceof Error ? e.message : "No se pudo desvincular.");
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="page-wide">
      <div className="page-head">
        <div>
          <span className="eyebrow">FINANZAS · VALORES</span>
          <h1>Cartera de cheques</h1>
          <p className="muted">Recibidos y emitidos con acciones de depósito, rechazo y anulación.</p>
        </div>
        <div className="toolbar">
          <button className="btn" disabled={busy} onClick={() => setShowCreate((v) => !v)}>
            {showCreate ? "Cerrar alta" : "＋ Nuevo cheque"}
          </button>
          <button className="btn btn-outline" disabled={busy} onClick={() => received.current?.click()}>⇧ Importar recibidos</button>
          <button className="btn btn-outline" disabled={busy} onClick={() => issued.current?.click()}>⇧ Importar emitidos</button>
          <input ref={received} type="file" accept=".csv" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) void importFile(f, "received"); }} />
          <input ref={issued} type="file" accept=".csv" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) void importFile(f, "issued"); }} />
        </div>
      </div>
      {error && <div className="alert">{error}</div>}
      {showCreate && (
        <section className="card pad" style={{ marginBottom: 16 }}>
          <h3>Alta manual — cheque {tab === "Received" ? "recibido" : "emitido"}</h3>
          <div className="toolbar" style={{ flexWrap: "wrap", gap: 10, alignItems: "flex-end" }}>
            <label>
              Número
              <input value={form.checkNumber} onChange={(e) => setForm((f) => ({ ...f, checkNumber: e.target.value }))} />
            </label>
            <label>
              Importe
              <input value={form.amount} onChange={(e) => setForm((f) => ({ ...f, amount: e.target.value }))} inputMode="decimal" />
            </label>
            <label>
              Moneda
              <select value={form.currency} onChange={(e) => setForm((f) => ({ ...f, currency: e.target.value }))}>
                <option value="ARS">ARS</option>
                <option value="USD">USD</option>
              </select>
            </label>
            {tab === "Issued" ? (
              <label style={{ minWidth: 260 }}>
                Proveedor (a quién se entrega)
                <CustomerPicker role="supplier" compact options={suppliers} value={form.supplierId} onChange={(id) => setForm((f) => ({ ...f, supplierId: id }))} />
              </label>
            ) : (
              <>
                <label style={{ minWidth: 260 }}>
                  Cliente (quién lo entregó)
                  <CustomerPicker role="customer" compact options={customers} value={form.customerId} onChange={(id) => setForm((f) => ({ ...f, customerId: id }))} />
                </label>
                <label>
                  Titular / librador
                  <input value={form.issuerName} onChange={(e) => setForm((f) => ({ ...f, issuerName: e.target.value }))} />
                </label>
              </>
            )}
            <label>
              Banco
              <input value={form.bankName} onChange={(e) => setForm((f) => ({ ...f, bankName: e.target.value }))} />
            </label>
            <label>
              Emisión *
              <input
                type="date"
                required
                value={form.issueDate}
                onChange={(e) => setForm((f) => ({ ...f, issueDate: e.target.value }))}
              />
            </label>
            <label>
              Vencimiento (pago) *
              <input
                type="date"
                required
                value={form.dueDate}
                onChange={(e) => setForm((f) => ({ ...f, dueDate: e.target.value }))}
              />
            </label>
            <label>
              Notas
              <input value={form.notes} onChange={(e) => setForm((f) => ({ ...f, notes: e.target.value }))} />
            </label>
            <button className="btn" disabled={busy} onClick={() => void createManual()}>Guardar</button>
          </div>
        </section>
      )}
      <Modal
        open={!!depositing}
        onClose={() => setDepositing(null)}
        title={depositing ? `Depositar cheque N° ${depositing.cheque.checkNumber} · ${money(depositing.cheque.amount, depositing.cheque.currency)}` : ""}
        contentStyle={{ maxWidth: 520 }}
        footer={
          <>
            <button className="btn btn-outline" disabled={busy} onClick={() => setDepositing(null)}>Cancelar</button>
            <button className="btn" disabled={busy || !depositing?.date} onClick={() => void confirmDeposit()}>Depositar</button>
          </>
        }
      >
        {depositing && (
          <div className="stack" style={{ display: "grid", gap: 12 }}>
            <label>
              Cuenta bancaria
              <select value={depositing.accountId} onChange={(e) => setDepositing({ ...depositing, accountId: e.target.value })}>
                {accounts.filter((a) => a.currency === depositing.cheque.currency).map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
              </select>
            </label>
            <label>
              Fecha del depósito
              <input type="date" value={depositing.date} onChange={(e) => setDepositing({ ...depositing, date: e.target.value })} />
            </label>
            <p className="muted" style={{ margin: 0 }}>Queda “Depositado”. Cuando importes el extracto, el crédito se empareja solo y el cheque pasa a “Acreditado”.</p>
          </div>
        )}
      </Modal>
      {overdueCount > 0 && <div className="alert">⚠ {overdueCount} cheque(s) vencido(s) en cartera.</div>}
      <section className="card pad">
        <div className="toolbar" style={{ justifyContent: "space-between", flexWrap: "wrap", gap: 10 }}>
          <div className="toolbar">
            <button className={tab === "Received" ? "btn" : "btn btn-outline"} onClick={() => setTab("Received")}>Recibidos ({rows.filter((x) => x.direction === "Received").length})</button>
            <button className={tab === "Issued" ? "btn" : "btn btn-outline"} onClick={() => setTab("Issued")}>Emitidos ({rows.filter((x) => x.direction === "Issued").length})</button>
          </div>
          <div className="toolbar">
            <select aria-label="Estado" style={{ width: "auto" }} value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
              <option value="">Todos los estados</option>
              <option value="todo">{tab === "Issued" ? "Falta la orden de pago" : "Falta el recibo"} ({todoCount})</option>
              <option value="open">Pendientes (sin cobrar o pagar)</option>
              {Object.entries(labels).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
            <label className="check-label"><input type="checkbox" checked={onlyOverdue} onChange={(e) => setOnlyOverdue(e.target.checked)} /> Solo vencidos</label>
          </div>
        </div>
        <div className="toolbar" style={{ flexWrap: "wrap", gap: 10, alignItems: "flex-end", marginTop: 12 }}>
          <label style={{ flex: "1 1 280px" }}>
            Buscar
            <input type="search" value={filters.search} onChange={(e) => setFilters({ ...filters, search: e.target.value })}
              placeholder={`Número, ${tab === "Issued" ? "proveedor" : "cliente"}, titular, banco, importe, recibo u orden de pago`} />
          </label>
          <label>Vence desde<input type="date" value={filters.from} onChange={(e) => setFilters({ ...filters, from: e.target.value })} /></label>
          <label>Vence hasta<input type="date" value={filters.to} onChange={(e) => setFilters({ ...filters, to: e.target.value })} /></label>
          {filtering && <button type="button" className="btn ghost" onClick={() => { setFilters(noFilters); setStatusFilter(""); setOnlyOverdue(false); }}>Limpiar filtros</button>}
          <button type="button" className="btn btn-outline" disabled={visible.length === 0} onClick={() => void downloadExcel()}>📥 Descargar Excel</button>
        </div>
        <p style={{ margin: "10px 0 0" }}>
          <strong>{visible.length}</strong> {visible.length === 1 ? "cheque" : "cheques"}
          {Object.entries(totals).sort().map(([currency, total]) => <span key={currency}> · <strong>{money(total, currency)}</strong></span>)}
        </p>
        <div className="table-wrap" style={{ marginTop: 14 }}>
          <DataTable
            className="table-pinned"
            empty="No hay cheques con los filtros actuales."
            columns={[
              { key: "checkNumber", header: "Número", render: (x) => <strong>{x.checkNumber}</strong> },
              { key: "issuerName", header: "Titular / Banco", render: (x) => <>{x.issuerName || "—"}{x.bankName && <div className="muted t-small">{x.bankName}</div>}</> },
              ...(tab === "Issued" ? [{
                key: "supplierId",
                header: "Entregado a (proveedor)",
                render: (x: Cheque) => x.paymentOrderId || x.status === "Cancelled"
                  ? suppliers.find((s) => s.id === x.supplierId)?.legalName || "—"
                  : <CustomerPicker role="supplier" compact options={suppliers} value={x.supplierId ?? ""} disabled={busy}
                      placeholder="Asignar proveedor" aria-label={`Proveedor del cheque ${x.checkNumber}`}
                      onChange={(id) => void assignSupplier(x, id)} />
              }] : []),
              ...(tab === "Received" ? [{
                key: "customerId",
                header: "Recibido de (cliente)",
                render: (x: Cheque) => x.collectionReceiptId || !["Available", "Deposited"].includes(x.status)
                  ? customerName(x.customerId) || x.receivedFrom || "—"
                  : <CustomerPicker role="customer" compact options={customers} value={x.customerId ?? ""} disabled={busy}
                      placeholder={x.receivedFrom || "Asignar cliente"} aria-label={`Cliente del cheque ${x.checkNumber}`}
                      onChange={(id) => void assignCustomer(x, id)} />
              }] : []),
              { key: "dueDateUtc", header: "Vencimiento", render: (x) => x.dueDateUtc ? businessDate(x.dueDateUtc) : "—" },
              { key: "amount", header: "Importe", render: (x) => money(x.amount, x.currency) },
              { key: "status", header: "Estado", render: (x) => <span className="badge">{labels[x.status] || x.status}</span> },
              {
                key: "links",
                header: "Vinculado a",
                render: (x) => {
                  const l = links[x.id];
                  if (needsDocument(x)) return <span className="badge warn">{x.direction === "Issued" ? "Falta la orden de pago" : "Falta el recibo"}</span>;
                  if (!l) return "—";
                  return (
                    <div style={{ display: "grid", gap: 4 }}>
                      <LinkList links={l.documents} hideParty />
                      {l.bank && <div className="t-small">
                        <Link to={`/finanzas/bancos?cuenta=${l.bank.accountId}&fecha=${l.bank.date.slice(0, 10)}`}><strong>{bankText(x, l.bank)}</strong></Link>
                        <div className="muted">{l.bank.accountName}</div>
                      </div>}
                    </div>
                  );
                }
              },
              {
                key: "actions",
                header: "Acciones",
                render: (x) => (
                  <div className="toolbar" style={{ gap: 4 }}>
                    {tab === "Issued" && x.supplierId && !x.paymentOrderId && x.status === "Issued" && (
                      <button className="btn compact" disabled={busy} onClick={() => navigate(`/finanzas/ordenes-pago/nueva?supplierId=${x.supplierId}&chequeId=${x.id}`)}>Orden de pago</button>
                    )}
                    {/* El recibo manda: sin recibo de cobranza el cheque no se deposita ni se endosa. */}
                    {tab === "Received" && x.status === "Available" && !x.collectionReceiptId && (
                      <button className="btn compact" disabled={busy} title="Primero va en un recibo de cobranza; después se puede depositar o endosar."
                        onClick={() => navigate(`/finanzas/cobranzas?chequeId=${x.id}${x.customerId ? `&customerId=${x.customerId}` : ""}`)}>Hacer recibo</button>
                    )}
                    {tab === "Received" && x.status === "Available" && x.collectionReceiptId && <button className="btn compact" disabled={busy} onClick={() => deposit(x)}>Depositar</button>}
                    {tab === "Received" && x.status === "Available" && x.collectionReceiptId && (
                      <button className="btn compact btn-outline" disabled={busy} onClick={() => navigate(`/finanzas/ordenes-pago/nueva?chequeId=${x.id}`)}>Endosar</button>
                    )}
                    {tab === "Received" && ["Available", "Deposited", "Presented"].includes(x.status) && <button className="btn compact btn-outline" disabled={busy} onClick={() => void reject(x)}>Rechazar</button>}
                    {canApprove && x.status === "Deposited" && <button className="btn compact ghost" disabled={busy} title="Todavía no lo acreditó el banco: vuelve a cartera" onClick={() => void undoDeposit(x)}>Deshacer depósito</button>}
                    {canApprove && ["Debited", "Credited"].includes(x.status) && x.bankMovementId && <button className="btn compact ghost" disabled={busy} title="Deshacer el vínculo con el movimiento del banco" onClick={() => void unlink(x)}>Desvincular</button>}
                    {!["UsedForPayment", "Credited", "Debited", "Cancelled"].includes(x.status) && <button className="btn compact ghost" disabled={busy} onClick={() => void cancel(x)}>Anular</button>}
                  </div>
                )
              }
            ]}
            rows={visible}
            rowKey={(x) => x.id}
          />
        </div>
        <p className="muted" style={{ marginTop: 10 }}>El historial de estados queda registrado en las notas de cada cheque.</p>
      </section>
    </div>
  );
}
