using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a new signature is checked against.
/// </summary>
/// <param name="Format">The signature format.</param>
/// <param name="Document">The registered document's bytes.</param>
/// <param name="Signed">The new signature file.</param>
/// <param name="Previous">The signature file it was added to (a cumulative format), or <see langword="null"/>.</param>
/// <param name="NotBefore">The earliest acceptable signing time (the document's submission, less a skew).</param>
/// <param name="NotAfter">The latest acceptable signing time (now, plus a skew).</param>
/// <param name="Now">The current moment (the signing time of a signature that names none).</param>
/// <param name="LastName">The signer's surname in the cabinet.</param>
/// <param name="FirstName">The signer's first name in the cabinet.</param>
/// <param name="MiddleName">The signer's patronymic in the cabinet.</param>
/// <param name="TaxNumber">
/// The signer's taxpayer number (РНОКПП) in the cabinet, when entered: the certificate must then carry the same one.
/// </param>
/// <param name="Priority">
/// Whose turn comes first at the verifier of the national algorithms: a document's signature (high) or one the file
/// signing tool keeps (low).
/// </param>
/// <param name="Files">
/// The signed files of a container of several files (ASiC-E of the file signing tool), or <see langword="null"/> for one
/// file (<paramref name="Document"/>): each must be a data file of the container, unchanged, and the container must hold
/// nothing else.
/// </param>
public sealed record SignatureEvidence(
    SignatureFormat Format,
    ReadOnlyMemory<byte> Document,
    ReadOnlyMemory<byte> Signed,
    ReadOnlyMemory<byte>? Previous,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    DateTimeOffset Now,
    string LastName,
    string FirstName,
    string? MiddleName,
    string? TaxNumber = null,
    NationalSignaturePriority Priority = NationalSignaturePriority.High,
    IReadOnlyList<ReadOnlyMemory<byte>>? Files = null);
