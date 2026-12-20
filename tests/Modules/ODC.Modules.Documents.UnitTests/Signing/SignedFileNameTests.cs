using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The name of a signature file: built from the document's name by the format, safe and within the stored length.
/// </summary>
public sealed class SignedFileNameTests
{
    [Theory]
    [InlineData("наказ.docx", SignatureFormat.CAdES, "наказ.docx.p7s")]
    [InlineData("наказ.docx", SignatureFormat.PAdES, "наказ.pdf")]
    [InlineData("наказ.docx", SignatureFormat.XAdES, "наказ.docx.xml")]
    [InlineData("наказ.docx", SignatureFormat.AsicS, "наказ.docx.asics")]
    [InlineData("наказ.docx", SignatureFormat.AsicE, "наказ.asice")]
    [InlineData("../../etc/наказ.pdf", SignatureFormat.CAdES, "наказ.pdf.p7s")]
    [InlineData("   ", SignatureFormat.CAdES, "document.p7s")]
    public void The_name_follows_the_format(string document, SignatureFormat format, string expected)
        => Assert.Equal(expected, SignedFileName.For(document, format));

    [Theory]
    [InlineData(SignatureFormat.CAdES, ".p7s")]
    [InlineData(SignatureFormat.AsicE, ".asice")]
    public void A_long_name_is_shortened_and_keeps_its_extension(SignatureFormat format, string extension)
    {
        var name = SignedFileName.For(new string('я', StoredFile.FileNameMaxLength) + ".docx", format);

        Assert.Equal(StoredFile.FileNameMaxLength, name.Length);
        Assert.EndsWith(extension, name, StringComparison.Ordinal);
    }
}
