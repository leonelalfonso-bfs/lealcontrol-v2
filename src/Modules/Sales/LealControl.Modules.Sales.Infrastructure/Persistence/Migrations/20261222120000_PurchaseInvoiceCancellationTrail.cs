using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Migrations;

/// <summary>
/// Quién, cuándo y por qué se anuló una factura de compra. De las ya anuladas solo se conoce el motivo, si se escribió
/// (quedaba al final de las observaciones).
/// </summary>
[DbContext(typeof(SalesDbContext))]
[Migration("20261222120000_PurchaseInvoiceCancellationTrail")]
public sealed class PurchaseInvoiceCancellationTrail : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE purchases.purchase_invoices
                ADD COLUMN IF NOT EXISTS "CancelledAtUtc" timestamp with time zone,
                ADD COLUMN IF NOT EXISTS "CancelledBy" text,
                ADD COLUMN IF NOT EXISTS "CancellationReason" text;
            UPDATE purchases.purchase_invoices
                SET "CancellationReason" = substring("Notes" from 'Anulada: ([^\n]+)$')
                WHERE "Status" = 'Cancelled' AND "CancellationReason" IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE purchases.purchase_invoices
                DROP COLUMN IF EXISTS "CancelledAtUtc",
                DROP COLUMN IF EXISTS "CancelledBy",
                DROP COLUMN IF EXISTS "CancellationReason";
            """);
    }
}
