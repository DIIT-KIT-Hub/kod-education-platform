namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// The reports of the tool that checked an imported file by the trusted lists of the EU.
/// </summary>
public enum EuropeanReportKind
{
    /// <summary>The validation report by ETSI TS 119 102-2 (XML).</summary>
    Etsi = 0,

    /// <summary>The simple report (PDF).</summary>
    Pdf = 1,
}
