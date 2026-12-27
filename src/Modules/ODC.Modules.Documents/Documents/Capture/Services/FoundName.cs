namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// The name of a party after its legal form.
/// </summary>
/// <param name="Whole">The form with the name, as the text has them.</param>
/// <param name="Name">The name alone.</param>
/// <param name="HasRole">Whether the side is named by its role.</param>
/// <param name="Line">Its line.</param>
/// <param name="Start">Where it begins.</param>
internal sealed record FoundName(string Whole, string Name, bool HasRole, CaptureLine Line, int Start);
