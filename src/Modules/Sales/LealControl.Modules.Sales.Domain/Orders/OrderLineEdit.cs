namespace LealControl.Modules.Sales.Domain.Orders;

/// <summary>Un renglón tal como quedó al editar el pedido. Sin Id, es nuevo.</summary>
public sealed record OrderLineEdit(Guid? Id, Guid? ProductId, string Description, decimal Quantity, decimal UnitPrice,
    string CurrencyCode, decimal DiscountPercent, decimal TaxRate, bool IsOptional);
