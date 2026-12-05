using Microsoft.AspNetCore.Authentication;

namespace ODC.Platform.Infrastructure.Identity.Authentication;

/// <summary>
/// Options of the <see cref="JwtAuthenticationHandler"/> (the token settings come from <c>Authentication:Jwt</c>).
/// </summary>
public sealed class JwtAuthenticationOptions : AuthenticationSchemeOptions
{
}
