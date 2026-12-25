import React, { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../api/client";
import {
  currencyMeta,
  productTypeLabels,
  productTypeMeta,
  type ExchangeRates,
  type Product,
  type ProductCategory
} from "../api/types";
import { ExcelToolbar } from "../components/ExcelTools";
import { SearchField } from "../components/ui/SearchField";
import { useDebouncedValue } from "../lib/useDebouncedValue";
import { shrinkImage } from "../utils/shrinkImage";

export const ProductsPage: React.FC = () => {
  const navigate = useNavigate();
  const [products, setProducts] = useState<Product[]>([]);
  const [categories, setCategories] = useState<ProductCategory[]>([]);
  const [rates, setRates] = useState<ExchangeRates | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // Filters
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebouncedValue(search);
  const [selectedType, setSelectedType] = useState("");
  const [selectedCategory, setSelectedCategory] = useState("");
  const [catalogFilter, setCatalogFilter] = useState<"all" | "inCatalog" | "internal">("all");

  const filteredProducts = products.filter((item) => {
    if (catalogFilter === "inCatalog") return item.customAttributes?.showInCatalog !== "false";
    if (catalogFilter === "internal") return item.customAttributes?.showInCatalog === "false";
    return true;
  });

  // Category Modal
  const [showCategoryModal, setShowCategoryModal] = useState(false);
  const [newCatName, setNewCatName] = useState("");
  const [newCatDesc, setNewCatDesc] = useState("");
  const [savingCategory, setSavingCategory] = useState(false);

  const fetchProducts = async () => {
    try {
      setLoading(true);
      setError(null);
      const [prodsData, catsData, ratesData] = await Promise.all([
        api.listProducts(debouncedSearch, selectedType, selectedCategory),
        api.listCategories(),
        api.getExchangeRates().catch(() => null)
      ]);
      setProducts(prodsData);
      setCategories(catsData);
      // Las fotos llegan después, sin frenar la lista.
      void api.withProductImages(prodsData).then((withImages) => setProducts((current) => (current === prodsData ? withImages : current))).catch(() => undefined);
      if (ratesData) setRates(ratesData);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Error al cargar el catálogo");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchProducts();
  }, [debouncedSearch, selectedType, selectedCategory]);

  const handleDelete = async (e: React.MouseEvent, id: string, name: string) => {
    e.stopPropagation();
    if (!window.confirm(`¿Está seguro de dar de baja el producto "${name}"?`)) return;
    try {
      await api.deleteProduct(id);
      fetchProducts();
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al eliminar producto");
    }
  };

  const handleCreateCategory = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newCatName.trim()) return;
    try {
      setSavingCategory(true);
      await api.createCategory({ name: newCatName, description: newCatDesc });
      setNewCatName("");
      setNewCatDesc("");
      setShowCategoryModal(false);
      fetchProducts();
    } catch (err: unknown) {
      alert(err instanceof Error ? err.message : "Error al crear categoría");
    } finally {
      setSavingCategory(false);
    }
  };

  // Import Status Feedback Modal
  const [importStatus, setImportStatus] = useState<{ success: number; failed: number; errors: string[] } | null>(null);
  const [importing, setImporting] = useState(false);

  const handleImportProducts = async (rawRows: Record<string, unknown>[]) => {
    setError(null);
    setImporting(true);
    let successCount = 0;
    const errors: string[] = [];
    const currentCategories = [...categories];
    // Todo el catálogo (no solo lo filtrado en pantalla), para reconocer los códigos que ya existen.
    const catalog = await api.listProducts("", "", "", false).catch(() => products);

    for (let i = 0; i < rawRows.length; i++) {
      const row = rawRows[i];
      const rowNum = i + 2;

      // Extract Code
      const code = String(
        row.code ?? row.Code ?? row["Código"] ?? row["Codigo"] ?? row["CÓDIGO"] ?? row.SKU ?? row.sku ?? ""
      ).trim();

      // Extract Name
      const name = String(
        row.name ?? row.Name ?? row["Nombre"] ?? row["NOMBRE"] ?? row["Descripción"] ?? row["Descripcion"] ?? row["DESCRIPCION"] ?? row.description ?? ""
      ).trim();

      if (!code || !name) {
        errors.push(`Fila ${rowNum}: El Código y Nombre son obligatorios.`);
        continue;
      }

      // Extract Category / Rubro
      const rawCategory = String(
        row.category ?? row.Category ?? row["Categoría"] ?? row["Categoria"] ?? row["CATEGORÍA"] ?? row["Rubro"] ?? row["RUBRO"] ?? row["Familia"] ?? ""
      ).trim();

      // Extract Raw Type
      const rawType = String(
        row.type ?? row.Type ?? row["Tipo"] ?? row["TIPO"] ?? row["Tipo de Producto"] ?? ""
      ).trim();

      let finalType = "Product";
      let finalCategoryName = rawCategory;

      const lowerType = rawType.toLowerCase();
      if (lowerType === "service" || lowerType === "servicio" || lowerType === "servicios") {
        finalType = "Service";
      } else if (lowerType === "manufactured" || lowerType === "fabricado" || lowerType === "elaborado") {
        finalType = "Manufactured";
      } else if (lowerType === "rawmaterial" || lowerType === "materia prima" || lowerType === "insumo" || lowerType === "insumos") {
        finalType = "RawMaterial";
      } else if (lowerType === "sparepart" || lowerType === "repuesto" || lowerType === "repuestos") {
        finalType = "SparePart";
      } else if (lowerType === "kit" || lowerType === "combo") {
        finalType = "Kit";
      } else if (lowerType === "product" || lowerType === "producto" || lowerType === "directsale" || lowerType === "venta directa") {
        finalType = "Product";
      } else if (rawType) {
        // If type contains a category name (e.g. "DORMITORIO", "BAÑO", "COCINA"), use as category
        if (!finalCategoryName) {
          finalCategoryName = rawType;
        }
        finalType = "Product";
      }

      // Resolve or auto-create Category
      let categoryId: string | undefined = undefined;
      if (finalCategoryName) {
        const found = currentCategories.find(
          (c) => c.name.toLowerCase() === finalCategoryName.toLowerCase()
        );
        if (found) {
          categoryId = found.id;
        } else {
          try {
            const newCat = await api.createCategory({ name: finalCategoryName, description: `Categoría ${finalCategoryName}` });
            currentCategories.push(newCat);
            setCategories([...currentCategories]);
            categoryId = newCat.id;
          } catch {
            // Category creation optional
          }
        }
      }

      // Unit
      const baseUnit = String(
        row.baseUnit ?? row.BaseUnit ?? row["Unidad"] ?? row["UNIDAD"] ?? row["Unidad de Medida"] ?? row.unit ?? "UN"
      ).trim() || "UN";

      // Moneda: el sistema usa ARS, USD_BILLETE o USD_DIVISA. "USD", "U$S" o "Dólar" a secas es dólar billete (BNA).
      const currencyOf = (val: unknown): "ARS" | "USD_BILLETE" | "USD_DIVISA" => {
        const s = String(val ?? "").trim().toUpperCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "");
        if (s.includes("DIVISA")) return "USD_DIVISA";
        if (s.startsWith("USD") || s.startsWith("U$S") || s.startsWith("US$") || s.includes("DOLAR")) return "USD_BILLETE";
        return "ARS";
      };
      const saleCurrency = currencyOf(row.saleCurrency ?? row.SaleCurrency ?? row["Moneda Venta"] ?? row["Moneda"] ?? row.currency);
      const purchaseCurrency = currencyOf(row.purchaseCurrency ?? row.PurchaseCurrency ?? row["Moneda Compra"] ?? row["Moneda"]);

      // Number parsing
      const parseNumber = (val: unknown): number => {
        if (typeof val === "number") return isNaN(val) ? 0 : val;
        if (!val) return 0;
        const cleaned = String(val).replace(/[$]/g, "").replace(/\s/g, "").replace(",", ".");
        const n = parseFloat(cleaned);
        return isNaN(n) ? 0 : n;
      };

      const basePrice = parseNumber(
        row.basePrice ?? row.BasePrice ?? row["Precio venta"] ?? row["Precio Venta"] ?? row["Precio"] ?? row.price
      );

      const costPrice = parseNumber(
        row.costPrice ?? row.CostPrice ?? row["Costo"] ?? row["Precio Costo"] ?? row.cost
      );

      const taxRate = parseNumber(
        row.taxRate ?? row.TaxRate ?? row["IVA"] ?? row["Alícuota"] ?? row["Alicuota"] ?? 21
      ) || 21;

      const minStock = parseNumber(
        row.minStock ?? row.MinStock ?? row["Stock Mínimo"] ?? row["Stock Minimo"] ?? 0
      );

      // Imagen: un enlace a la foto (por ejemplo, la del fabricante). La baja el servidor y se achica como al cargarla a mano.
      const imageUrl = String(row.image ?? row.Image ?? row["Imagen"] ?? row["IMAGEN"] ?? row["Foto"] ?? row["FOTO"] ?? "").trim();
      let imagePath: string | undefined;
      let imageError: string | undefined;
      if (/^https?:\/\//i.test(imageUrl)) {
        try {
          const blob = await api.fetchProductImage(imageUrl);
          imagePath = await shrinkImage(new File([blob], "imagen", { type: blob.type }), 1200);
        } catch (err: unknown) {
          imageError = err instanceof Error ? err.message : "no se pudo bajar la imagen";
        }
      }
      // Si el código ya existe, solo se le carga la foto (no se tocan precios ni datos).
      const existing = imagePath ? catalog.find((p) => p.code.trim().toLowerCase() === code.toLowerCase()) : undefined;
      if (existing && imagePath) {
        try {
          await api.setProductImage(existing.id, imagePath);
          successCount++;
        } catch (err: unknown) {
          errors.push(`Fila ${rowNum} (${code}): ya existía y no se le pudo cargar la foto: ${err instanceof Error ? err.message : ""}`);
        }
        continue;
      }
      if (imageError) errors.push(`Fila ${rowNum} (${code}): se carga sin foto (${imageError}).`);

      try {
        await api.createProduct({
          imagePath,
          code,
          name,
          description: String(row.description ?? row["Descripción"] ?? row["Descripcion"] ?? "") || undefined,
          type: finalType,
          categoryId,
          saleCurrency,
          basePrice,
          purchaseCurrency,
          costPrice,
          taxRate,
          trackStock: finalType !== "Service",
          minStock,
          baseUnit,
          hasSerialNumber: false,
          trackLot: false
        });
        successCount++;
      } catch (err: unknown) {
        const msg = err instanceof Error ? err.message : "Error al registrar producto";
        errors.push(`Fila ${rowNum} (${code} - ${name}): ${msg}`);
      }
    }

    setImporting(false);
    setImportStatus({ success: successCount, failed: errors.length, errors });
    fetchProducts();
  };

  // KPIs
  const totalCount = products.length;
  const productCount = products.filter((p) => p.type === "Product").length;
  const serviceCount = products.filter((p) => p.type === "Service").length;

  return (
    <>
      {/* Header clean per user directive */}
      <div className="page-head">
        <div>
          <h1>Catálogo de Productos y Servicios</h1>
          <div className="muted">
            Gestión centralizada de artículos, servicios, precios multi-moneda y cotizaciones en tiempo real
          </div>
        </div>
        <div className="toolbar">
          <button
            type="button"
            onClick={() => setShowCategoryModal(true)}
            className="btn ghost"
          >
            + Nueva Categoría
          </button>
          <ExcelToolbar
            fileName="productos"
            rows={products}
            columns={[
              { key: "code", header: "Código" },
              { key: "name", header: "Nombre" },
              { key: "type", header: "Tipo" },
              { key: "baseUnit", header: "Unidad" },
              { key: "basePrice", header: "Precio venta" },
              { key: "costPrice", header: "Costo" }
            ]}
            templateColumns={["Código", "Nombre", "Rubro", "Tipo", "Unidad", "Moneda Venta", "Precio Venta", "Moneda Compra", "Costo", "IVA", "Stock Mínimo", "Imagen"]}
            onImport={handleImportProducts}
          />
          <Link to="/productos/nuevo" className="btn">
            + Nuevo Producto / Servicio
          </Link>
        </div>
      </div>

      {/* Live Exchange Rate Bar from DolarApi (BNA Vendedor & BNA Mayorista Vendedor) */}
      <div className="card pad" style={{ marginBottom: "16px" }}>
        <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", flexWrap: "wrap", gap: "12px" }}>
          <div style={{ display: "flex", alignItems: "center", gap: "8px" }}>
            <span style={{ fontSize: "1.1rem" }}>🟢</span>
            <div>
              <strong>Cotización Live DolarApi (Banco Nación)</strong>
              <div className="muted t-small">
                Utilizado para la conversión de precios y presupuestos en ARS
              </div>
            </div>
          </div>

          {rates ? (
            <div style={{ display: "flex", gap: "16px", flexWrap: "wrap", alignItems: "center" }}>
              <div className="badge ok t-small" style={{ padding: "6px 14px", display: "flex", gap: "6px" }}>
                <span>u$s Billete (BNA Venta):</span>
                <strong>${rates.usdBillete.venta.toLocaleString("es-AR", { minimumFractionDigits: 2 })}</strong>
              </div>
              <div className="badge warn t-small" style={{ padding: "6px 14px", display: "flex", gap: "6px" }}>
                <span>u$s Divisa (BNA Mayorista Venta):</span>
                <strong>${rates.usdDivisa.venta.toLocaleString("es-AR", { minimumFractionDigits: 2 })}</strong>
              </div>
            </div>
          ) : (
            <div className="muted t-small">Cargando cotización en vivo...</div>
          )}
        </div>
      </div>

      {/* KPI Summary Cards */}
      <div className="kpi kpi-4">
        <div className="card">
          <div className="muted">Total Catálogo</div>
          <strong>{totalCount}</strong>
        </div>
        <div className="card">
          <div className="muted">Productos Físicos</div>
          <strong>{productCount}</strong>
        </div>
        <div className="card">
          <div className="muted">Servicios Técnicos</div>
          <strong>{serviceCount}</strong>
        </div>
        <div className="card">
          <div className="muted">Cotización BNA Billete</div>
          <strong>{rates ? `$${rates.usdBillete.venta.toLocaleString("es-AR")}` : "—"}</strong>
        </div>
      </div>

      {/* Search & Filters Toolbar */}
      <div className="card pad filters" style={{ display: "flex", gap: "12px", alignItems: "center", marginBottom: "16px" }}>
        <SearchField
          value={search}
          onChange={setSearch}
          placeholder="Buscar por código, nombre o descripción"
          style={{ flex: "1 1 320px", maxWidth: 520 }}
        />

        <select
          value={selectedType}
          onChange={(e) => setSelectedType(e.target.value)}
          style={{ maxWidth: "230px" }}
        >
          <option value="">Todos los Tipos</option>
          <option value="DirectSale">🛍️ Venta Directa</option>
          <option value="Service">🛠️ Servicios Intangibles</option>
          <option value="Kit">🧩 Productos Ensamblados</option>
          <option value="Manufactured">🏭 Productos Fabricados</option>
          <option value="SparePart">🔧 Repuestos Técnicos</option>
          <option value="RawMaterial">🧱 Materias Primas</option>
        </select>

        <select
          value={selectedCategory}
          onChange={(e) => setSelectedCategory(e.target.value)}
          style={{ maxWidth: "200px" }}
        >
          <option value="">Todas las Categorías</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </select>

        <select
          value={catalogFilter}
          onChange={(e) => setCatalogFilter(e.target.value as "all" | "inCatalog" | "internal")}
          style={{ maxWidth: "200px" }}
        >
          <option value="all">🌐 Todos los Productos</option>
          <option value="inCatalog">✅ Publicados en Catálogo</option>
          <option value="internal">🔒 Solo Uso Interno</option>
        </select>
      </div>

      {error && <div className="alert">{error}</div>}

      {/* Main Content Table */}
      <section className="card pad">
        {loading ? (
          <div className="muted t-center" style={{ padding: "32px" }}>
            Cargando catálogo de productos...
          </div>
        ) : (
          <div className="table-wrap table-pinned">
            <table>
              <thead>
                <tr>
                  <th className="t-center" style={{ width: 50 }}>Foto</th>
                  <th>Código / SKU</th>
                  <th>Descripción del Artículo</th>
                  <th>Tipo</th>
                  <th>Portal B2B</th>
                  <th>Categoría</th>
                  <th>Moneda</th>
                  <th className="t-right">Precio Base</th>
                  <th className="t-right">Equiv. ARS</th>
                  <th className="t-center">Stock / Trazabilidad</th>
                  <th className="t-right">Acciones</th>
                </tr>
              </thead>
              <tbody>
                {filteredProducts.map((item) => {
                  const curr = currencyMeta[item.saleCurrency] ?? { label: item.saleCurrency, detail: "", symbol: "$" };
                  const typeLabel = productTypeLabels[item.type] ?? item.type;
                  const isPublic = item.customAttributes?.showInCatalog !== "false";

                  // Live exchange rate conversion to ARS
                  let priceInArs = item.basePrice;
                  if (item.saleCurrency === "USD_BILLETE" && rates) {
                    priceInArs = item.basePrice * rates.usdBillete.venta;
                  } else if (item.saleCurrency === "USD_DIVISA" && rates) {
                    priceInArs = item.basePrice * rates.usdDivisa.venta;
                  }

                  return (
                    <tr key={item.id} onClick={() => navigate(`/productos/${item.id}/editar`)}>
                      <td className="t-center">
                        {item.imagePath ? (
                          <img
                            src={item.imagePath}
                            alt={item.name}
                            style={{
                              width: 40,
                              height: 40,
                              objectFit: "contain",
                              borderRadius: 8,
                              border: "1px solid var(--lc-line)",
                              background: "var(--lc-surface)"
                            }}
                          />
                        ) : (
                          <div
                            style={{
                              width: 40,
                              height: 40,
                              borderRadius: 8,
                              background: "var(--lc-surface-2)",
                              display: "grid",
                              placeItems: "center",
                              fontSize: "1.1rem",
                              border: "1px solid var(--lc-line)"
                            }}
                          >
                            {productTypeMeta[item.type]?.icon ?? "📦"}
                          </div>
                        )}
                      </td>
                      <td>
                        <strong>{item.code}</strong>
                      </td>
                      <td>
                        <div><strong>{item.name}</strong></div>
                        {item.description && (
                          <div className="muted t-small">{item.description}</div>
                        )}
                      </td>
                      <td>
                        <span className={`badge ${productTypeMeta[item.type]?.badgeClass ?? "off"}`}>
                          {productTypeMeta[item.type]?.icon ?? "📦"} {productTypeLabels[item.type] ?? item.type}
                        </span>
                      </td>
                      <td>
                        {isPublic ? (
                          <span className="badge ok t-small">🌐 Catálogo</span>
                        ) : (
                          <span className="badge off t-small">🔒 Interno</span>
                        )}
                      </td>
                      <td className="muted">
                        {item.categoryName || "—"}
                      </td>
                      <td>
                        <span className={`badge ${item.saleCurrency !== "ARS" ? "warn" : ""}`} title={curr.detail}>
                          {curr.label}
                        </span>
                      </td>
                      <td className="t-right t-mono t-strong">
                        {curr.symbol} {item.basePrice.toLocaleString("es-AR", { minimumFractionDigits: 2 })}
                      </td>
                      <td className="t-right t-mono t-accent t-strong">
                        $ {priceInArs.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                      </td>
                      <td className="t-center">
                        <div style={{ display: "flex", gap: "6px", justifyContent: "center", alignItems: "center" }}>
                          {item.type === "Service" || !item.trackStock ? (
                            <span className="badge off t-small">
                              🛠️ Sin stock
                            </span>
                          ) : (
                            <span className={`badge t-small ${item.stock < 0 ? "prio-high" : "ok"}`}>
                              {item.stock} {item.baseUnit}
                            </span>
                          )}
                          {item.hasSerialNumber && <span className="tag">Serie</span>}
                          {item.trackLot && <span className="tag">Lote</span>}
                        </div>
                      </td>
                      <td className="t-right">
                        <div style={{ display: "flex", gap: "6px", justifyContent: "flex-end" }}>
                          {item.type !== "Service" && item.trackStock && (
                            <>
                            <button
                              type="button"
                              title="Cargar o corregir el stock"
                              onClick={(e) => {
                                e.stopPropagation();
                                navigate(`/inventario?recuento=${item.id}`);
                              }}
                              className="btn ghost compact"
                            >
                              ⚖️ Recuento
                            </button>
                            <button
                              type="button"
                              title="¿Dónde se usó?"
                              aria-label="¿Dónde se usó?"
                              onClick={(e) => {
                                e.stopPropagation();
                                navigate(`/inventario?usos=${item.id}`);
                              }}
                              className="btn ghost compact"
                            >
                              📜
                            </button>
                            </>
                          )}
                          <button
                            type="button"
                            onClick={(e) => {
                              e.stopPropagation();
                              navigate(`/productos/${item.id}/editar`);
                            }}
                            className="btn ghost compact"
                          >
                            Editar
                          </button>
                          <button
                            type="button"
                            onClick={(e) => handleDelete(e, item.id, item.name)}
                            className="btn danger compact"
                          >
                            Eliminar
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
                {products.length === 0 && (
                  <tr>
                    <td colSpan={9} className="muted t-center">
                      No se encontraron artículos con los filtros seleccionados.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {/* Modal Nueva Categoría */}
      {showCategoryModal && (
        <div className="modal-backdrop" role="dialog" aria-modal="true">
          <div className="modal-card" style={{ width: "min(460px, 100%)" }}>
            <h3>Nueva Categoría de Catálogo</h3>
            <form onSubmit={handleCreateCategory} className="stack" style={{ marginTop: "16px" }}>
              <label>
                Nombre de la Categoría *
                <input
                  type="text"
                  required
                  value={newCatName}
                  onChange={(e) => setNewCatName(e.target.value)}
                  placeholder="Ej: Instrumentación Técnica, Repuestos"
                />
              </label>

              <label>
                Descripción
                <textarea
                  rows={2}
                  value={newCatDesc}
                  onChange={(e) => setNewCatDesc(e.target.value)}
                  placeholder="Descripción opcional de la categoría..."
                />
              </label>

              <div className="toolbar" style={{ justifyContent: "flex-end", marginTop: "12px" }}>
                <button
                  type="button"
                  onClick={() => setShowCategoryModal(false)}
                  className="btn ghost"
                >
                  Cancelar
                </button>
                <button
                  type="submit"
                  disabled={savingCategory}
                  className="btn"
                >
                  {savingCategory ? "Guardando..." : "Guardar Categoría"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Modal Resumen de Importación de Productos */}
      {importStatus && (
        <div className="modal-backdrop" role="dialog" aria-modal="true">
          <div className="modal-card" style={{ width: "min(560px, 100%)" }}>
            <div style={{ display: "flex", alignItems: "center", gap: "10px", marginBottom: "16px" }}>
              <span className="t-xl">{importStatus.failed === 0 ? "🎉" : "📋"}</span>
              <div>
                <h3 style={{ margin: 0 }}>
                  Resultado de la Importación
                </h3>
                <div className="muted t-small">
                  Procesamiento de catálogo desde archivo Excel
                </div>
              </div>
            </div>

            <div style={{ display: "flex", gap: "12px", marginBottom: "16px" }}>
              <div className="t-center" style={{ flex: 1, padding: "12px", borderRadius: "10px", background: "rgba(16, 185, 129, 0.1)", border: "1px solid rgba(16, 185, 129, 0.3)" }}>
                <div className="t-ok" style={{ fontSize: "1.4rem", fontWeight: 900 }}>{importStatus.success}</div>
                <div className="t-small t-strong t-ok">Productos Importados</div>
              </div>
              {importStatus.failed > 0 && (
                <div className="t-center" style={{ flex: 1, padding: "12px", borderRadius: "10px", background: "rgba(239, 68, 68, 0.1)", border: "1px solid rgba(239, 68, 68, 0.3)" }}>
                  <div className="t-danger" style={{ fontSize: "1.4rem", fontWeight: 900 }}>{importStatus.failed}</div>
                  <div className="t-small t-strong t-danger">Filas con Observación</div>
                </div>
              )}
            </div>

            {importStatus.errors.length > 0 && (
              <div className="box" style={{ maxHeight: "180px", overflowY: "auto", marginBottom: "16px" }}>
                <div className="t-strong t-small muted" style={{ marginBottom: "6px" }}>DETALLE DE OBSERVACIONES:</div>
                <ul className="t-small t-danger" style={{ margin: 0, paddingLeft: "16px" }}>
                  {importStatus.errors.map((err, idx) => (
                    <li key={idx} style={{ marginBottom: "4px" }}>{err}</li>
                  ))}
                </ul>
              </div>
            )}

            <div className="toolbar" style={{ justifyContent: "flex-end" }}>
              <button
                type="button"
                className="btn"
                onClick={() => setImportStatus(null)}
              >
                Entendido
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
};
