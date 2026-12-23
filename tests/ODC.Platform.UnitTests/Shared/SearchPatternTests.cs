using ODC.Platform.Shared.Text;

namespace ODC.Platform.UnitTests.Shared;

public sealed class SearchPatternTests
{
    [Theory]
    [InlineData("наказ", "%наказ%")]
    [InlineData("50%", "%50\\%%")] // a percent sign is a character typed, not "anything"
    [InlineData("ОД_1", "%ОД\\_1%")]
    [InlineData("C:\\temp", "%C:\\\\temp%")]
    public void The_term_is_matched_literally(string term, string pattern)
        => Assert.Equal(pattern, SearchPattern.Containing(term));

    [Fact]
    public void The_words_of_a_search_are_split_by_any_white_space_and_limited()
    {
        Assert.Equal(["Бондар", "Богдан"], SearchPattern.WordsOf("  Бондар \u00A0\tБогдан "));
        Assert.Empty(SearchPattern.WordsOf("  "));
        Assert.Equal(SearchPattern.MaxWords, SearchPattern.WordsOf(string.Join(' ', Enumerable.Repeat("а", 50))).Count);
    }
}
