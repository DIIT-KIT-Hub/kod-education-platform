namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// A decision needed every organization (whether a role or a unit type is still used anywhere) and one of them could
/// not answer: its database is down or behind. Answered as 503 problem details with the code
/// <c>organization_unavailable</c>, so nothing is decided on a partial answer.
/// </summary>
public sealed class OrganizationUnavailableException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationUnavailableException"/> class.
    /// </summary>
    public OrganizationUnavailableException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public OrganizationUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public OrganizationUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
