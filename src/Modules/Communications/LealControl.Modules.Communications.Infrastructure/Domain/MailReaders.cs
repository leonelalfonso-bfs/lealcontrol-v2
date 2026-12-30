namespace LealControl.Modules.Communications.Infrastructure.Domain;

/// <summary>
/// Quién lee una casilla: las personas elegidas o, mientras no se elija a nadie, el área a la que pertenece. Es
/// independiente de los módulos: administración puede facturar sin leer el correo de ventas.
/// </summary>
public static class MailReaders
{
    private static readonly IReadOnlyDictionary<MailUse, string[]> Areas = new Dictionary<MailUse, string[]>
    {
        [MailUse.Commercial] = ["sales"],
        [MailUse.Service] = ["sales"],
        [MailUse.Administration] = ["finance", "purchases"],
        [MailUse.Metrology] = ["metrology", "quality"],
        [MailUse.HumanResources] = ["hr"],
        [MailUse.Management] = ["administration"]
    };

    /// <param name="modules">Módulos que el usuario puede ver. Vacío es un usuario dado de baja: no lee nada.</param>
    public static bool Reads(MailUse use, IReadOnlyCollection<Guid>? chosen, Guid userId, IReadOnlySet<string> modules) =>
        chosen is null ? Areas[use].Any(modules.Contains) : modules.Count > 0 && chosen.Contains(userId);
}

/// <summary>Un documento que se manda por mail: de qué casilla sale por defecto y qué módulos lo manejan.</summary>
public sealed record MailDocument(string Type, string Label, MailUse DefaultUse, string[] Modules);

public static class MailDocuments
{
    public static readonly IReadOnlyList<MailDocument> All =
    [
        new("Quote", "Presupuestos", MailUse.Commercial, ["sales"]),
        new("Order", "Pedidos de venta", MailUse.Commercial, ["sales"]),
        new("Remito", "Remitos", MailUse.Commercial, ["sales"]),
        new("Invoice", "Facturas y notas", MailUse.Administration, ["sales", "finance"]),
        new("Receipt", "Recibos de cobro", MailUse.Administration, ["finance"]),
        new("PaymentOrder", "Órdenes de pago", MailUse.Administration, ["finance"]),
        new("AccountStatement", "Estados de cuenta y recordatorios", MailUse.Administration, ["finance"])
    ];

    public static MailDocument? Find(string? type) =>
        All.FirstOrDefault(d => string.Equals(d.Type, type?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Casilla elegida para un tipo de documento. Sin fila, sale de la casilla del área (MailDocument.DefaultUse).</summary>
public sealed class DocumentSender
{
    private DocumentSender() { }
    public Guid TenantId { get; private set; }
    public string DocumentType { get; private set; } = string.Empty;
    public Guid MailAccountId { get; private set; }

    public static DocumentSender For(Guid tenantId, string documentType, Guid mailAccountId) =>
        new() { TenantId = tenantId, DocumentType = documentType, MailAccountId = mailAccountId };
}
