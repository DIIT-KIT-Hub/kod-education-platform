using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;

/// <summary>
/// Keeps a route under a name.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether every author of the organization uses it.</param>
/// <param name="Signature">The signature every signer makes (nothing chosen: each document takes the one of its file).</param>
/// <param name="Stages">The stages in order.</param>
/// <param name="ForTypeId">The type of documents a shared route is written for, if any: the conditions of its stages may ask of its fields.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record CreateSavedRouteCommand(
    string Name,
    bool IsShared,
    SignatureChoiceDto Signature,
    IReadOnlyList<RouteStage> Stages,
    Guid? ForTypeId = null) : ICommand<Result<Guid>>;
