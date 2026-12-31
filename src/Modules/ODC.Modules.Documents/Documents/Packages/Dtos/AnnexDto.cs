using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Dtos;

namespace ODC.Modules.Documents.Documents.Packages.Dtos;

/// <summary>
/// An annex of a document.
/// </summary>
/// <param name="Id">The annex, a document of its own.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Type">The type.</param>
/// <param name="File">The file.</param>
/// <param name="Fields">The values of the type's own fields.</param>
/// <param name="Status">The state, which every document of the package shares.</param>
/// <param name="Signature">The signature every signer makes.</param>
/// <param name="SignedCount">How many signers signed this annex, and keepers put the seal on it.</param>
/// <param name="SignersCount">How many have to.</param>
/// <param name="CanSign">Whether it waits now for the signature of the current user.</param>
/// <param name="CombinedSignatureId">The signature whose file holds the annex with every signature, if there is one.</param>
/// <param name="CanBeDeleted">Whether removing it deletes it: one that keeps signatures becomes a document of its own.</param>
/// <param name="Revision">The revision of the annex, which its change names: told only to its author while they may change it.</param>
/// <param name="CanSeal">Whether it waits now for the seal of the organization from the current user.</param>
/// <param name="IsReceived">Whether it came with an incoming document a journal holds: its file is neither replaced nor taken off.</param>
public sealed record AnnexDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    string? Description,
    DocumentTypeRefDto Type,
    DocumentFileInfoDto File,
    IReadOnlyList<DocumentFieldValueDto> Fields,
    DocumentStatus Status,
    SignatureProfileDto Signature,
    int SignedCount,
    int SignersCount,
    bool CanSign,
    Guid? CombinedSignatureId,
    bool CanBeDeleted,
    int? Revision,
    bool CanSeal = false,
    bool IsReceived = false);
