using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;

/// <summary>
/// Keeps a received file as an incoming document and registers it at once.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="TypeId">The type.</param>
/// <param name="OrganizationUnitId">The unit it is for.</param>
/// <param name="JournalId">The journal.</param>
/// <param name="Facts">What the registrar writes of it.</param>
/// <param name="Fields">The values of the type's own fields.</param>
/// <param name="Tags">The tags; a form without any binds no list at all.</param>
/// <param name="File">The file.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record RegisterIncomingDocumentCommand(
    string Title,
    Guid TypeId,
    Guid OrganizationUnitId,
    Guid JournalId,
    RegistrationFacts Facts,
    IReadOnlyList<DocumentFieldInput> Fields,
    IReadOnlyList<string>? Tags,
    FileUpload File) : ICommand<Result<Guid>>;
