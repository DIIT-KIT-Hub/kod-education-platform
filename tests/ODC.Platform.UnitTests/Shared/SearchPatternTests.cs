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
}
