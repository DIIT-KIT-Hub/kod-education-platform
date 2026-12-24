using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.UnitTests.ApiKeys;

/// <summary>
/// The text of a key: how it is made and what is read as one.
/// </summary>
public sealed class ApiKeyTokenTests
{
    [Fact]
    public void A_token_reads_back_as_its_identifier_and_hash_and_never_repeats()
    {
        var id = Guid.NewGuid();
        var (token, hash) = ApiKeyToken.Create(id);
        var (another, _) = ApiKeyToken.Create(id);

        var read = ApiKeyToken.Read(token);

        Assert.StartsWith(ApiKeyDefaults.TokenPrefix, token, StringComparison.Ordinal);
        Assert.NotEqual(token, another);
        Assert.NotNull(read);
        Assert.Equal(id, read.Value.Id);
        Assert.Equal(hash, read.Value.SecretHash);
        Assert.StartsWith(ApiKeyToken.ShowBeginning(id), token, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("odc_pat_")]
    [InlineData("eyJhbGciOiJFUzI1NiJ9.e30.x")]
    public void Any_other_text_is_no_token(string? text) => Assert.Null(ApiKeyToken.Read(text));

    [Fact]
    public void A_token_cut_or_with_a_foreign_character_is_no_token()
    {
        var (token, _) = ApiKeyToken.Create(Guid.NewGuid());

        Assert.Null(ApiKeyToken.Read(token[..^1]));
        Assert.Null(ApiKeyToken.Read(token + "A"));
        Assert.Null(ApiKeyToken.Read(token[..^1] + "="));
    }
}
