using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// Documents registered through the API for the tests that need one.
/// </summary>
public static class DocumentRegistry
{
    /// <summary>
    /// Registers a text document in the author's first unit and submits it to one signer, who signs it with a
    /// detached CAdES signature of level B-B.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="title">The title.</param>
    /// <param name="text">The file text.</param>
    /// <param name="signerId">The signer.</param>
    /// <returns>The document identifier.</returns>
    public static async Task<Guid> SubmitAsync(ApiClient author, string title, string text, Guid signerId)
    {
        ArgumentNullException.ThrowIfNull(author);
        var unit = (await author.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];
        using var response = await author.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [
                ("Title", title),
                ("TypeId", BuiltInDocumentTypes.Memo.ToString()),
                ("OrganizationUnitId", unit.Id.ToString()),
                ("Stages[0].Participants[0].UserId", signerId.ToString()),
                ("Stages[0].Participants[0].Role", nameof(ParticipantRole.Sign)),
                ("SignatureFormat", nameof(SignatureFormat.CAdES)),
                ("SignaturePackaging", nameof(SignaturePackaging.Detached)),
                ("SignatureLevel", "BES"),
                ("Submit", bool.TrueString.ToLower(CultureInfo.InvariantCulture)),
            ],
            UploadedFile.Text("file", "document.txt", text));
        return (await ApiClient.ReadAsync<CreatedIdDto>(response)).Id;
    }
}
