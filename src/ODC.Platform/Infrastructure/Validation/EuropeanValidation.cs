namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// What the tool of the European validation service concluded about a file.
/// </summary>
/// <param name="Signatures">The signatures it found.</param>
/// <param name="ListsAt">When the trusted lists it used were fetched.</param>
/// <param name="EtsiReport">Its validation report by ETSI TS 119 102-2 (XML).</param>
/// <param name="PdfReport">Its simple report as a PDF.</param>
public sealed record EuropeanValidation(IReadOnlyList<EuropeanFinding> Signatures, DateTimeOffset ListsAt, byte[] EtsiReport, byte[] PdfReport);
