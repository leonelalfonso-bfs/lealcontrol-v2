namespace LealControl.Modules.Accounting.Contracts.Posting;

/// <summary>
/// Documento listo para contabilizar. Finanzas/Ventas lo arman; Contabilidad lo encola o asienta.
/// </summary>
public sealed record PostableDocument(
    string SourceModule,
    string DocumentType,
    string DocumentId,
    string DocumentNumber,
    DateTime Date,
    string Currency,
    decimal ExchangeRate,
    string? CounterpartyType,
    Guid? CounterpartyId,
    string? CounterpartyName,
    string? TemplateHint,
    IReadOnlyDictionary<string, decimal> Amounts,
    IReadOnlyDictionary<string, string> Tags,
    IReadOnlyList<PostableDocumentLine>? Lines = null);

/// <summary>
/// Línea opcional del documento (medio de cobro/pago, ítem de factura, etc.).
/// </summary>
public sealed record PostableDocumentLine(
    string LineType,
    decimal Amount,
    string Currency,
    IReadOnlyDictionary<string, string>? Tags = null);

/// <summary>
/// Constantes de módulos y tipos de documento reconocidos por el motor de plantillas.
/// </summary>
public static class AccountingSourceModules
{
    public const string Sales = "Sales";
    public const string Purchases = "Purchases";
    public const string Finance = "Finance";
    public const string Payroll = "Payroll";
    public const string Inventory = "Inventory";
}

public static class AccountingDocumentTypes
{
    public const string InvoiceA = "InvoiceA";
    public const string InvoiceB = "InvoiceB";
    public const string InvoiceC = "InvoiceC";
    public const string CreditNoteA = "CreditNoteA";
    public const string CreditNoteB = "CreditNoteB";
    public const string CreditNoteC = "CreditNoteC";
    public const string DebitNote = "DebitNote";
    public const string CollectionReceipt = "CollectionReceipt";
    public const string PaymentOrder = "PaymentOrder";
    public const string BankMovement = "BankMovement";
    public const string ChequeDeposit = "ChequeDeposit";
    public const string ChequeReject = "ChequeReject";
    public const string InternalTransfer = "InternalTransfer";
    public const string Payroll = "Payroll";
    public const string All = "All";
}

/// <summary>
/// Claves de importe usadas en <see cref="PostableDocument.Amounts"/> y en plantillas (AmountSource).
/// </summary>
public static class AccountingAmountSources
{
    public const string Total = "Total";
    public const string Net21 = "Net21";
    public const string Net105 = "Net105";
    public const string Net27 = "Net27";
    public const string NetExempt = "NetExempt";
    public const string Vat21 = "Vat21";
    public const string Vat105 = "Vat105";
    public const string Vat27 = "Vat27";
    public const string TotalVat = "TotalVat";
    public const string PerceptionIibb = "PerceptionIibb"; // Percepción de IIBB (practicada en ventas, sufrida en compras)
    public const string PerceptionVat = "PerceptionVat"; // Percepción de IVA sufrida
    public const string OtherTaxes = "OtherTaxes"; // Otros tributos de la factura de compra
    // Usados por plantillas seed actuales del módulo Contabilidad (finance/sales).
    public const string PaymentAmount = "PaymentAmount"; // Importe neto de cobro/pago
    public const string Withholdings = "Withholdings"; // Retenciones/percepciones sufridas o practicadas
    public const string BankAmount = "BankAmount";
    public const string CashAmount = "CashAmount";
    public const string ChequeAmount = "ChequeAmount";
    public const string ThirdPartyChequeAmount = "ThirdPartyChequeAmount";
    public const string OwnChequeAmount = "OwnChequeAmount";
    public const string RetentionAmount = "RetentionAmount";
    public const string CompensationAmount = "CompensationAmount";
    public const string ImputedAmount = "ImputedAmount";
    public const string AdvanceAmount = "AdvanceAmount";
    // Sueldos (liquidación de RRHH).
    public const string GrossSalaries = "GrossSalaries";             // haberes remunerativos y no remunerativos
    public const string EmployerCharges = "EmployerCharges";         // contribuciones, FAL, ART, seguro de vida y del convenio
    public const string NetSalaries = "NetSalaries";                 // neto a pagar
    public const string SocialSecurityToPay = "SocialSecurityToPay"; // F.931: aportes + contribuciones + ART + seguro de vida
    public const string UnionToPay = "UnionToPay";                   // cuotas, solidarios y contribuciones al sindicato
    public const string SalaryAdvances = "SalaryAdvances";           // adelantos recuperados
    public const string GarnishmentsToPay = "GarnishmentsToPay";     // embargos a depositar
    public const string OtherSalaryDeductions = "OtherSalaryDeductions";
    public const string ExchangeGain = "ExchangeGain"; // Diferencia de cambio positiva realizada en el cobro
    public const string ExchangeLoss = "ExchangeLoss"; // Diferencia de cambio negativa realizada en el cobro
    public const string BankFee = "BankFee";
    public const string MovementAmount = "MovementAmount";
    public const string RejectionFees = "RejectionFees";
}
