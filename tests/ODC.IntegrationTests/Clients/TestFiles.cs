using System.IO.Compression;
using System.Net.Http.Headers;
using NetVips;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// Files the tests upload.
/// </summary>
public static class TestFiles
{
    /// <summary>
    /// A square grey PNG large enough for a profile photo.
    /// </summary>
    /// <returns>The bytes.</returns>
    public static byte[] Png()
    {
        using var black = Image.Black(320, 320);
        using var grey = black + 128;
        using var image = grey.Cast(Enums.BandFormat.Uchar);
        return image.WriteToBuffer(".png");
    }

    /// <summary>
    /// A file part of a multipart form.
    /// </summary>
    /// <param name="bytes">The content.</param>
    /// <param name="mediaType">The media type.</param>
    /// <returns>The part.</returns>
    public static ByteArrayContent Part(byte[] bytes, string mediaType)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return content;
    }

    /// <summary>
    /// A Word file with one paragraph.
    /// </summary>
    /// <param name="text">The text of the paragraph (plain, without XML's own characters).</param>
    /// <returns>The file.</returns>
    public static byte[] Docx(string text)
    {
        const string Word = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, xml) in ((string, string)[])
                [
                    ("[Content_Types].xml", $"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/word/document.xml\" ContentType=\"{Word}\"/></Types>"),
                    ("word/document.xml", $"<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>"),
                ])
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(xml);
            }
        }

        return buffer.ToArray();
    }
}
