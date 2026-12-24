using ODC.Web.Logging;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The code of a printed copy stays out of what the server writes down.
/// </summary>
public sealed class SecretPathsTests
{
    [Theory]
    [InlineData("/api/v1/verification/ORG-0123-4567", "/api/v1/verification/***")]
    [InlineData("/API/V1/Verification/ORG-0123-4567", "/API/V1/Verification/***")]
    [InlineData("/o/ORG/api/v1/verification/ORG-0123/more", "/o/ORG/api/v1/verification/***")]
    [InlineData("/verify/ORG-0123-4567", "/verify/***")]
    [InlineData("https://odc.test/verify/ORG-0123?x=1", "https://odc.test/verify/***")]
    public void What_follows_the_address_of_a_verification_is_hidden(string path, string expected)
        => Assert.Equal(expected, SecretPaths.Hide(path));

    [Theory]
    [InlineData("")]
    [InlineData("/verify")]
    [InlineData("/signing/verify")]
    [InlineData("/api/v1/documents/42/verification")]
    [InlineData("/api/v1/documents/42/verification-code/qr")]
    public void Any_other_path_stays(string path)
        => Assert.Equal(path, SecretPaths.Hide(path));
}
