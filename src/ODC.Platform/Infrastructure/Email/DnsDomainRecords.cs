using DnsClient;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Reads the records from the name servers of this machine, which is how the operator sees them after a change.
/// </summary>
internal sealed class DnsDomainRecords : IDomainRecords
{
    /// <summary>
    /// How long one name server is waited for.
    /// </summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Asks the name servers.
    /// </summary>
    private readonly LookupClient _client = new(new LookupClientOptions { Timeout = Timeout, Retries = 2, UseCache = false });

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ReadTextAsync(string name, CancellationToken cancellationToken)
    {
        IDnsQueryResponse answer;
        try
        {
            answer = await _client.QueryAsync(name, QueryType.TXT, cancellationToken: cancellationToken);
        }
        catch (DnsResponseException exception)
        {
            throw new IOException($"The name servers did not answer about {name}: {exception.DnsError}", exception);
        }

        if (answer.HasError && answer.Header.ResponseCode != DnsHeaderResponseCode.NotExistentDomain)
        {
            throw new IOException($"The name servers did not answer about {name}: {answer.ErrorMessage}");
        }

        // A long record comes in pieces of 255 bytes that belong together (RFC 7208 §3.3).
        return [.. answer.Answers.TxtRecords().Select(static r => string.Concat(r.Text))];
    }
}
