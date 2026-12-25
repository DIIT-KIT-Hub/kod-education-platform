namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file signed outside the cabinet, as it was handed over.
/// </summary>
/// <param name="FileName">Its name (names the content it holds; decides nothing about its format).</param>
/// <param name="Content">Its bytes.</param>
/// <param name="Original">The file a detached signature signs, if it was handed over.</param>
/// <param name="Now">The moment of the check: a signature without a proven time is judged at it.</param>
internal sealed record SignedContainer(string FileName, byte[] Content, InspectedFile? Original, DateTimeOffset Now);
