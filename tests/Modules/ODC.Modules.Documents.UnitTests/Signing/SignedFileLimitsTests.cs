using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// Every limit of a save of the file signing tool comes from one setting, the size of the files (review R3-T03,
/// R5-T05): the signature, the request Kestrel and the form reader take, and the saves one person has under way.
/// </summary>
public sealed class SignedFileLimitsTests
{
    [Fact]
    public void The_limits_of_one_request_follow_the_size_of_the_files()
    {
        var settings = new SignedFilesOptions();

        Assert.Equal(60L * 1024 * 1024, settings.MaxFiles());
        Assert.Equal(64L * 1024 * 1024, settings.MaxSignature());
        Assert.Equal(125L * 1024 * 1024, settings.MaxRequest());

        // One person keeps at most 250 MB (the owner's decision of 2026-12-19).
        Assert.Equal(250L * 1024 * 1024, settings.PersonQuota());

        settings.MaxFilesMegabytes = 10;
        Assert.Equal(14L * 1024 * 1024, settings.MaxSignature());
        Assert.Equal(25L * 1024 * 1024, settings.MaxRequest());
    }

    [Fact]
    public async Task The_endpoint_takes_requests_as_large_as_the_settings_allow_and_limits_saves_under_way()
    {
        await using var pipeline = new RealPipeline(new Dictionary<string, string?> { ["Signing:SignedFiles:MaxFilesMegabytes"] = "10" });

        var endpoint = pipeline.Endpoints().Single(static e =>
            e.RoutePattern.RawText!.Trim('/') == "api/v1/signing/files"
            && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);

        Assert.Equal(25L * 1024 * 1024, endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
        Assert.Equal(25L * 1024 * 1024, endpoint.Metadata.GetMetadata<IFormOptionsMetadata>()?.MultipartBodyLengthLimit);
        Assert.Equal(SigningRateLimitPolicies.SignedFiles, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task A_person_sends_one_signature_of_a_document_at_a_time()
    {
        // Audit RATE-02: refused by the rate limiter, before the upload is read.
        await using var pipeline = new RealPipeline();

        var endpoint = pipeline.Endpoints().Single(static e =>
            e.RoutePattern.RawText!.Contains("/documents/{", StringComparison.Ordinal)
            && e.RoutePattern.RawText.TrimEnd('/').EndsWith("/signatures", StringComparison.Ordinal)
            && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("POST") == true);

        Assert.Equal(DocumentRateLimitPolicies.DocumentSignatures, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task A_person_has_at_most_the_configured_saves_under_way_and_others_are_not_held_back()
    {
        var person = Request(Guid.NewGuid());
        var partition = PersonRateLimits.AtOnce(person, SigningRateLimitPolicies.SignedFiles, 2);
        Assert.Equal(partition.PartitionKey, PersonRateLimits.AtOnce(Request(Guid.Parse(person.User.FindFirst("sub")!.Value)), SigningRateLimitPolicies.SignedFiles, 2).PartitionKey);
        Assert.NotEqual(partition.PartitionKey, PersonRateLimits.AtOnce(Request(Guid.NewGuid()), SigningRateLimitPolicies.SignedFiles, 2).PartitionKey);

        await using var limiter = partition.Factory(partition.PartitionKey);
        using var first = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
        using var second = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
        using var third = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);

        Assert.True(first.IsAcquired);
        Assert.True(second.IsAcquired);
        Assert.False(third.IsAcquired);
    }

    /// <summary>
    /// A request of a signed-in person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request(Guid person)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", person.ToString())], "Jwt")) };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        return context;
    }
}
