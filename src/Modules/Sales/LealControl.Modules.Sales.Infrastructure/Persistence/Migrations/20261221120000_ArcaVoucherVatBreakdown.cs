using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Migrations;

/// <summary>
/// Mis Comprobantes ARCA: el neto e IVA por alícuota (para cargar bien las facturas con 21% y 10,5%), y los comprobantes
/// cuya factura ya se anuló vuelven a quedar pendientes de cargar.
/// </summary>
[DbContext(typeof(SalesDbContext))]
[Migration("20261221120000_ArcaVoucherVatBreakdown")]
public sealed class ArcaVoucherVatBreakdown : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE purchases.purchase_arca_vouchers ADD COLUMN IF NOT EXISTS "VatBreakdown" text;
            UPDATE purchases.purchase_arca_vouchers v
                SET "Status" = 'Pending', "PurchaseInvoiceId" = NULL
                FROM purchases.purchase_invoices i
                WHERE i."Id" = v."PurchaseInvoiceId" AND i."Status" = 'Cancelled' AND v."Status" = 'Registered';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""ALTER TABLE purchases.purchase_arca_vouchers DROP COLUMN IF EXISTS "VatBreakdown";""");
    }
}
