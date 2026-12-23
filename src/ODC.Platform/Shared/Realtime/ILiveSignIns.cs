namespace ODC.Platform.Shared.Realtime;

/// <summary>
/// Closes the live connections of sign-ins that ended on this server (review PIPE-04): a connection is authenticated once,
/// when it opens, so without this it would go on receiving until its access token expires. The host answers it with the
/// connections of its hub; those of the other servers find out by themselves within seconds. Closing never fails or delays
/// the change that ended the sign-in.
/// </summary>
public interface ILiveSignIns
{
    /// <summary>
    /// Closes the connections of one sign-in: it was signed out, revoked or replaced.
    /// </summary>
    /// <param name="signInId">The sign-in (the refresh token family, the <c>sid</c> of its access tokens).</param>
    void Close(Guid signInId);

    /// <summary>
    /// Closes the connections of an account whose sign-ins ended together: its security stamp changed.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="exceptSignInId">The sign-in that goes on (the person's own change), or <see langword="null"/>.</param>
    void CloseAll(Guid userId, Guid? exceptSignInId);
}
