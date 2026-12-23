using LealControl.Modules.Sales.Domain.Invoices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace LealControl.Modules.Sales.Infrastructure.Persistence;

/// <summary>
/// Un borrador no es deuda del cliente hasta que ARCA lo autoriza. Donde la emisión en ARCA está apagada, el borrador es
/// el comprobante definitivo y cuenta. Proformas y comprobantes que no van a ARCA cuentan siempre.
/// </summary>
internal static class DraftDebt
{
    public static bool AwaitsArca(SalesDbContext db) =>
        db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.ApplicationServiceProvider?
            .GetService(typeof(IConfiguration)) is IConfiguration configuration
        && configuration.GetValue<bool>("Arca:EnableInvoiceAuthorization");

    public static bool IsAwaiting(string invoiceType, string status) => status == "Draft" && FiscalVoucherCodes.For(invoiceType) is not null;
}
