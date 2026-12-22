using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Organizations.Organizations.Commands.CancelOrganizationDeletion;
using ODC.Modules.Organizations.Organizations.Commands.DeleteOrganization;
using ODC.Modules.Organizations.Organizations.Commands.ResumeOrganization;
using ODC.Modules.Organizations.Organizations.Commands.RotateOrganizationPasswords;
using ODC.Modules.Organizations.Organizations.Commands.SuspendOrganization;
using ODC.Modules.Organizations.Organizations.Queries.GetOrganization;
using ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Organizations.Controllers;

/// <summary>
/// The organizations of the cabinet and their life cycle (creating one is creating a top-level unit).
/// </summary>
[Route("api/v1/organizations")]
[RequirePermission(Permissions.Administration.AllOrganizations)]
internal sealed class OrganizationsController : ApiControllerBase
{
    /// <summary>
    /// Lists the organizations.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    [HttpGet]
    public async Task<Results<Ok<List<OrganizationListItemDto>>, ProblemHttpResult>> ListOrganizationsAsync(
        IRequestHandler<ListOrganizationsQuery, Result<List<OrganizationListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListOrganizationsQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Shows one organization in detail.
    /// </summary>
    /// <param name="code">The code of the organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization in detail.</returns>
    [HttpGet("{code}")]
    public async Task<Results<Ok<OrganizationDetailsDto>, ProblemHttpResult>> GetOrganizationAsync(
        string code,
        IRequestHandler<GetOrganizationQuery, Result<OrganizationDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetOrganizationQuery(code), cancellationToken)).ToOk();

    /// <summary>
    /// Suspends an organization.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/suspend")]
    public async Task<Results<NoContent, ProblemHttpResult>> SuspendOrganizationAsync(
        Guid id,
        IRequestHandler<SuspendOrganizationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SuspendOrganizationCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Resumes an organization.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/resume")]
    public async Task<Results<NoContent, ProblemHttpResult>> ResumeOrganizationAsync(
        Guid id,
        IRequestHandler<ResumeOrganizationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResumeOrganizationCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Rotates the passwords of an organization's database.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/rotate-passwords")]
    public async Task<Results<NoContent, ProblemHttpResult>> RotateOrganizationPasswordsAsync(
        Guid id,
        IRequestHandler<RotateOrganizationPasswordsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RotateOrganizationPasswordsCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Cancels the deletion of an organization that is not carried out yet.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/cancel-deletion")]
    public async Task<Results<NoContent, ProblemHttpResult>> CancelOrganizationDeletionAsync(
        Guid id,
        IRequestHandler<CancelOrganizationDeletionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CancelOrganizationDeletionCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a suspended organization after the days of grace, or at once.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="confirmation">The organization's code typed again.</param>
    /// <param name="atOnce">Whether to delete it now.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteOrganizationAsync(
        Guid id,
        string? confirmation,
        bool? atOnce,
        IRequestHandler<DeleteOrganizationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteOrganizationCommand(id, confirmation, atOnce == true), cancellationToken)).ToNoContent();
}
