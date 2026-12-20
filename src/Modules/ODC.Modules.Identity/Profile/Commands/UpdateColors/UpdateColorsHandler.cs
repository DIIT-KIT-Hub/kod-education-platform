using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.UpdateColors;

/// <summary>
/// Replaces the colours of the interface the current user chose. The account's row is not touched, so this never meets a
/// sign-in or another change of the account.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class UpdateColorsHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<UpdateColorsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateColorsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var stored = await db.UserPalettes.Where(p => p.UserId == me).ToListAsync(cancellationToken);
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            Set(me, ColorTheme.Light, request.Colors.Light, stored);
            Set(me, ColorTheme.Dark, request.Colors.Dark, stored);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Writes, changes or removes the palette of a theme.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="colors">The colours, or <see langword="null"/> for the cabinet's own.</param>
    /// <param name="stored">The stored palettes of the account.</param>
    private void Set(Guid userId, ColorTheme theme, PaletteDto? colors, List<UserPalette> stored)
    {
        var palette = stored.Find(p => p.Theme == theme);
        if (colors is null)
        {
            if (palette is not null)
            {
                db.UserPalettes.Remove(palette);
            }

            return;
        }

        var changed = palette ?? new UserPalette(userId, theme);
        changed.SetColors(colors.Accent, colors.Background, colors.Surface, colors.Text);
        if (palette is null)
        {
            db.UserPalettes.Add(changed);
        }
    }
}
