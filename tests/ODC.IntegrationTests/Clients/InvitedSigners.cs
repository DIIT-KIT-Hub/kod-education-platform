using System.Globalization;
using System.Text.Json;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// Documents sent to people without an account.
/// </summary>
public static class InvitedSigners
{
    /// <summary>
    /// Sends a document to one invited person.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="title">The title.</param>
    /// <param name="text">The text of the file.</param>
    /// <param name="email">The address of the invited person.</param>
    /// <param name="taxNumber">Their taxpayer number.</param>
    /// <returns>The document.</returns>
    public static async Task<Guid> SubmitAsync(ApiClient author, string title, string text, string email, string taxNumber)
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
                ("Stages[0].Participants[0].Role", nameof(ParticipantRole.Sign)),
                ("Stages[0].Participants[0].InvitedName", "Партнер Павло"),
                ("Stages[0].Participants[0].InvitedEmail", email),
                ("Stages[0].Participants[0].InvitedTaxNumber", taxNumber),
                ("SignatureFormat", nameof(SignatureFormat.CAdES)),
                ("SignaturePackaging", nameof(SignaturePackaging.Detached)),
                ("SignatureLevel", "BES"),
                ("Submit", bool.TrueString.ToLower(CultureInfo.InvariantCulture)),
            ],
            UploadedFile.Text("file", "contract.txt", text));
        return (await ApiClient.ReadAsync<CreatedIdDto>(response)).Id;
    }

    /// <summary>
    /// The invitation the author sees on the card of a document with one participant.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="document">The document.</param>
    /// <returns>The invitation.</returns>
    public static async Task<JsonElement> InvitationAsync(ApiClient author, Guid document)
    {
        ArgumentNullException.ThrowIfNull(author);
        var card = await author.GetAsync<JsonElement>($"/api/v1/documents/{document}");
        return card.GetProperty("stages")[0].GetProperty("participants")[0].GetProperty("external").GetProperty("invitation");
    }
}
