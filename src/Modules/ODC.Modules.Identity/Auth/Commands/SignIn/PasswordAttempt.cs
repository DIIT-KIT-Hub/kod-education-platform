using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Commands.SignIn;

/// <summary>
/// A counted attempt to sign in. No record: its text would hold the password.
/// </summary>
/// <param name="request">The request.</param>
/// <param name="user">The account of the address, or <see langword="null"/>.</param>
/// <param name="normalized">The normalized typed address.</param>
/// <param name="reservation">The guard's reservation.</param>
internal sealed class PasswordAttempt(SignInCommand request, User? user, string normalized, SignInGuardReservation reservation)
{
    /// <summary>
    /// Gets the typed address.
    /// </summary>
    public string Address { get; } = request.Email?.Trim() ?? string.Empty;

    /// <summary>
    /// Gets the typed password.
    /// </summary>
    public string Password { get; } = request.Password ?? string.Empty;

    /// <summary>
    /// Gets a value indicating whether the session is to outlive the browser.
    /// </summary>
    public bool RememberMe { get; } = request.RememberMe;

    /// <summary>
    /// Gets the account of the address, or <see langword="null"/>.
    /// </summary>
    public User? User { get; } = user;

    /// <summary>
    /// Gets the normalized typed address.
    /// </summary>
    public string Normalized { get; } = normalized;

    /// <summary>
    /// Gets the guard's reservation.
    /// </summary>
    public SignInGuardReservation Reservation { get; } = reservation;
}
