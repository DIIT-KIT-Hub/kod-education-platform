using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Checks the DNS records by which the mail servers of the recipients tell a letter of the cabinet from a forged one:
/// SPF (RFC 7208), DMARC (RFC 7489) and, with <see cref="EmailOptions.DkimSelector"/>, the key of DKIM (RFC 6376). It reads
/// what is published; whether the mail server really signs shows only a letter it sent.
/// </summary>
/// <param name="options">The settings of the letters.</param>
/// <param name="records">Reads the records.</param>
public sealed class SenderDomain(IOptions<EmailOptions> options, IDomainRecords records)
{
    /// <summary>
    /// The domain the letters come from.
    /// </summary>
    /// <returns>The domain, or <see langword="null"/> without a sender's address.</returns>
    public string? Find()
    {
        var address = options.Value.FromAddress?.Trim();
        var at = address?.LastIndexOf('@') ?? -1;
        return at < 0 || at == address!.Length - 1 ? null : address[(at + 1)..].TrimEnd('.').ToLowerInvariant();
    }

    /// <summary>
    /// Checks the records of a domain.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was found.</returns>
    /// <exception cref="IOException">No name server answered.</exception>
    public async Task<SenderDomainReport> CheckAsync(string domain, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(domain);
        List<string> findings = [];
        var spf = DescribeSpf(await records.ReadTextAsync(domain, cancellationToken), findings);
        var dmarc = await CheckDmarcAsync(domain, findings, cancellationToken);
        var dkim = await CheckDkimAsync(domain, findings, cancellationToken);
        return new SenderDomainReport(domain, spf && dmarc && dkim, findings);
    }

    /// <summary>
    /// Judges the SPF record.
    /// </summary>
    /// <param name="texts">The records of the domain.</param>
    /// <param name="findings">Takes what was found.</param>
    /// <returns><see langword="true"/> for one valid record that does not let everybody send.</returns>
    private static bool DescribeSpf(IReadOnlyList<string> texts, List<string> findings)
    {
        var found = texts.Where(static t => t.Equals("v=spf1", StringComparison.OrdinalIgnoreCase) || t.StartsWith("v=spf1 ", StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count != 1)
        {
            findings.Add(found.Count == 0
                ? "SPF: missing. Publish a TXT record of the domain naming the servers that send its mail, for example \"v=spf1 include:… -all\"."
                : $"SPF: {found.Count} records, which counts as none (RFC 7208 §4.5). Leave one.");
            return false;
        }

        var terms = found[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Any(static t => t.ToLowerInvariant() is "all" or "+all"))
        {
            findings.Add($"SPF: \"{found[0]}\" lets every server send in the name of the domain. End it with \"-all\" or \"~all\".");
            return false;
        }

        var ends = terms.Any(static t => t.ToLowerInvariant() is "-all" or "~all" || t.StartsWith("redirect=", StringComparison.OrdinalIgnoreCase));
        findings.Add(ends ? $"SPF: \"{found[0]}\"." : $"SPF: \"{found[0]}\" is weak: it says nothing of other servers. End it with \"-all\" or \"~all\".");
        return true;
    }

    /// <summary>
    /// The value of a tag of a DMARC or DKIM record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="name">The tag.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? TagOf(string record, string name)
        => record.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(static tag => tag.Split('=', 2, StringSplitOptions.TrimEntries))
            .FirstOrDefault(tag => tag.Length == 2 && tag[0].Equals(name, StringComparison.OrdinalIgnoreCase))?[1];

    /// <summary>
    /// Judges a DMARC record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="name">Whose it is.</param>
    /// <param name="own">Whether it is the domain's own (else <c>sp</c> decides before <c>p</c>).</param>
    /// <param name="findings">Takes what was found.</param>
    /// <returns><see langword="true"/> for a policy the mail servers understand.</returns>
    private static bool DescribeDmarc(string record, string name, bool own, List<string> findings)
    {
        var policy = ((own ? null : TagOf(record, "sp")) ?? TagOf(record, "p"))?.ToLowerInvariant();
        switch (policy)
        {
            case "reject" or "quarantine":
                findings.Add($"DMARC: \"{record}\" at _dmarc.{name}.");
                return true;
            case "none":
                findings.Add($"DMARC: \"{record}\" at _dmarc.{name} is weak: p=none only reports, forged letters are still delivered. Raise it to quarantine, then to reject.");
                return true;
            default:
                findings.Add($"DMARC: \"{record}\" at _dmarc.{name} names no valid policy (p=reject, quarantine or none).");
                return false;
        }
    }

    /// <summary>
    /// Finds the DMARC record of the domain, or of the nearest domain above it, whose policy then holds for it.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <param name="findings">Takes what was found.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when there is a policy, a weak one too.</returns>
    private async Task<bool> CheckDmarcAsync(string domain, List<string> findings, CancellationToken cancellationToken)
    {
        for (var name = domain; name.Contains('.', StringComparison.Ordinal); name = name[(name.IndexOf('.', StringComparison.Ordinal) + 1)..])
        {
            var texts = await records.ReadTextAsync($"_dmarc.{name}", cancellationToken);
            var found = texts.Where(static t => t.TrimStart().StartsWith("v=DMARC1", StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count > 1)
            {
                findings.Add($"DMARC: {found.Count} records at _dmarc.{name}, which counts as none. Leave one.");
                return false;
            }

            if (found.Count == 1)
            {
                return DescribeDmarc(found[0], name, name == domain, findings);
            }
        }

        findings.Add($"DMARC: missing. Publish a TXT record at _dmarc.{domain}, for example \"v=DMARC1; p=quarantine; rua=mailto:…\"; begin with p=none and read the reports, then raise it.");
        return false;
    }

    /// <summary>
    /// Checks the key of DKIM when its selector is known.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <param name="findings">Takes what was found.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> only when the named selector has no key.</returns>
    private async Task<bool> CheckDkimAsync(string domain, List<string> findings, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.DkimSelector))
        {
            findings.Add("DKIM: not checked. Set Email:DkimSelector to the selector your mail server signs with.");
            return true;
        }

        var name = $"{options.Value.DkimSelector}._domainkey.{domain}";
        var texts = await records.ReadTextAsync(name, cancellationToken);
        var hasKey = texts.Any(static t => !string.IsNullOrEmpty(TagOf(t, "p")));
        findings.Add(hasKey ? $"DKIM: a key at {name}." : $"DKIM: no key at {name}. Publish the record your mail server shows for this selector.");
        return hasKey;
    }
}
