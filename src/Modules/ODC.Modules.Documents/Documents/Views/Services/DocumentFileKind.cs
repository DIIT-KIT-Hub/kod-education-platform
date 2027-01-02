namespace ODC.Modules.Documents.Documents.Views.Services;

/// <summary>
/// Which file of a document was opened or downloaded.
/// </summary>
internal enum DocumentFileKind
{
    /// <summary>The document's file (the version the person sees).</summary>
    Document = 0,

    /// <summary>A signature's file; the newest cumulative one holds the document with all its signatures.</summary>
    Signature = 1,

    /// <summary>The file of an annulled signature.</summary>
    AnnulledSignature = 2,

    /// <summary>The version of the document an annulled signature signed.</summary>
    AnnulledVersion = 3,

    /// <summary>The file an imported document came in.</summary>
    ImportedContainer = 4,

    /// <summary>The long-term copy of a signature's file.</summary>
    LongTermCopy = 5,

    /// <summary>The ETSI validation report of an imported file by the trusted lists of the EU.</summary>
    EuropeanEtsiReport = 6,

    /// <summary>The same check's report as a PDF.</summary>
    EuropeanPdfReport = 7,
}
