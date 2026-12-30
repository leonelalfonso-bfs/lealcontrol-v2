using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

public sealed record MovementLinkInvoice(Guid Id, string Number, decimal Amount);

/// <summary>
/// Con qué está vinculado un movimiento. Type: PaymentOrder, CollectionReceipt, Cheque, Transfer, ExpenseReport o Missing (el
/// documento ya no está). OnAccount: lo que ese pago o cobro no aplicó a ninguna factura.
/// </summary>
public sealed record MovementLink(string Type, Guid? Id, string Number, Guid? PartyId, string? PartyName, string Currency, decimal OnAccount, IReadOnlyList<MovementLinkInvoice> Invoices);

public sealed record ChequeBankLink(Guid AccountId, string AccountName, DateTime Date);
public sealed record ChequeLinks(Guid ChequeId, IReadOnlyList<MovementLink> Documents, ChequeBankLink? Bank);

/// <summary>A qué corresponde cada movimiento del banco: la orden de pago o el recibo, con sus facturas, el cheque o la otra cuenta.</summary>
internal static class FinanceMovementLinks
{
    private sealed record NameRow(Guid Id, string Name);

    public static async Task<ILookup<Guid, MovementLink>> LoadAsync(FinanceDbContext db, Guid tenantId, IReadOnlyCollection<FinancialMovement> rows, CancellationToken ct)
    {
        var rowIds = rows.Select(r => r.Id).ToList();
        // Un renglón del banco puede juntar varios pagos o cobros del sistema: cada uno trae su documento.
        var parts = await db.Movements.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.MatchedMovementId != null && rowIds.Contains(m.MatchedMovementId.Value)).ToListAsync(ct);
        var ownerOf = rows.ToDictionary(r => r.Id, r => r.Id);
        foreach (var p in parts) ownerOf[p.Id] = p.MatchedMovementId!.Value;

        var refs = new List<(Guid Row, string Type, Guid Id)>();
        foreach (var m in rows.Concat(parts))
            if (m.LinkedEntityId is { } id && !string.IsNullOrEmpty(m.LinkedEntityType)) refs.Add((ownerOf[m.Id], m.LinkedEntityType, id));

        // El cheque lleva a la orden con la que se entregó o al recibo con el que entró.
        var movementIds = ownerOf.Keys.ToList();
        var chequeIds = refs.Where(r => r.Type == "ReceivedCheque").Select(r => r.Id).ToList();
        var cheques = await db.ReceivedCheques.AsNoTracking()
            .Where(c => c.TenantId == tenantId && (chequeIds.Contains(c.Id) || (c.BankMovementId != null && movementIds.Contains(c.BankMovementId.Value)))).ToListAsync(ct);
        foreach (var c in cheques)
        {
            var owners = refs.Where(r => r.Type == "ReceivedCheque" && r.Id == c.Id).Select(r => r.Row).ToList();
            if (c.BankMovementId is { } bank && ownerOf.TryGetValue(bank, out var owner)) owners.Add(owner);
            foreach (var row in owners.Distinct())
            {
                refs.Add((row, "ReceivedCheque", c.Id));
                if (c.Direction == ChequeDirection.Issued && c.PaymentOrderId is { } order) refs.Add((row, "PaymentOrder", order));
                if (c.Direction == ChequeDirection.Received && c.CollectionReceiptId is { } receipt) refs.Add((row, "CollectionReceipt", receipt));
            }
        }
        refs = refs.Distinct().ToList();

        List<Guid> Ids(string type) => refs.Where(r => r.Type == type).Select(r => r.Id).Distinct().ToList();
        var orderIds = Ids("PaymentOrder");
        var receiptIds = Ids("CollectionReceipt");
        var reportIds = Ids("ExpenseReport");
        var reports = await db.ExpenseReports.AsNoTracking().Where(r => r.TenantId == tenantId && reportIds.Contains(r.Id))
            .Select(r => new { r.Id, r.Number, r.EmployeeName }).ToListAsync(ct);

        var links = await DocumentsAsync(db, tenantId, orderIds, receiptIds, ct);
        foreach (var c in cheques)
            links[("ReceivedCheque", c.Id)] = new("Cheque", c.Id, c.CheckNumber, null, c.Direction == ChequeDirection.Issued ? null : c.ReceivedFrom ?? c.IssuerName, c.Currency, 0m, []);
        foreach (var r in reports)
            links[("ExpenseReport", r.Id)] = new("ExpenseReport", r.Id, r.Number, null, r.EmployeeName, "ARS", 0m, []);

        var result = refs.Select(r => (r.Row, Link: links.GetValueOrDefault((r.Type, r.Id)) ?? new MovementLink("Missing", null, "", null, null, "", 0m, []))).Distinct()
            // Primero el pago o el cobro, después el cheque con que se hizo.
            .OrderBy(x => x.Link.Type == "Cheque" ? 1 : 0).ThenBy(x => x.Link.Number, StringComparer.Ordinal).ToList();

        var transferIds = rows.Where(r => r.TransferId.HasValue).Select(r => r.TransferId!.Value).Distinct().ToList();
        if (transferIds.Count > 0)
        {
            var others = await (from m in db.Movements.AsNoTracking()
                                join a in db.Accounts.AsNoTracking() on m.AccountId equals a.Id
                                where m.TenantId == tenantId && m.TransferId != null && transferIds.Contains(m.TransferId.Value)
                                select new { m.TransferId, m.AccountId, a.Name }).ToListAsync(ct);
            foreach (var row in rows.Where(r => r.TransferId.HasValue))
                if (others.FirstOrDefault(o => o.TransferId == row.TransferId && o.AccountId != row.AccountId) is { } other)
                    result.Add((row.Id, new("Transfer", other.AccountId, "", null, other.Name, row.Currency, 0m, [])));
        }
        return result.ToLookup(x => x.Row, x => x.Link);
    }

    /// <summary>Órdenes de pago y recibos, cada uno con sus facturas y lo que quedó a cuenta.</summary>
    private static async Task<Dictionary<(string Type, Guid Id), MovementLink>> DocumentsAsync(FinanceDbContext db, Guid tenantId, List<Guid> orderIds, List<Guid> receiptIds, CancellationToken ct)
    {
        var orders = await db.PaymentOrders.AsNoTracking().Where(o => o.TenantId == tenantId && orderIds.Contains(o.Id)).ToListAsync(ct);
        var paid = (await db.PaymentOrderImputations.AsNoTracking().Where(i => i.TenantId == tenantId && orderIds.Contains(i.PaymentOrderId)).ToListAsync(ct)).ToLookup(i => i.PaymentOrderId);
        var receipts = await db.CollectionReceipts.AsNoTracking().Where(r => r.TenantId == tenantId && receiptIds.Contains(r.Id)).ToListAsync(ct);
        var collected = (await db.CollectionReceiptImputations.AsNoTracking()
            .Where(i => i.TenantId == tenantId && receiptIds.Contains(i.ReceiptId) && i.Status == "Active").ToListAsync(ct)).ToLookup(i => i.ReceiptId);
        var customers = await CustomerNamesAsync(db, tenantId, receipts.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value).Distinct().ToArray(), ct);
        var links = new Dictionary<(string Type, Guid Id), MovementLink>();
        foreach (var o in orders)
            links[("PaymentOrder", o.Id)] = new("PaymentOrder", o.Id, o.OrderNumber, o.SupplierId, o.SupplierName, o.Currency,
                Math.Max(0m, o.Amount - paid[o.Id].Sum(i => i.AmountImputed)),
                paid[o.Id].Select(i => new MovementLinkInvoice(i.PurchaseInvoiceId, i.InvoiceNumber, i.AmountImputed)).ToList());
        foreach (var r in receipts)
        {
            var invoices = collected[r.Id].Select(i => new MovementLinkInvoice(i.InvoiceId, i.InvoiceNumber, i.AmountImputed)).ToList();
            // Los recibos viejos de una sola factura no tienen imputación: están aplicados enteros.
            if (invoices.Count == 0 && r.InvoiceId is { } only) invoices.Add(new(only, "", r.Amount));
            links[("CollectionReceipt", r.Id)] = new("CollectionReceipt", r.Id, r.ReceiptNumber, r.CustomerId, r.CustomerId is { } c ? customers.GetValueOrDefault(c) : null, r.Currency,
                Math.Max(0m, r.Amount - invoices.Sum(i => i.Amount)), invoices);
        }
        return links;
    }

    /// <summary>
    /// Con qué está vinculado cada cheque: el recibo con el que entró, la orden de pago con la que se entregó y el renglón del banco.
    /// Si el depósito ya se unió al extracto, manda la fecha del extracto.
    /// </summary>
    public static async Task<List<ChequeLinks>> ForChequesAsync(FinanceDbContext db, Guid tenantId, CancellationToken ct)
    {
        var cheques = await db.ReceivedCheques.AsNoTracking()
            .Where(c => c.TenantId == tenantId && (c.PaymentOrderId != null || c.CollectionReceiptId != null || c.BankMovementId != null))
            .Select(c => new { c.Id, c.PaymentOrderId, c.CollectionReceiptId, c.BankMovementId }).ToListAsync(ct);
        var documents = await DocumentsAsync(db, tenantId, cheques.Where(c => c.PaymentOrderId.HasValue).Select(c => c.PaymentOrderId!.Value).Distinct().ToList(),
            cheques.Where(c => c.CollectionReceiptId.HasValue).Select(c => c.CollectionReceiptId!.Value).Distinct().ToList(), ct);
        var movementIds = cheques.Where(c => c.BankMovementId.HasValue).Select(c => c.BankMovementId!.Value).Distinct().ToList();
        var movements = await (from m in db.Movements.AsNoTracking()
                               join a in db.Accounts.AsNoTracking() on m.AccountId equals a.Id
                               join s in db.Movements.AsNoTracking() on m.MatchedMovementId equals (Guid?)s.Id into statement
                               from s in statement.DefaultIfEmpty()
                               where m.TenantId == tenantId && movementIds.Contains(m.Id)
                               select new { m.Id, m.AccountId, a.Name, Date = s == null ? m.OperationDateUtc : s.OperationDateUtc }).ToDictionaryAsync(m => m.Id, ct);

        MovementLink? Document(string type, Guid? id) => id is { } value
            ? documents.GetValueOrDefault((type, value)) ?? new MovementLink("Missing", null, "", null, null, "", 0m, []) : null;
        return cheques.Select(c => new ChequeLinks(c.Id,
            new[] { Document("CollectionReceipt", c.CollectionReceiptId), Document("PaymentOrder", c.PaymentOrderId) }.OfType<MovementLink>().ToList(),
            c.BankMovementId is { } id && movements.TryGetValue(id, out var m) ? new ChequeBankLink(m.AccountId, m.Name, m.Date) : null)).ToList();
    }

    private static async Task<Dictionary<Guid, string>> CustomerNamesAsync(FinanceDbContext db, Guid tenantId, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0 || !await db.Database.SqlQuery<bool>($"""SELECT to_regclass('crm.customers') IS NOT NULL AS "Value" """).SingleAsync(ct)) return [];
        return (await db.Database.SqlQuery<NameRow>($"""SELECT "Id", "LegalName" AS "Name" FROM crm.customers WHERE "TenantId" = {tenantId} AND "Id" = ANY({ids})""").ToListAsync(ct))
            .ToDictionary(x => x.Id, x => x.Name);
    }
}
