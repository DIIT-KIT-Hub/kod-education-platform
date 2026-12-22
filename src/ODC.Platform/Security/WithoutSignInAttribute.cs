namespace ODC.Platform.Security;

/// <summary>
/// Marks an endpoint that answers everybody alike and never asks who the person is: the client's page, the static files, the
/// health words. The cookies of such a request are not read, so it costs no query and renews no token (audit RATE-03: a made
/// up refresh token sent to any address outside the API reached the master database, without a limit).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class WithoutSignInAttribute : Attribute;
