using ODC.SharedKernel.Domain;

namespace ODC.Platform.UnitTests.Shared;

/// <summary>
/// The checks of values the domain keeps: the name of a file a person sent.
/// </summary>
public sealed class GuardTests
{
    [Theory]
    [InlineData("rahunok\u202Efdp.docx", "rahunokfdp.docx")]
    [InlineData("\u2066zvit\u2069.pdf", "zvit.pdf")]
    [InlineData("a\u200Eb\u200Fc\u061Cd\u202Ae\u202Bf\u202Cg\u202Dh\u2067i\u2068j.txt", "abcdefghij.txt")]
    [InlineData("na\tka\u0000z\r\n.pdf", "nakaz.pdf")]
    [InlineData("  Наказ про відпустку.docx  ", "Наказ про відпустку.docx")]
    [InlineData("folder/inner/scan.png", "scan.png")]
    public void The_name_of_a_file_keeps_no_path_control_character_or_direction_mark(string sent, string kept)
    {
        // Security test S10-04: U+202E made a .docx read as a .pdf wherever the name was shown.
        Assert.Equal(kept, Guard.FileName(sent, 255));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u202E\u202C")]
    [InlineData("folder/")]
    public void A_name_with_nothing_to_show_is_refused(string? sent)
    {
        var refusal = Assert.Throws<DomainException>(() => Guard.FileName(sent, 255));

        Assert.Equal("Поле «Назва файлу» є обов'язковим.", refusal.Message);
    }

    [Fact]
    public void The_length_is_that_of_the_name_kept()
    {
        var name = new string('a', 251) + ".pdf";

        Assert.Equal(name, Guard.FileName("\u202E" + name, 255));
        Assert.Throws<DomainException>(() => Guard.FileName("b" + name, 255));
    }
}
