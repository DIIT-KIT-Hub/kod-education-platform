using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Web.Hosting;
using StackExchange.Redis;

namespace ODC.Web.Realtime;

/// <summary>
/// The check of the backplane's settings at the start: a connection string that can be read, a plain channel prefix, and
/// outside Development TLS to a Redis on another machine — the live messages carry the texts of the chats, and the
/// connection its password (like <c>DatabaseTransport</c> for PostgreSQL). Several processes need one in every environment:
/// without it what one of them sends — a worker everything it does — never reaches the people connected to another. A
/// refusal never repeats the connection string.
/// </summary>
/// <param name="environment">The host environment.</param>
/// <param name="organizations">The number of processes.</param>
internal sealed class RealtimeSettings(IHostEnvironment environment, IOptions<OrganizationOptions> organizations) : IValidateOptions<RealtimeOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, RealtimeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Redis.ConnectionString))
        {
            var processes = organizations.Value.ProcessCount();
            return processes == 1
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail($"{RealtimeOptions.RedisConnectionStringKey} is not set while the cabinet has {processes} processes (Organizations:Processes, else Organizations:Servers): chat messages and notifications would reach only the people connected to the process that sends them. Give every process the same Redis.");
        }

        if (!IsPlainPrefix(options.Redis.ChannelPrefix))
        {
            return ValidateOptionsResult.Fail($"Realtime:Redis:ChannelPrefix must be 1 to {RedisBackplaneOptions.ChannelPrefixMaxLength} Latin letters, digits, dots, colons, hyphens or underscores.");
        }

        ConfigurationOptions redis;
        try
        {
            redis = ConfigurationOptions.Parse(options.Redis.ConnectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            return ValidateOptionsResult.Fail($"{RealtimeOptions.RedisConnectionStringKey} cannot be read ({exception.GetType().Name}); expected: host:port,ssl=true,password=….");
        }

        if (redis.EndPoints.Count == 0)
        {
            return ValidateOptionsResult.Fail($"{RealtimeOptions.RedisConnectionStringKey} names no server.");
        }

        if (!string.IsNullOrWhiteSpace(options.Redis.CertificateAuthorityPath))
        {
            if (!redis.Ssl)
            {
                return ValidateOptionsResult.Fail("Realtime:Redis:CertificateAuthorityPath is set while the connection string has no ssl=true: without TLS no certificate is checked.");
            }

            if (!File.Exists(options.Redis.CertificateAuthorityPath))
            {
                return ValidateOptionsResult.Fail("Realtime:Redis:CertificateAuthorityPath names a file that does not exist.");
            }
        }

        return environment.IsDevelopment() || redis.Ssl || redis.EndPoints.All(IsLocal)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{RealtimeOptions.RedisConnectionStringKey} names Redis on another machine without TLS: the messages of the chats and the password would travel in the clear. Add ssl=true.");
    }

    /// <summary>
    /// Whether an endpoint is on this machine.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The result.</returns>
    private static bool IsLocal(EndPoint endpoint) => endpoint switch
    {
        DnsEndPoint dns => SettingsValidation.IsLocal(dns.Host),
        IPEndPoint ip => IPAddress.IsLoopback(ip.Address),
        UnixDomainSocketEndPoint => true,
        _ => false,
    };

    /// <summary>
    /// Whether a prefix is a plain name: Redis reads <c>*</c>, <c>?</c> and brackets as patterns.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns>The result.</returns>
    private static bool IsPlainPrefix(string? prefix)
        => prefix is { Length: > 0 and <= RedisBackplaneOptions.ChannelPrefixMaxLength }
            && prefix.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or ':' or '-' or '_');
}
