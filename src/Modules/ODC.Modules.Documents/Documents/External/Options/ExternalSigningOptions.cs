using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.External.Options;

/// <summary>
/// The signing by people without an account (section <c>Documents:External</c>). Off until the operator turns it on: its
/// letters invite strangers to a site, so the sender's domain must be protected from forgery first.
/// </summary>
public sealed class ExternalSigningOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:External";

    /// <summary>
    /// Gets or sets a value indicating whether authors may invite people without an account.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the operator checked SPF, DKIM and DMARC of the sender's domain (the command
    /// <c>email domain</c>). Outside Development the signing is not turned on without it.
    /// </summary>
    public bool SenderDomainVerified { get; set; }

    /// <summary>
    /// Gets or sets how many days an invitation lasts.
    /// </summary>
    [Range(1, 60)]
    public int InvitationDays { get; set; } = 14;

    /// <summary>
    /// Gets or sets how many days after signing a person may come back for the signed document, showing their key again.
    /// </summary>
    [Range(0, 365)]
    public int AccessAfterDecisionDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many letters with invitations one organization sends a day.
    /// </summary>
    [Range(1, 100_000)]
    public int InvitationsPerOrganizationPerDay { get; set; } = 500;

    /// <summary>
    /// Gets or sets how often the server ends the invitations that ran out of time.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:10", "06:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets whether a person with a certificate issued in the EU may be invited.
    /// </summary>
    public EuropeanSignersOptions European { get; set; } = new();
}
