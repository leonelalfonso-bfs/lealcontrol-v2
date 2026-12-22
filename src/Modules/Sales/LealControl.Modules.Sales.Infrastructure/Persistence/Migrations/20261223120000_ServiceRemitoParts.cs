using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LealControl.Modules.Sales.Infrastructure.Persistence.Migrations;

/// <summary>Repuestos usados en un servicio, en el remito: si se cobran y a qué precio. Los ítems anteriores se siguen cobrando.</summary>
[DbContext(typeof(SalesDbContext))]
[Migration("20261223120000_ServiceRemitoParts")]
public sealed class ServiceRemitoParts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE sales.remito_items
                ADD COLUMN IF NOT EXISTS "Billable" boolean NOT NULL DEFAULT true,
                ADD COLUMN IF NOT EXISTS "UsedInService" boolean NOT NULL DEFAULT false,
                ADD COLUMN IF NOT EXISTS "UnitPrice" numeric(18,4),
                ADD COLUMN IF NOT EXISTS "DiscountPercent" numeric(8,4) NOT NULL DEFAULT 0,
                ADD COLUMN IF NOT EXISTS "TaxRate" numeric(8,4);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE sales.remito_items
                DROP COLUMN IF EXISTS "Billable",
                DROP COLUMN IF EXISTS "UsedInService",
                DROP COLUMN IF EXISTS "UnitPrice",
                DROP COLUMN IF EXISTS "DiscountPercent",
                DROP COLUMN IF EXISTS "TaxRate";
            """);
    }
}
