using ODC.Platform.Shared.Text;

namespace ODC.Platform.UnitTests.Infrastructure.Text;

/// <summary>
/// One form of Unicode for any text a person may give (review R10-E08).
/// </summary>
public sealed class UnicodeTextTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("\u0438\u0306", "\u0439")]
    [InlineData("а\uFFFEб", "а\uFFFDб")]
    [InlineData("а\uFDD0б", "а\uFFFDб")]
    [InlineData("\uD83F\uDFFF", "\uFFFD")]
    [InlineData("\uD83D\uDE00 \u0438\u0306", "\uD83D\uDE00 \u0439")]
    public void Any_text_is_composed_and_what_is_no_character_is_replaced(string text, string expected)
        => Assert.Equal(expected, UnicodeText.ToComposed(text));

    [Fact]
    public void Half_a_character_is_replaced()
    {
        // Not data of the theory: an attribute keeps its texts in UTF-8, which has no form for half a character.
        const char First = '\uD83D';
        const char Second = '\uDE00';

        Assert.Equal("а\uFFFDб", UnicodeText.ToComposed($"а{First}б"));
        Assert.Equal("\uFFFD", UnicodeText.ToComposed($"{Second}"));
        Assert.Equal($"а{First}б", UnicodeText.WithoutNoncharacters($"а{First}\uFFFEб"));
    }

    [Theory]
    [InlineData("а\uFFFEб", "аб")]
    [InlineData("\uFDD0", "")]
    [InlineData("\uD83D\uDE00\uD83F\uDFFF", "\uD83D\uDE00")]
    [InlineData("а\uFFFDб", "а\uFFFDб")]
    public void What_is_no_character_is_not_drawn(string text, string expected)
        => Assert.Equal(expected, UnicodeText.WithoutNoncharacters(text));
}
