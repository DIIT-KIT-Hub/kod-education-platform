using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;

/// <summary>
/// The document as the invited person sees it: what they need to decide, and nothing of the other participants but how many
/// signatures there are.
/// </summary>
/// <param name="Organization">The organization that asks for the signature.</param>
/// <param name="AuthorName">Who sent the document.</param>
/// <param name="SignerName">The invited person, as the author named them.</param>
/// <param name="RegistrationNumber">The registration number, if the document has one yet.</param>
/// <param name="Title">The title.</param>
/// <param name="SentAt">When it was sent.</param>
/// <param name="FileName">The name of the file.</param>
/// <param name="FileSize">Its size.</param>
/// <param name="FileSha256">Its SHA-256: the browser checks it before it shows or signs the file.</param>
/// <param name="ContentType">Its type.</param>
/// <param name="Signature">The signature the author chose.</param>
/// <param name="SignatureCount">How many signatures the document has.</param>
/// <param name="CanAct">Whether it waits for the person now (an earlier stage may not be finished).</param>
/// <param name="ExpiresAt">When the invitation ends, while it waits for a decision.</param>
/// <param name="SignedAt">When the person signed.</param>
/// <param name="AvailableUntil">Until when the signed document may be downloaded here.</param>
/// <param name="European">Whether the person signs in a program of their own with a key issued in the EU.</param>
public sealed record ExternalDocumentDto(
    string Organization,
    string AuthorName,
    string SignerName,
    string? RegistrationNumber,
    string Title,
    DateTimeOffset? SentAt,
    string FileName,
    long FileSize,
    string FileSha256,
    string ContentType,
    SignatureProfileDto Signature,
    int SignatureCount,
    bool CanAct,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? SignedAt,
    DateTimeOffset? AvailableUntil,
    bool European);
