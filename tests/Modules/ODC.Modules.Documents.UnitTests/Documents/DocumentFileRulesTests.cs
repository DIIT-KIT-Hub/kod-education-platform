using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The allow-list of document files: their content types, the refused types and the content every type must have.
/// </summary>
public sealed class DocumentFileRulesTests
{
    /// <summary>
    /// Gets every extension a document accepts.
    /// </summary>
    public static TheoryData<string> AcceptedExtensions => [.. DocumentFileRules.DocumentTypes.Keys];

    [Theory]
    [InlineData("order.pdf", "application/pdf")]
    [InlineData("ORDER.PDF", "application/pdf")]
    [InlineData("акт приймання.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("scan.jpeg", "image/jpeg")]
    [InlineData("archive.zip", "application/zip")]
    public void Document_files_of_the_allowed_types_get_their_content_type(string name, string type)
    {
        Assert.Equal(type, DocumentFileRules.ResolveDocumentType(name));
    }

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("page.html")]
    [InlineData("image.svg")]
    [InlineData("script.js")]
    [InlineData("order.pdf.exe")]
    [InlineData("pdf")]
    [InlineData("order.")]
    [InlineData("")]
    [InlineData("photo.webp")]
    public void Other_document_files_are_refused(string name)
    {
        Assert.Null(DocumentFileRules.ResolveDocumentType(name));
    }

    [Theory]
    [MemberData(nameof(AcceptedExtensions))]
    public void Every_accepted_extension_has_a_content_signature_that_a_renamed_executable_fails(string extension)
    {
        Assert.True(FileSignatures.IsKnown(extension));
        Assert.False(FileSignatures.Matches("file" + extension, "MZ\u0090\0"u8));
    }
}
