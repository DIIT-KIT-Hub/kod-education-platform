using ODC.Modules.Documents.Documents.Domain;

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
/// <param name="TaxNumber">
/// The signer's taxpayer number (РНОКПП) in the cabinet: the certificate must carry the same one. Nobody signs without
/// it (<see cref="SignerTaxNumbers"/>), so a namesake's certificate never passes for the signer's (review C1).
/// </param>
/// <param name="Priority">
/// Whose turn comes first at the verifier of the national algorithms: a document's signature (high) or one the file
/// signing tool keeps (low).
/// </param>
/// <param name="Files">
/// The signed files of a signature of several files (ASiC-E or XAdES of the file signing tool), or <see langword="null"/>
/// for one file (<paramref name="Document"/>): each must be a data file of the container (or a file the XAdES signature
/// names), unchanged, and the signature must cover nothing else.
/// </param>
/// <param name="FileNames">
/// The names of the signed files in the order of <paramref name="Files"/> (of <paramref name="Document"/> for one), or
/// <see langword="null"/>: a detached XAdES signature of several files names each by its name, and the verifier of the
/// national algorithms needs to know which data each name stands for.
/// </param>
/// <param name="Enveloped">
/// Whether a CAdES signature must hold the signed bytes inside (an enveloped signature, as the confirmation of a taxpayer
/// number asks: <see cref="TaxNumberChallenges"/>): a detached one is refused as one of other bytes.
/// </param>
/// <param name="AtReceipt">
/// Whether the certificate is judged at the moment of receipt (<paramref name="Now"/>) whatever time the signature names
/// (review R2-W03): the statement of a taxpayer number is signed within the life of its challenge, which the server
/// knows, so the signer's clock — the signing-time attribute a browser writes — decides nothing and is not required to
/// fall within <paramref name="NotBefore"/> and <paramref name="NotAfter"/>.
/// </param>
/// <param name="Level">
/// The level the signature must reach (the route's, or the one the file signing tool says it made), or
/// <see langword="null"/> for any: the server finds the level in the signature itself (<see cref="SignatureLevels"/>) and
/// refuses a lower one.
/// </param>
/// <param name="International">
/// Whether the signature must be readable in the EU (the route's choice): one of the national algorithms is refused.
/// </param>
/// <param name="Invited">
/// Whom the certificate must belong to when the signer has no account; <paramref name="TaxNumber"/> counts for nothing then.
/// </param>
/// <param name="SealOf">
/// The code (ЄДРПОУ) of the organization whose electronic seal the signature must be, or <see langword="null"/> for a
/// person's signature. A seal's certificate must be one of a seal and carry this code; <paramref name="TaxNumber"/> is not
/// compared then. A person's certificate never passes for a seal's, nor a seal's for a person's.
/// </param>
/// <param name="Container">
/// What the library reads of <paramref name="Signed"/> when several signatures of one ASiC container are checked one after
/// another (an import), or <see langword="null"/> for one signature.
/// </param>
internal sealed record SignatureEvidence(
    SignatureFormat Format,
    ReadOnlyMemory<byte> Document,
    ReadOnlyMemory<byte> Signed,
    ReadOnlyMemory<byte>? Previous,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    DateTimeOffset Now,
    string TaxNumber,
    NationalSignaturePriority Priority = NationalSignaturePriority.High,
    IReadOnlyList<ReadOnlyMemory<byte>>? Files = null,
    IReadOnlyList<string>? FileNames = null,
    bool Enveloped = false,
    bool AtReceipt = false,
    string? Level = null,
    bool International = false,
    ExpectedSigner? Invited = null,
    string? SealOf = null,
    NationalContainer? Container = null);
