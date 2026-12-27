namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A code of a party whose check digit is right.
/// </summary>
/// <param name="Code">The digits.</param>
/// <param name="IsPersonal">Whether it is the taxpayer number of a person, not the code of a legal entity.</param>
/// <param name="IsNamed">Whether the word for such a code stands before it.</param>
/// <param name="HasRole">Whether the side is named by its role.</param>
/// <param name="Line">Its line.</param>
/// <param name="Start">Where it begins.</param>
internal sealed record FoundCode(string Code, bool IsPersonal, bool IsNamed, bool HasRole, CaptureLine Line, int Start);
