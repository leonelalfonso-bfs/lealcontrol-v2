import { useEffect, useState } from "react";
import { api } from "../../api/client";
import { Modal } from "../ui/Modal";

const PHRASE = "BORRAR COMPRAS Y FINANZAS";

type Counts = Awaited<ReturnType<typeof api.getTreasuryReset>>;
type PurchaseCounts = Awaited<ReturnType<typeof api.getPurchasesReset>>;

/**
 * Reinicio de Compras y Finanzas (solo administradores): muestra qué se borra y pide escribir la frase.
 * Primero Compras y Ventas sin CAE (revierte asientos y stock), después Tesorería.
 */
export function TreasuryResetModal({ open, onClose, onDone }: { open: boolean; onClose: () => void; onDone: () => void }) {
  const [counts, setCounts] = useState<Counts | null>(null);
  const [purchases, setPurchases] = useState<PurchaseCounts | null>(null);
  const [phrase, setPhrase] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setCounts(null);
    setPurchases(null);
    setPhrase("");
    setError(null);
    Promise.all([api.getTreasuryReset(), api.getPurchasesReset()])
      .then(([treasury, purchase]) => { setCounts(treasury); setPurchases(purchase); }).catch((err) => setError(err instanceof Error ? err.message : "No se pudo calcular."));
  }, [open]);

  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.resetPurchases(phrase);
      await api.resetTreasury(phrase);
      onDone();
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo completar el reinicio.");
    } finally {
      setBusy(false);
    }
  };

  const rows: [string, number | undefined][] = [
    ["Facturas de compra", purchases?.purchaseInvoices],
    ["Órdenes de compra", purchases?.purchaseOrders],
    ["Recepciones (el stock baja en lo recibido)", purchases?.receptions],
    ["Solicitudes y cotizaciones de compra", (purchases?.requests ?? 0) + (purchases?.quotations ?? 0)],
    ["Comprobantes importados de ARCA (Mis Comprobantes)", purchases?.arcaVouchers],
    ["Comprobantes de venta sin autorización fiscal (el stock vuelve)", purchases?.salesDrafts],
    ["Movimientos de todas las cuentas", counts?.movements],
    ["Transferencias entre cuentas (incluidas en los movimientos)", counts?.transfers],
    ["Saldos iniciales que pasan a cero", counts?.openingBalances],
    ["Rendiciones de gastos", counts?.expenseReports],
    ["Importaciones de extractos", counts?.imports],
    ["Cheques y echeqs (recibidos y emitidos)", counts?.cheques],
    ["Recibos de cobro", counts?.receipts],
    ["Órdenes de pago", counts?.paymentOrders],
    ["Retenciones emitidas", counts?.withholdings],
    ["Anticipos de clientes", counts?.advances],
    ["Lotes de pago", counts?.paymentBatches],
    ["Operaciones de FCI", counts?.fundOperations]
  ];

  return (
    <Modal
      open={open}
      onClose={() => { if (!busy) onClose(); }}
      title="⚠ Reiniciar Compras y Finanzas"
      footer={
        <>
          <button type="button" className="btn ghost" onClick={onClose} disabled={busy}>Cancelar</button>
          <button type="button" className="btn danger" onClick={() => void confirm()} disabled={busy || !counts || !purchases || phrase.trim().toUpperCase() !== PHRASE}>
            {busy ? "Borrando…" : "Borrar todo"}
          </button>
        </>
      }
    >
      {error && <div className="alert">{error}</div>}
      {!counts || !purchases ? (
        <p className="muted">Calculando…</p>
      ) : (
        <div className="stack" style={{ gap: 10 }}>
          <p style={{ margin: 0 }}>Se borra, de toda la empresa:</p>
          <table>
            <tbody>
              {rows.map(([label, n]) => (
                <tr key={label}><td>{label}</td><td className="t-right t-strong">{n ?? 0}</td></tr>
              ))}
            </tbody>
          </table>
          <ul style={{ margin: 0, paddingLeft: 18 }}>
            <li>Los asientos de facturas de compra, recibos y órdenes de pago se revierten en Contabilidad (asiento inverso; lo no contabilizado queda omitido).</li>
            <li>Se conservan las compras constatadas por ARCA con sus documentos vinculados y las ventas autorizadas o con resultado fiscal pendiente.</li>
            <li>Comprobantes protegidos: {purchases.protectedPurchaseInvoices} de compra y {purchases.protectedSalesInvoices} de venta. Los cobros y pagos se borran.</li>
            <li>Se conservan las {counts.accounts} cuentas y billeteras con saldo cero, junto con los conceptos, reglas, fondos y numeración.</li>
            <li>Se conservan presupuestos, pedidos, remitos, clientes, proveedores y productos.</li>
          </ul>
          <p className="muted" style={{ margin: 0 }}>No se puede deshacer. Si el próximo extracto empieza con saldo, cargalo al reiniciar el extracto de esa cuenta.</p>
          <label>
            Escribí {PHRASE} para confirmar
            <input value={phrase} onChange={(e) => setPhrase(e.target.value)} placeholder={PHRASE} style={{ width: "100%" }} />
          </label>
        </div>
      )}
    </Modal>
  );
}
