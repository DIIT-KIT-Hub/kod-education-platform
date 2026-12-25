using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;

/// <summary>
/// Creates the chosen types of a pack and its base route. What the organization has already is left as it is.
/// </summary>
/// <param name="Id">The pack.</param>
/// <param name="Codes">The codes of the types to create.</param>
/// <param name="IncludeRoute">Whether to create the base route too.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record InstallDocumentPackCommand(string Id, IReadOnlyList<string> Codes, bool IncludeRoute) : ICommand<Result<DocumentPackInstallationDto>>;
