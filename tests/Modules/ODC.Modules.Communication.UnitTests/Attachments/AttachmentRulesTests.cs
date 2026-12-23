using ODC.Modules.Communication.Attachments.Services;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Communication.UnitTests.Attachments;

/// <summary>
/// The allow-list of the files of chat and request messages: their content types, the refused types, the photos and the
/// content every type must have.
/// </summary>
public sealed class AttachmentRulesTests
{
    /// <summary>
    /// Gets every extension a message accepts.
    /// </summary>
    public static TheoryData<string> AcceptedExtensions => [.. AttachmentRules.FileTypes.Keys];

    [Theory]
    [InlineData("voice.m4a", "audio/mp4")]
    [InlineData("signed.p7s", "application/pkcs7-signature")]
    [InlineData("container.ASICE", "application/vnd.etsi.asic-e+zip")]
    [InlineData("photo.heic", "image/heic")]
    public void Files_of_the_allowed_types_get_their_content_type(string name, string type)
    {
        Assert.Equal(type, AttachmentRules.ResolveFileType(name));
    }

    [Theory]
    [InlineData("run.bat")]
    [InlineData("tool.exe")]
    [InlineData("page.htm")]
    [InlineData("vector.svg")]
    [InlineData("macro.docm")]
    [InlineData("app.apk")]
    public void Executable_or_scriptable_files_are_refused(string name)
    {
        Assert.Null(AttachmentRules.ResolveFileType(name));
    }

    [Fact]
    public void Photos_are_a_subset_of_the_files_and_never_scriptable()
    {
        Assert.All(AttachmentRules.PhotoExtensions, static e => Assert.True(AttachmentRules.FileTypes.ContainsKey(e)));
        Assert.DoesNotContain(".svg", (IEnumerable<string>)AttachmentRules.PhotoExtensions);
        Assert.DoesNotContain(".gif", (IEnumerable<string>)AttachmentRules.PhotoExtensions);
    }

    [Theory]
    [MemberData(nameof(AcceptedExtensions))]
    public void Every_accepted_extension_has_a_content_signature_that_a_renamed_executable_fails(string extension)
    {
        Assert.True(FileSignatures.IsKnown(extension));
        Assert.False(FileSignatures.Matches("file" + extension, "MZ\u0090\0"u8));
    }
}
