using Microsoft.Extensions.Options;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Options;

/// <summary>
/// Refuses to start with the stamping on and no address of an authority the cabinet could ever ask. Whether the host is
/// allowed is asked at every request, since the trust list changes.
/// </summary>
internal sealed class PreservationSettings : IValidateOptions<PreservationOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, PreservationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.Enabled || AddressOf(options) is not null
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{PreservationOptions.SectionName}:AuthorityUrl must be the http or https address of a time-stamping service by its DNS name.");
    }

    /// <summary>
    /// Reads the address of the authority.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The address, or <see langword="null"/> when there is no usable one.</returns>
    internal static Uri? AddressOf(PreservationOptions options)
        => Uri.TryCreate(options.AuthorityUrl, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            && address.UserInfo.Length == 0
            && address.HostNameType == UriHostNameType.Dns
            && address.IdnHost.Contains('.', StringComparison.Ordinal)
                ? address
                : null;
}
