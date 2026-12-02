import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../api/client";

/**
 * Productos que llevan stock, aparecen en facturas de compra y nunca se recibieron: casi siempre son servicios o gastos
 * dados de alta como mercadería, y dejan las facturas "Recepción pendiente". Se corrigen en el producto (tipo Servicio,
 * o sin "Controla stock").
 */
export function ProductsToReviewNotice() {
  const [products, setProducts] = useState<{ id: string; code: string; name: string; invoices: number }[]>([]);
  const [open, setOpen] = useState(false);
  useEffect(() => { api.listPurchaseProductsToReview().then(setProducts).catch(() => setProducts([])); }, []);
  if (products.length === 0) return null;

  return (
    <div className="alert warn" style={{ marginBottom: 12 }}>
      <div className="row" style={{ justifyContent: "space-between", gap: 10, flexWrap: "wrap" }}>
        <span>
          <strong>{products.length} producto{products.length === 1 ? "" : "s"} de compras nunca se recibi{products.length === 1 ? "ó" : "eron"}.</strong>{" "}
          Si son servicios o gastos, marcalos como <em>Servicio</em> (o sin control de stock) y sus facturas dejan de pedir recepción.
        </span>
        <button type="button" className="btn ghost compact" onClick={() => setOpen((v) => !v)}>{open ? "Ocultar" : "Ver cuáles"}</button>
      </div>
      {open && (
        <ul style={{ margin: "8px 0 0", paddingLeft: 18 }}>
          {products.map((p) => (
            <li key={p.id}>
              <Link to={`/productos/${p.id}/editar`}>{p.code} · {p.name}</Link>{" "}
              <span className="muted t-small">(en {p.invoices} factura{p.invoices === 1 ? "" : "s"})</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
