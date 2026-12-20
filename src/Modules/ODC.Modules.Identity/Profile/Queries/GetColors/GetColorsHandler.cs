using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.GetColors;

/// <summary>
/// Reads the colours of the interface the current user chose.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class GetColorsHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<GetColorsQuery, Result<InterfaceColorsDto>>
{
    /// <inheritdoc />
    public async Task<Result<InterfaceColorsDto>> HandleAsync(GetColorsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var palettes = await db.UserPalettes.AsNoTracking().Where(p => p.UserId == me).ToListAsync(cancellationToken);
        return new InterfaceColorsDto(Of(palettes, ColorTheme.Light), Of(palettes, ColorTheme.Dark));
    }

    /// <summary>
    /// The palette of a theme for the client.
    /// </summary>
    /// <param name="palettes">The palettes of the account.</param>
    /// <param name="theme">The theme.</param>
    /// <returns>The palette, or <see langword="null"/> for the cabinet's own colours.</returns>
    private static PaletteDto? Of(List<UserPalette> palettes, ColorTheme theme)
        => palettes.Find(p => p.Theme == theme) is { } palette
            ? new PaletteDto(palette.Accent, palette.Background, palette.Surface, palette.TextColor)
            : null;
}
