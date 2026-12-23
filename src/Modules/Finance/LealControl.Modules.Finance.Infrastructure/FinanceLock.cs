using Microsoft.EntityFrameworkCore;

namespace LealControl.Modules.Finance.Infrastructure;

/// <summary>
/// Un documento de tesorería por vez y por empresa: dos personas cobrando la misma factura o usando el mismo cheque en el
/// mismo momento ven el saldo que dejó la otra. El bloqueo es de la conexión, así convive con las transacciones internas.
/// </summary>
internal sealed class FinanceLock : IAsyncDisposable
{
    private readonly FinanceDbContext? _db;
    private readonly string _key;

    private FinanceLock(FinanceDbContext? db, string key) => (_db, _key) = (db, key);

    public static async Task<FinanceLock> AcquireAsync(FinanceDbContext db, Guid tenantId, CancellationToken ct)
    {
        var key = $"finance-documents:{tenantId}";
        if (!db.Database.IsRelational()) return new FinanceLock(null, key);
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock(hashtextextended({key}, 0))", ct);
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }
        return new FinanceLock(db, key);
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is null) return;
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock(hashtextextended({_key}, 0))", CancellationToken.None);
        }
        finally
        {
            await _db.Database.CloseConnectionAsync();
        }
    }
}
