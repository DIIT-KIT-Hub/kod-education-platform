namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// How a stage of the check of an XML signature ended (<see cref="XadesInspection"/>).
/// </summary>
internal enum XadesCheck
{
    /// <summary>The stage ran within its limits.</summary>
    Done,

    /// <summary>The signature goes beyond a limit of <see cref="XadesLimits"/>.</summary>
    TooComplex,

    /// <summary>The server was too busy with other XML signatures to check it.</summary>
    Busy,
}
