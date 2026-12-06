using ODC.Platform.Shared.Files;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The allow-lists of document and chat files: their content types, the refused types and the accept list.
/// </summary>
public sealed class FileRulesTests
{
    [Theory]
    [InlineData("order.pdf", "application/pdf")]
    [InlineData("ORDER.PDF", "application/pdf")]
    [InlineData("акт приймання.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("scan.jpeg", "image/jpeg")]
    [InlineData("archive.zip", "application/zip")]
    public void Document_files_of_the_allowed_types_get_their_content_type(string name, string type)
    {
        Assert.Equal(type, FileRules.ResolveDocumentType(name));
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
        Assert.Null(FileRules.ResolveDocumentType(name));
    }

    [Theory]
    [InlineData("voice.m4a", "audio/mp4")]
    [InlineData("signed.p7s", "application/pkcs7-signature")]
    [InlineData("container.ASICE", "application/vnd.etsi.asic-e+zip")]
    [InlineData("photo.heic", "image/heic")]
    public void Chat_files_of_the_allowed_types_get_their_content_type(string name, string type)
    {
        Assert.Equal(type, FileRules.ResolveChatFileType(name));
    }

    [Theory]
    [InlineData("run.bat")]
    [InlineData("tool.exe")]
    [InlineData("page.htm")]
    [InlineData("vector.svg")]
    [InlineData("macro.docm")]
    [InlineData("app.apk")]
    public void Executable_or_scriptable_chat_files_are_refused(string name)
    {
        Assert.Null(FileRules.ResolveChatFileType(name));
    }

    [Fact]
    public void Chat_photos_are_a_subset_of_the_chat_files_and_never_scriptable()
    {
        Assert.All(FileRules.ChatPhotoExtensions, static e => Assert.True(FileRules.ChatFileTypes.ContainsKey(e)));
        Assert.DoesNotContain(".svg", (IEnumerable<string>)FileRules.ChatPhotoExtensions);
        Assert.DoesNotContain(".gif", (IEnumerable<string>)FileRules.ChatPhotoExtensions);
    }

    [Fact]
    public void The_accept_list_of_documents_names_every_allowed_extension_in_order()
    {
        var accepted = FileRules.DocumentAccept.Split(',');

        Assert.Equal(FileRules.DocumentTypes.Keys.Order(StringComparer.Ordinal), accepted);
    }
}
