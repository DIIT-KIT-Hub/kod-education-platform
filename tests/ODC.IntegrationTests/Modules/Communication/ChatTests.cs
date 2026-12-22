using System.Net;
using System.Net.Http.Headers;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Commands.OpenDirectChat;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Queries.GetChatMessages;

namespace ODC.IntegrationTests.Modules.Communication;

/// <summary>
/// Chats through the API: a one-to-one chat between people of two organizations (which the move to a database per
/// organization has to keep working) and its privacy.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ChatTests(OdcApplication app)
{
    [Fact]
    public async Task People_of_two_organizations_talk_in_one_private_chat()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundEmployee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        using var clerk = await app.Accounts.SignInAsync(Demo.Clerk);

        var chat = await engineer.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(fundEmployee.Context!.User!.Id));
        using var sent = await engineer.SendFormAsync(
            HttpMethod.Post,
            $"/api/v1/chats/{chat.Id}/messages",
            [("ClientId", Guid.NewGuid().ToString()), ("Body", "<p>Добрий день! Надсилаю договір.</p>")]);
        var message = await ApiClient.ReadAsync<ChatMessageDto>(sent);

        // The chat lives in the engineer's organization: the fund's employee takes part there as a guest.
        var again = await fundEmployee.PostAsync<ChatIdResponseDto>("/o/ORG/api/v1/chats/direct", new OpenDirectChatRequestDto(engineer.Context!.User!.Id));
        Assert.Equal(chat.Id, again.Id);
        var page = await fundEmployee.GetAsync<ChatMessagePageDto>($"/o/ORG/api/v1/chats/{chat.Id}/messages");
        Assert.Contains(page.Messages, m => m.Id == message.Id && m.Text.Contains("Надсилаю договір", StringComparison.Ordinal));

        using var foreign = await clerk.GetAsync($"/api/v1/chats/{chat.Id}/messages");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var intrusion = await clerk.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{chat.Id}/messages", [("ClientId", Guid.NewGuid().ToString()), ("Body", "<p>Привіт</p>")]);
        Assert.Equal(HttpStatusCode.NotFound, intrusion.StatusCode);
    }

    [Fact]
    public async Task A_resent_message_with_the_same_client_id_is_stored_once()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var deputy = await app.Accounts.SignInAsync(Demo.Deputy);
        var chat = await director.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(deputy.Context!.User!.Id));
        var clientId = Guid.NewGuid().ToString();

        using var first = await director.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{chat.Id}/messages", [("ClientId", clientId), ("Body", "<p>Нарада о 10:00</p>")]);
        using var second = await director.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{chat.Id}/messages", [("ClientId", clientId), ("Body", "<p>Нарада о 10:00</p>")]);

        var one = await ApiClient.ReadAsync<ChatMessageDto>(first);
        var two = await ApiClient.ReadAsync<ChatMessageDto>(second);
        Assert.Equal(one.Id, two.Id);
        var page = await deputy.GetAsync<ChatMessagePageDto>($"/api/v1/chats/{chat.Id}/messages");
        Assert.Single(page.Messages, m => m.ClientId == Guid.Parse(clientId));
    }

    [Fact]
    public async Task A_person_taken_out_of_a_group_loses_its_photos_though_the_browser_has_them()
    {
        // Audit OBJ-08: the photo stood in the browser's cache for a year, so leaving the chat took nothing away.
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var deputy = await app.Accounts.SignInAsync(Demo.Deputy);
        using var clerk = await app.Accounts.SignInAsync(Demo.Clerk);
        var group = await director.PostAsync<ChatIdResponseDto>("/api/v1/chats", new CreateGroupChatRequestDto("Фото з наради", [deputy.Context!.User!.Id, clerk.Context!.User!.Id]));
        using var sent = await director.SendFormAsync(
            HttpMethod.Post,
            $"/api/v1/chats/{group.Id}/messages",
            [("ClientId", Guid.NewGuid().ToString())],
            new UploadedFile("files", "photo.png", TestFiles.Png(), "image/png"));
        var photo = Assert.Single((await ApiClient.ReadAsync<ChatMessageDto>(sent)).Attachments);

        using var seen = await clerk.GetAsync(photo.Url);
        Assert.Equal(HttpStatusCode.OK, seen.StatusCode);
        Assert.True(seen.Headers.CacheControl is { Private: true, NoCache: true, MaxAge: null }, seen.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.NotModified, await AskAgainAsync(clerk, photo.Url, seen.Headers.ETag));

        using var removed = await director.DeleteAsync($"/api/v1/chats/{group.Id}/members/{clerk.Context.User.Id}");
        await ApiClient.ExpectAsync(removed, HttpStatusCode.NoContent, HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.NotFound, await AskAgainAsync(clerk, photo.Url, seen.Headers.ETag));
        Assert.Equal(HttpStatusCode.NotModified, await AskAgainAsync(deputy, photo.Url, seen.Headers.ETag));
    }

    /// <summary>
    /// Asks for a photo the browser already has.
    /// </summary>
    /// <param name="client">The person's browser.</param>
    /// <param name="address">The address.</param>
    /// <param name="tag">The entity tag of the photo it has.</param>
    /// <returns>The status of the answer.</returns>
    private static async Task<HttpStatusCode> AskAgainAsync(ApiClient client, string address, EntityTagHeaderValue? tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.IfNoneMatch.Add(tag!);
        using var response = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
