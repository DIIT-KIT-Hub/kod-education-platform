using System.Diagnostics;
using OpenTelemetry;

namespace ODC.Web.Telemetry;

/// <summary>
/// Takes the text of a database statement that carries a secret out of its span before anything exports it: the roles of
/// the organizations and the master's application role get their passwords by <c>CREATE ROLE</c> / <c>ALTER ROLE …
/// PASSWORD</c> statements (<c>OrganizationDatabaseAdmin</c>), and Npgsql records the text of every command. Every other
/// secret is a parameter, whose value Npgsql never records; a statement about the tables and columns that keep secrets
/// loses its text all the same (review R4-C05), so a value written into one by mistake reaches nobody. The span
/// stays, named by its operation, so the timing is still seen. Runs when the span starts (the statement is a tag of the
/// start) and again when it ends, before the batch of the exporter takes it.
/// </summary>
internal sealed class SecretStatementRedactor : BaseProcessor<Activity>
{
    /// <summary>
    /// Marks a span whose statement was taken out.
    /// </summary>
    private const string RedactedTag = "odc.db.statement_redacted";

    /// <summary>
    /// The tags that may hold the text of a statement: the current semantic conventions and the earlier ones.
    /// </summary>
    private static readonly string[] StatementTags = ["db.query.text", "db.statement"];

    /// <summary>
    /// What a statement holding a secret, or about the places that keep one, contains: the passwords (<c>password_hash</c>
    /// and the roles' too), the stamps, the tokens of the accounts (the authenticator's key, the recovery codes), the
    /// sign-ins, the codes of the activation, the queued e-mails that carry codes, and the keys.
    /// </summary>
    private static readonly string[] SecretMarks =
    [
        "PASSWORD",
        "SCRAM-SHA-256$",
        "pgp_sym",
        "security_stamp",
        "user_tokens",
        "refresh_token_families",
        "activation_challenges",
        "two_factor_redemptions",
        "email_outbox",
        "platform_secrets",
        "data_protection_keys",
        "file_key",
        "protected_",
    ];

    /// <inheritdoc />
    public override void OnStart(Activity data) => Redact(data);

    /// <inheritdoc />
    public override void OnEnd(Activity data) => Redact(data);

    /// <summary>
    /// Whether a statement carries a secret.
    /// </summary>
    /// <param name="statement">The text of the statement.</param>
    /// <returns>The result.</returns>
    internal static bool HoldsSecret(string statement)
        => SecretMarks.Any(mark => statement.Contains(mark, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Removes the text of a statement that carries a secret.
    /// </summary>
    /// <param name="activity">The span.</param>
    private static void Redact(Activity? activity)
    {
        if (activity is null)
        {
            return;
        }

        foreach (var tag in StatementTags)
        {
            if (activity.GetTagItem(tag) is string statement && HoldsSecret(statement))
            {
                activity.SetTag(tag, null);
                activity.SetTag(RedactedTag, true);
                activity.DisplayName = "secret statement";
            }
        }

        // The server's message about such a statement may quote it.
        if (activity.StatusDescription is not null && activity.GetTagItem(RedactedTag) is not null)
        {
            activity.SetStatus(activity.Status);
        }
    }
}
