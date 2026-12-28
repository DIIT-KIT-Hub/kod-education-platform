using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.CreateRole;

/// <summary>
/// Validates the code and the name and saves the role.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateRoleHandler(MasterDbContext db, IAuditLogger audit) : IRequestHandler<CreateRoleCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = request.Role;
        var code = data.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (code.Length == 0 || !code.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
        {
            return Error.Validation(Texts.T("Код ролі може містити лише малі латинські літери, цифри та «-»."));
        }

        if (await db.Roles.AnyAsync(r => r.Code == code, cancellationToken))
        {
            return RoleRules.CodeTaken(code);
        }

        if (await RoleRules.IsNameTakenAsync(db, data.Name, null, cancellationToken))
        {
            return RoleRules.NameTaken(data.Name);
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var role = new Role(code, data.Name, data.Description, isSystem: false);
            role.Update(data.Name, data.Description, data.IsLeadership!.Value);
            role.SetPermissions(data.Permissions);
            db.Roles.Add(role);
            audit.Add(AuditActions.RoleChanged, nameof(Role), role.Id.ToString(), $"Створено роль «{role.Name}»: {string.Join(", ", data.Permissions)}");
            if (await RoleRules.SaveAsync(db, role, cancellationToken) is { } taken)
            {
                return taken;
            }

            return role.Id;
        });
    }
}
