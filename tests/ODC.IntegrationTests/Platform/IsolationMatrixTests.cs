using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Chats.Commands.AddChatMembers;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Commands.EditChatMessage;
using ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;
using ODC.Modules.Communication.Chats.Commands.MarkChatRead;
using ODC.Modules.Communication.Chats.Commands.OpenDirectChat;
using ODC.Modules.Communication.Chats.Commands.RenameChat;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Media.Commands.UploadNewsImage;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Modules.Communication.Tickets.Commands.AssignTicket;
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;
using ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;
using ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;
using ODC.Modules.Documents.Appeals.Commands.AssignAppeal;
using ODC.Modules.Documents.Appeals.Commands.CloseAppeal;
using ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;
using ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;
using ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;
using ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;
using ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;
using ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.FileDocument;
using ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;
using ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;
using ODC.Modules.Documents.Deals.Commands.CreateDealRoom;
using ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomState;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;
using ODC.Modules.Documents.Documents.Annulment.Dtos;
using ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Comments.Dtos;
using ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;
using ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;
using ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;
using ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Commands.MoveDeadline;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;
using ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Dtos;
using ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.RegisterDocument;
using ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Queries.ExportJournal;
using ODC.Modules.Documents.Resolutions.Commands.CancelResolution;
using ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;
using ODC.Modules.Documents.Resolutions.Commands.ChangeControl;
using ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;
using ODC.Modules.Documents.Resolutions.Commands.ReportResolution;
using ODC.Modules.Documents.Resolutions.Commands.ReturnReport;
using ODC.Modules.Documents.Resolutions.Commands.SignResolution;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Dtos;
using ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;
using ODC.Modules.Documents.SignerGroups.Dtos;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Identity.Auth.Queries.GetAuthContext;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Dtos;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.People.Audit.Dtos;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Queries.ListUnits;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The isolation matrix: people of the first organization (an employee, an HR specialist, the director) send every
/// request the application has for an object of the fund — its document, a chat of two fund employees with a message, a
/// unit, a person, a notification, an image its uploader put in no article yet, a request to the support of a fund
/// employee, the fund itself — at their own addresses and at the fund's (<c>/o/FUND/…</c>, where they would be
/// guests). The matrix is built from the application's endpoints: every route with a parameter is tried with every method
/// it answers, a new route without a value for its parameters (or a body, when it takes one) fails the test, and so
/// does an exemption that names no route any more. Each request must get exactly the answer its person is due there
/// (review R7-Q02): the 403 of the endpoint's permission policy (code <c>permission_required</c>, before any data is
/// read) when the person lacks a permission it names in the organization the request lands in — read from that
/// address's own context —, and 404 otherwise, so the check of the object itself is what refuses. Nothing leaks
/// and nothing changes; a typing signal into the fund's chat reaches nobody. Identifiers in bodies are tried where they
/// exist (the first organization's own chats the director has no part in, the fund's objects at the fund's
/// address for a guest), a guest of the fund reaches only what admitted them, and a former member let in again through a
/// chat reaches none of the documents they wrote or signed as a member and is told of nothing they took part in then. A
/// filter by the fund's root lists nothing, a person of both organizations holds the permissions of each only there, and
/// a search finds nobody of the fund by a part of the address or the surname. Requests of two organizations through the
/// same pools never mix, and an organization's address without a sign-in opens nothing.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed partial class IsolationMatrixTests(OdcApplication app)
{
    /// <summary>
    /// The text of the fund's document (must never reach anyone of the first organization).
    /// </summary>
    private const string SecretDocument = "Конфіденційний кошторис фонду на зиму";

    /// <summary>
    /// The text of the fund's chat.
    /// </summary>
    private const string SecretMessage = "Пароль від складу фонду — у сейфі";

    /// <summary>
    /// A text of the first organization that only its own people who take part in it may see.
    /// </summary>
    private const string SecretOfTheFirst = "Список на скорочення першої організації";

    /// <summary>
    /// The refusal of a document's unit the author does not belong to (<c>CreateDocumentHandler</c>).
    /// </summary>
    private const string NotAuthorsUnit = "Оберіть підрозділ, до якого Ви належите.";

    /// <summary>
    /// The refusal of a parent unit that is not in the organization's database (<c>UnitTree.ValidateAsync</c>).
    /// </summary>
    private const string NoSuchParent = "Батьківський підрозділ не знайдено.";

    /// <summary>
    /// The refusal of a guest who begins a group chat (<c>CreateGroupChatHandler</c>, review TEN-N3).
    /// </summary>
    private const string NoGroupOfAGuest = "Гість організації не може створювати групові чати. Попросіть про це когось із її працівників.";

    /// <summary>
    /// The refusal of a person one may not chat with here (<c>ChatService.CheckPeopleAsync</c>).
    /// </summary>
    private const string NotToBeWritten = "Цій людині не можна написати: обліковий запис заблоковано або чати для неї вимкнено.";

    /// <summary>
    /// Why the news are left out of the matrix.
    /// </summary>
    private const string CabinetNews = "the news are the cabinet's own, the same for everyone in every organization (NewsTests)";

    /// <summary>
    /// The routes with parameters the matrix leaves out, with the reason: what they address is no organization's data.
    /// </summary>
    private static readonly Dictionary<string, string> NotOrganizationData = new(StringComparer.Ordinal)
    {
        ["/api/v1/roles/{id}"] = "the role catalog is shared by every organization (roles.manage, cabinet-wide)",
        ["/api/v1/unit-types/{id}"] = "the catalog of unit types is shared by every organization",
        ["/api/v1/document-packs/{id}"] = "the packs are the cabinet's own, the same for every organization; what is installed is read in the request's database (DocumentPackTests)",
        ["/api/v1/document-packs/{id}/installation"] = "the packs are the cabinet's own, and an installation writes only into the request's database (DocumentPackTests)",
        ["/api/v1/news/{slug}"] = CabinetNews,
        ["/api/v1/news/{id}"] = CabinetNews,
        ["/api/v1/news/{id}/cover"] = CabinetNews,
        ["/api/v1/news/{id}/views"] = CabinetNews,
        ["/api/v1/news/{articleId}/discussion"] = CabinetNews,
        ["/api/v1/news/{articleId}/comments"] = CabinetNews,
        ["/api/v1/news/{articleId}/comments/{commentId}"] = CabinetNews,
        ["/api/v1/news/{articleId}/comments/{commentId}/replies"] = CabinetNews,
        ["/api/v1/news/{articleId}/reactions/{kind}"] = CabinetNews,
        ["/api/v1/news/{articleId}/comments/{commentId}/reactions/{kind}"] = CabinetNews,
        ["/api/v1/profile/passkeys/{id}"] = "the person's own account, the same in every organization (PasskeyTests: nobody removes another's)",
        ["/api/v1/integrations/api-keys/{id}"] = "the person's own keys, the same in every organization (IntegrationTests: nobody revokes another's)",
        ["/api/v1/scim/v2/Users/{id}"] = "opened by the token of a connection alone, in its organization alone (ScimTests: another organization's address and people are unknown)",
        ["/api/v1/scim/v2/ResourceTypes/{name}"] = "the description of the protocol, the same for every organization",
        ["/api/v1/scim/v2/Schemas/{name}"] = "the description of the protocol, the same for every organization",
        ["/api/v1/profile/sign-in-links/{provider}"] = "the person's own account, the same in every organization (SsoTests: nobody detaches another's)",
        ["/api/v1/auth/sso/{id}/start"] = "a step of the sign-in before anybody is signed in: the providers belong to the platform",
        ["/api/v1/sign-in-providers/{id}"] = "the providers belong to the platform (administration.all alone: SsoTests)",
        ["/api/v1/profile/sessions/{id}"] = "the person's own sign-ins, the same in every organization (SessionTests: nobody ends another's)",
        ["/api/v1/maintenance/windows/{id}"] = "the maintenance is the whole cabinet's (administration.all alone: MaintenanceTests)",
        ["/api/v1/maintenance/windows/{id}/end"] = "the maintenance is the whole cabinet's (administration.all alone: MaintenanceTests)",
        ["/api/v1/verification/{code}"] = "public on purpose: the code itself opens the few facts of its document to anybody (DocumentVerificationTests)",
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task People_of_one_organization_neither_read_nor_change_the_work_of_another()
    {
        var fund = await FundWorkAsync();
        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        var attempts = Attempts(endpoints, fund, out var gaps);
        Assert.True(gaps.Count == 0, "The matrix has no value for these routes (add them to Value or Body, or to NotOrganizationData with the reason):" + Environment.NewLine + string.Join(Environment.NewLine, gaps));

        // An exemption names a route that still exists (a renamed route must not keep a stale pass).
        var routes = endpoints.OfType<RouteEndpoint>().Select(TemplateOf).ToHashSet(StringComparer.Ordinal);
        Assert.All(NotOrganizationData.Keys, route => Assert.True(routes.Contains(route), $"{route} is exempted from the matrix but is no route any more."));

        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var failures = new List<string>();

        foreach (var (who, client) in new[] { ("engineer", engineer), ("hr", hr), ("director", director) })
        {
            foreach (var prefix in new[] { string.Empty, "/o/FUND" })
            {
                var held = await PermissionsAtAsync(client, prefix);
                if (prefix.Length > 0)
                {
                    // At the fund's address a person of the first organization is at most a guest there.
                    Assert.True(held.IsSubsetOf(OrganizationPermissions.Participant.Union(OrganizationPermissions.PlatformWide)), $"{who} holds more than a guest at the fund's address: {string.Join(", ", held)}");
                }

                foreach (var attempt in attempts)
                {
                    using var response = await client.SendAsync(attempt.Method, prefix + attempt.Path, attempt.Body?.Invoke());
                    var text = await response.Content.ReadAsStringAsync(Token);
                    var expected = Mismatch(attempt, held, response.StatusCode, text);
                    if (expected is not null || Leaks(text))
                    {
                        failures.Add($"{who} {attempt.Method} {prefix}{attempt.Path} → {(int)response.StatusCode} {CodeOf(text)} (expected {expected ?? "no leak"})");
                    }
                }
            }

            // Their own lists know nothing of the fund's work either.
            Assert.DoesNotContain(fund.DocumentId.ToString(), await TextAsync(client, "/api/v1/documents?PageSize=100"), StringComparison.Ordinal);
            Assert.DoesNotContain(fund.ChatId.ToString(), await TextAsync(client, "/api/v1/chats"), StringComparison.Ordinal);
            Assert.DoesNotContain(fund.NotificationId.ToString(), await TextAsync(client, "/api/v1/notifications?PageSize=100"), StringComparison.Ordinal);

            // An auditor of the first organization reads its own trail, never the fund's.
            foreach (var path in new[] { "/api/v1/audit-entries?trail=FUND&PageSize=100", "/o/FUND/api/v1/audit-entries?PageSize=100", "/o/FUND/api/v1/audit-entries?trail=FUND&PageSize=100" })
            {
                using var response = await client.GetAsync(path);
                var text = await response.Content.ReadAsStringAsync(Token);
                if (Leaks(text) || text.Contains(fund.DocumentId.ToString(), StringComparison.Ordinal))
                {
                    failures.Add($"{who} GET {path} → {(int)response.StatusCode} shows the fund's trail");
                }
            }
        }

        Assert.True(failures.Count == 0, "Answered otherwise than the person is due (404, or the 403 of a permission policy they fail), or leaked:" + Environment.NewLine + string.Join(Environment.NewLine, failures));

        // Everything is as it was for the fund.
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        using var employee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        Assert.Contains(SecretDocument, await TextAsync(head, $"/api/v1/documents/{fund.DocumentId}"), StringComparison.Ordinal);
        Assert.Contains(SecretMessage, await TextAsync(head, $"/api/v1/chats/{fund.ChatId}/messages"), StringComparison.Ordinal);
        Assert.Contains("Відділ проєктів", await TextAsync(head, $"/api/v1/organization-units/{fund.UnitId}"), StringComparison.Ordinal);
        var unread = await employee.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?UnreadOnly=true&PageSize=100");
        Assert.Contains(unread.Items, n => n.Id == fund.NotificationId);
        Assert.Contains(SecretDocument, await TextAsync(employee, $"/api/v1/tickets/{fund.TicketId}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fund_s_identifiers_in_bodies_and_queries_change_nothing_and_show_nothing()
    {
        // Review R7-N02: the matrix above tries the fund's identifiers in the route; these are the requests that carry
        // one in the body or the query, sent by the director to the first organization's own objects.
        var fund = await FundWorkAsync();
        using var admin = await app.Accounts.AdminAsync();
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var deputy = await app.Accounts.SignInAsync(Demo.Deputy);
        var own = await director.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(deputy.Context!.User!.Id));

        // Somebody nobody let in anywhere: other tests make the fund's employee a guest of the first organization (review R7-F03).
        var outsider = await UserAdministration.CreateUserAsync(admin, $"outsider-{Guid.NewGuid():N}@odc.local", "FUND", SystemRoles.Employee, "FUND");
        var refused = new List<string>();

        // Review R7-Q02: each request must be refused for the identifier itself (404 where it is not there, or the 403 of
        // the endpoint's permission policy the director fails), never for another reason (a 400 for another field).
        async Task RefusedAsync(string what, string method, string route, Refusal handler, Func<Task<HttpResponseMessage>> send)
        {
            var due = await DueAsync(director, string.Empty, method, route, handler);
            using var response = await send();
            var text = await response.Content.ReadAsStringAsync(Token);
            if (!due.Matches(response.StatusCode, text) || Leaks(text))
            {
                refused.Add($"{what} → {(int)response.StatusCode} {CodeOf(text)} «{DetailOf(text)}» (expected {due})");
            }
        }

        // The fund's message forwarded into an own chat.
        await RefusedAsync("forward", "POST", "/api/v1/chats/{id}/forward", Refusal.NotFound, () => director.PostAsync($"/api/v1/chats/{own.Id}/forward", new ForwardChatMessagesRequestDto(fund.ChatId, [fund.MessageId])));

        // A document of a unit of the fund.
        await RefusedAsync("document", "POST", "/api/v1/documents", Refusal.Invalid(NotAuthorsUnit), () => director.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "Чужий підрозділ"), ("TypeId", BuiltInDocumentTypes.Memo.ToString()), ("OrganizationUnitId", fund.UnitId.ToString()), ("Submit", "false")],
            UploadedFile.Text("file", "document.txt", "Текст")));

        // The timeline of a deal room of the fund, and a document of the fund put into an own room.
        var ownRoom = await director.PostAsync<CreatedIdDto>("/api/v1/deal-rooms", new CreateDealRoomRequestDto("Власна угода"));
        await RefusedAsync("deal room export", "POST", "/api/v1/deal-room-exports", Refusal.NotFound, () => director.PostAsync("/api/v1/deal-room-exports", new DealRoomExportRequestDto(fund.DealRoomId, ReportFormat.Csv)));
        await RefusedAsync("deal room document", "POST", "/api/v1/deal-rooms/{id}/documents", Refusal.NotFound, () => director.PostAsync($"/api/v1/deal-rooms/{ownRoom.Id}/documents", new AddDealRoomDocumentRequestDto(fund.DocumentId)));

        // A unit placed under a unit of the fund.
        await RefusedAsync("unit", "POST", "/api/v1/organization-units", Refusal.Invalid(NoSuchParent), () => director.PostAsync("/api/v1/organization-units", new UnitFormDto($"X{Guid.NewGuid():N}"[..8], "Чужа гілка", null, fund.UnitTypeId, fund.UnitId, 0, true)));

        // An executor of the fund replaced, or made the new one.
        await RefusedAsync("reassignment", "POST", "/api/v1/document-reassignments", Refusal.NotFound, () => director.PostAsync("/api/v1/document-reassignments", new ReassignDocumentsRequestDto(outsider, deputy.Context.User.Id)));
        await RefusedAsync("reassignment to", "POST", "/api/v1/document-reassignments", Refusal.NotFound, () => director.PostAsync("/api/v1/document-reassignments", new ReassignDocumentsRequestDto(deputy.Context.User.Id, outsider)));
        await RefusedAsync("reassignment preview", "GET", "/api/v1/document-reassignments/preview", Refusal.NotFound, () => director.GetAsync($"/api/v1/document-reassignments/preview?FromId={outsider}&ToId={deputy.Context.User.Id}"));

        Assert.True(refused.Count == 0, "Accepted an identifier of the fund or leaked:" + Environment.NewLine + string.Join(Environment.NewLine, refused));

        // A filter by a unit of the fund lists nobody of the fund.
        Assert.DoesNotContain(outsider.ToString(), await TextAsync(director, $"/api/v1/users?UnitId={fund.UnitId}&PageSize=100"), StringComparison.Ordinal);

        // The own chat holds nothing of the fund.
        Assert.DoesNotContain(SecretMessage, await TextAsync(director, $"/api/v1/chats/{own.Id}/messages"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Identifiers_in_bodies_that_exist_where_the_request_lands_reach_only_what_the_person_may_touch()
    {
        // Review R7-N02: an identifier of another organization does not even exist in the database a request lands in,
        // so the test above proves little. Here every identifier exists there and only the check of the object stands
        // between the request and the data: the director in the first organization with its own objects they have no
        // part in, and a guest of the fund at the fund's address with the fund's objects.
        var fund = await FundWorkAsync();
        using var admin = await app.Accounts.AdminAsync();
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var deputy = await app.Accounts.SignInAsync(Demo.Deputy);
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var clerk = await app.Accounts.SignInAsync(Demo.Clerk);
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        var refused = new List<string>();

        // Review R7-Q02: the refusal must be the one for the identifier (or the permission policy), nothing else.
        async Task RefusedAsync(string what, ApiClient client, string prefix, string method, string route, Refusal handler, Func<Task<HttpResponseMessage>> send)
        {
            var due = await DueAsync(client, prefix, method, route, handler);
            using var response = await send();
            var text = await response.Content.ReadAsStringAsync(Token);
            if (!due.Matches(response.StatusCode, text) || Leaks(text) || text.Contains(SecretOfTheFirst, StringComparison.Ordinal))
            {
                refused.Add($"{what} → {(int)response.StatusCode} {CodeOf(text)} «{DetailOf(text)}» (expected {due})");
            }
        }

        // The first organization: a chat of the engineer and the clerk. The cabinet's news: a comment under another article.
        var theirs = await engineer.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(clerk.Context!.User!.Id));
        using var posted = await engineer.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{theirs.Id}/messages", [("ClientId", Guid.NewGuid().ToString()), ("Body", $"<p>{SecretOfTheFirst}</p>")]);
        var theirMessage = await ApiClient.ReadAsync<ChatMessageDto>(posted);
        var first = await admin.PostAsync<CreatedIdDto>("/api/v1/news", new NewsRequestDto("Перша новина", "Перша", "<p>Перша</p>", "feature", false, true, false, true));
        var second = await admin.PostAsync<CreatedIdDto>("/api/v1/news", new NewsRequestDto("Друга новина", "Друга", "<p>Друга</p>", "feature", false, true, false, true));
        var engineersComment = await engineer.PostAsync<CreatedIdDto>($"/api/v1/news/{second.Id}/comments", new CommentRequestDto("Коментар інженера"));
        var own = await director.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(deputy.Context!.User!.Id));

        await RefusedAsync("director: forward from a chat of others", director, string.Empty, "POST", "/api/v1/chats/{id}/forward", Refusal.NotFound, () => director.PostAsync($"/api/v1/chats/{own.Id}/forward", new ForwardChatMessagesRequestDto(theirs.Id, [theirMessage.Id])));
        await RefusedAsync("director: forward into a chat of others", director, string.Empty, "POST", "/api/v1/chats/{id}/forward", Refusal.NotFound, () => director.PostAsync($"/api/v1/chats/{theirs.Id}/forward", new ForwardChatMessagesRequestDto(own.Id, [theirMessage.Id])));
        await RefusedAsync("director: reply under another article", director, string.Empty, "POST", "/api/v1/news/{articleId}/comments", Refusal.NotFound, () => director.PostAsync($"/api/v1/news/{first.Id}/comments", new CommentRequestDto("Відповідь не туди", engineersComment.Id)));

        // The fund: the clerk let in through a chat by its head works there as a guest.
        var guestChat = await head.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(clerk.Context.User.Id));
        await Eventually.UntilAsync(
            async () =>
            {
                using var response = await clerk.GetAsync($"/o/FUND/api/v1/chats/{guestChat.Id}/messages");
                return response.IsSuccessStatusCode;
            },
            TimeSpan.FromSeconds(30),
            "the clerk is let into the fund through the chat");
        await clerk.RefreshContextAsync();

        await RefusedAsync("guest: forward from the fund's chat of others", clerk, "/o/FUND", "POST", "/api/v1/chats/{id}/forward", Refusal.NotFound, () => clerk.PostAsync($"/o/FUND/api/v1/chats/{guestChat.Id}/forward", new ForwardChatMessagesRequestDto(fund.ChatId, [fund.MessageId])));

        // A guest admits nobody: a third person, even a colleague of their own organization, stays out of the fund.
        await RefusedAsync("guest: a chat in the fund with a third person", clerk, "/o/FUND", "POST", "/api/v1/chats/direct", Refusal.Invalid(NotToBeWritten), () => clerk.PostAsync("/o/FUND/api/v1/chats/direct", new OpenDirectChatRequestDto(engineer.Context!.User!.Id)));
        await RefusedAsync("guest: a group in the fund with a third person", clerk, "/o/FUND", "POST", "/api/v1/chats", Refusal.Invalid(NoGroupOfAGuest), () => clerk.PostAsync("/o/FUND/api/v1/chats", new CreateGroupChatRequestDto("Гість і третій", [head.Context!.User!.Id, engineer.Context!.User!.Id])));
        await RefusedAsync("guest: a document in a unit of the fund", clerk, "/o/FUND", "POST", "/api/v1/documents", Refusal.Invalid(NotAuthorsUnit), () => clerk.SendFormAsync(
            HttpMethod.Post,
            "/o/FUND/api/v1/documents",
            [("Title", "Документ гостя"), ("TypeId", BuiltInDocumentTypes.Memo.ToString()), ("OrganizationUnitId", fund.UnitId.ToString()), ("Submit", "false")],
            UploadedFile.Text("file", "document.txt", "Текст")));
        await RefusedAsync("guest: a unit under a unit of the fund", clerk, "/o/FUND", "POST", "/api/v1/organization-units", Refusal.OutsideScope, () => clerk.PostAsync("/o/FUND/api/v1/organization-units", new UnitFormDto($"G{Guid.NewGuid():N}"[..8], "Гілка гостя", null, fund.UnitTypeId, fund.UnitId, 0, true)));
        await RefusedAsync("guest: the people of a unit of the fund", clerk, "/o/FUND", "GET", "/api/v1/users", Refusal.PermissionRequired, () => clerk.GetAsync($"/o/FUND/api/v1/users?UnitId={fund.UnitId}&PageSize=100"));

        Assert.True(refused.Count == 0, "Accepted an identifier of what the person has no part in, or leaked:" + Environment.NewLine + string.Join(Environment.NewLine, refused));

        // Nothing moved: the chats hold only their own messages, the discussions only their own comments.
        Assert.DoesNotContain(SecretOfTheFirst, await TextAsync(director, $"/api/v1/chats/{own.Id}/messages"), StringComparison.Ordinal);
        Assert.DoesNotContain(SecretMessage, await TextAsync(clerk, $"/o/FUND/api/v1/chats/{guestChat.Id}/messages"), StringComparison.Ordinal);
        Assert.DoesNotContain("Відповідь не туди", await TextAsync(director, $"/api/v1/news/{first.Id}/discussion"), StringComparison.Ordinal);
        Assert.DoesNotContain("Відповідь не туди", await TextAsync(engineer, $"/api/v1/news/{second.Id}/discussion"), StringComparison.Ordinal);
        Assert.DoesNotContain(fund.ChatId.ToString(), await TextAsync(clerk, "/o/FUND/api/v1/chats"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_former_member_let_in_again_as_a_guest_reaches_nothing_of_their_work_as_a_member()
    {
        // Review R7-N02 (and R2-T01): a person who worked in the first organization, moved to the fund and was let in
        // again through a chat is a guest there: their admission opens the chat, never the documents they wrote or
        // signed as a member, which they can neither read nor archive nor delete.
        var fund = await FundWorkAsync();
        using var admin = await app.Accounts.AdminAsync();
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var email = $"former.{Guid.NewGuid():N}"[..19] + "@odc.local";
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee, "ORG");
        await app.Mailbox.WaitForAsync(email);
        using var person = await app.Accounts.ActivateAsync(email, "Former-Member-Pass-42");

        // Their work as a member: a document they wrote, one they were to sign.
        var written = await DocumentRegistry.SubmitAsync(person, "Записка колишнього працівника", SecretOfTheFirst, director.Context!.User!.Id);
        var toSign = await DocumentRegistry.SubmitAsync(director, "Наказ для колишнього працівника", SecretOfTheFirst, id);
        Assert.Contains("Записка колишнього працівника", await TextAsync(person, $"/o/ORG/api/v1/documents/{written}"), StringComparison.Ordinal);
        Assert.Contains("Наказ для колишнього працівника", await TextAsync(person, $"/o/ORG/api/v1/documents/{toSign}"), StringComparison.Ordinal);

        // They move to the fund and leave the first organization.
        var position = await FundPositionAsync(admin);
        await ApiClient.ExpectAsync(await UserAdministration.UpdateUserAsync(admin, id, new UserFormDto(email, "Тестовий", "Користувач", null, null, [position], [], []), "FUND"), HttpStatusCode.NoContent, HttpStatusCode.OK);
        await ApiClient.ExpectAsync(await UserAdministration.UpdateUserAsync(admin, id, new UserFormDto(email, "Тестовий", "Користувач", null, null, [], [], []), "ORG"), HttpStatusCode.NoContent, HttpStatusCode.OK);

        // The director lets them in again through a chat.
        var chat = await director.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(id));
        await person.RefreshContextAsync();
        await Eventually.UntilAsync(
            async () =>
            {
                using var response = await person.GetAsync($"/o/ORG/api/v1/chats/{chat.Id}/messages");
                return response.IsSuccessStatusCode;
            },
            TimeSpan.FromSeconds(30),
            "the former member is let in again through the chat");
        await person.RefreshContextAsync();

        var failures = new List<string>();
        var attempts = Attempts(app.Services.GetRequiredService<EndpointDataSource>().Endpoints, fund, out _)
            .Where(static a => a.Path.StartsWith("/api/v1/documents/", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(attempts);
        var held = await PermissionsAtAsync(person, "/o/ORG");
        Assert.True(held.IsSubsetOf(OrganizationPermissions.Participant.Union(OrganizationPermissions.PlatformWide)), $"A former member let in again holds more than a guest: {string.Join(", ", held)}");
        foreach (var document in new[] { written, toSign })
        {
            foreach (var attempt in attempts)
            {
                var path = "/o/ORG" + attempt.Path.Replace(fund.DocumentId.ToString(), document.ToString(), StringComparison.Ordinal);
                using var response = await person.SendAsync(attempt.Method, path, attempt.Body?.Invoke());
                var text = await response.Content.ReadAsStringAsync(Token);
                var expected = Mismatch(attempt, held, response.StatusCode, text);
                if (expected is not null || text.Contains(SecretOfTheFirst, StringComparison.Ordinal) || text.Contains("колишнього працівника", StringComparison.Ordinal))
                {
                    failures.Add($"former member {attempt.Method} {path} → {(int)response.StatusCode} {CodeOf(text)} (expected {expected ?? "no leak"})");
                }
            }
        }

        Assert.True(failures.Count == 0, "A former member reached their work as a member:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
        var register = await TextAsync(person, "/o/ORG/api/v1/documents?PageSize=100");
        Assert.DoesNotContain(written.ToString(), register, StringComparison.Ordinal);
        Assert.DoesNotContain(toSign.ToString(), register, StringComparison.Ordinal);

        // The documents are as they were for the director.
        var kept = await director.GetAsync<JsonElement>($"/api/v1/documents/{written}");
        Assert.NotEqual(nameof(DocumentStatus.Archived), kept.GetProperty("status").GetString());
        Assert.Contains("Наказ для колишнього працівника", await TextAsync(director, $"/api/v1/documents/{toSign}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_by_the_fund_s_root_lists_no_unit_of_it()
    {
        // Review R7-N02: the root unit's identifier is the organization's own, the same in the registry and in the
        // fund's database. Filtering by it in the first organization is no refusal but an empty page: the filter is
        // looked up in the database of the request, never through the registry. Only a platform administrator may open
        // the list here; the director, who may not, is refused before anything is read.
        var registry = app.Services.GetRequiredService<OrganizationRegistry>();
        var fundRoot = (await registry.FindByCodeAsync("FUND", Token))!.Id;
        var ownRoot = (await registry.FindByCodeAsync("ORG", Token))!.Id;
        using var admin = await app.Accounts.AdminAsync();
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        var own = await admin.GetAsync<PagedResult<UnitListItemDto>>($"/o/ORG/api/v1/organization-units/list?OrganizationId={ownRoot}&PageSize=100");
        Assert.Contains(own.Items, u => u.Id == ownRoot);
        Assert.DoesNotContain(own.Items, u => u.Id == fundRoot);

        var foreign = await admin.GetAsync<PagedResult<UnitListItemDto>>($"/o/ORG/api/v1/organization-units/list?OrganizationId={fundRoot}&PageSize=100");
        Assert.Empty(foreign.Items);
        Assert.Equal(0, foreign.TotalCount);

        // The same filter at the fund's own address finds its units, so the identifier above was a real one.
        var atHome = await admin.GetAsync<PagedResult<UnitListItemDto>>($"/o/FUND/api/v1/organization-units/list?OrganizationId={fundRoot}&PageSize=100");
        Assert.Contains(atHome.Items, static u => u.Code == "FUND-PROJ");

        using var refused = await director.GetAsync($"/o/ORG/api/v1/organization-units/list?OrganizationId={fundRoot}");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("permission_required", CodeOf(await refused.Content.ReadAsStringAsync(Token)));
    }

    [Fact]
    public async Task A_person_of_two_organizations_holds_the_permissions_of_one_only_there()
    {
        // Review R7-N02: an HR specialist of the first organization who is a plain employee of the fund administers the
        // people of the first organization alone. Their token carries the union of both, so only the replacement of the
        // permissions for the organization of the request stands between them and the fund's people.
        using var admin = await app.Accounts.AdminAsync();
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        using var fundEmployee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        var fundEmployeeId = fundEmployee.Context!.User!.Id;
        var email = $"both.{Guid.NewGuid():N}"[..17] + "@odc.local";
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.HrSpecialist, "ORG");
        await app.Mailbox.WaitForAsync(email);
        using var person = await app.Accounts.ActivateAsync(email, "Works-In-Two-Places-42");
        var position = await FundPositionAsync(admin);
        await ApiClient.ExpectAsync(await UserAdministration.UpdateUserAsync(admin, id, new UserFormDto(email, "Тестовий", "Користувач", null, null, [position], [], []), "FUND"), HttpStatusCode.NoContent, HttpStatusCode.OK);
        await person.RefreshContextAsync();

        // In each organization exactly what that position gives, as to anyone else who holds it there.
        var here = await PermissionsAtAsync(person, "/o/ORG");
        var there = await PermissionsAtAsync(person, "/o/FUND");
        Assert.Equal((await PermissionsAtAsync(hr, "/o/ORG")).Order(StringComparer.Ordinal), here.Order(StringComparer.Ordinal));
        Assert.Equal((await PermissionsAtAsync(fundEmployee, "/o/FUND")).Order(StringComparer.Ordinal), there.Order(StringComparer.Ordinal));
        Assert.Contains(Permissions.Users.Manage, here);
        Assert.DoesNotContain(Permissions.Users.View, there);

        // The people of the first organization open, of the fund neither read nor changed: the policy refuses first.
        Assert.NotNull(await UserAdministration.FindAsync(person, Demo.Engineer, "ORG"));
        var form = new UserFormDto(Demo.FundEmployee, "Змінено", "Чужими", null, null, [position], [], []);
        var attempts = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, "/o/FUND/api/v1/users", null),
            (HttpMethod.Get, $"/o/FUND/api/v1/users/{fundEmployeeId}", null),
            (HttpMethod.Post, "/o/FUND/api/v1/users", form with { Email = $"new.{email}" }),
            (HttpMethod.Put, $"/o/FUND/api/v1/users/{fundEmployeeId}", form),
        };
        foreach (var (method, path, body) in attempts)
        {
            using var response = body is null ? await person.SendAsync(method, path) : await person.SendJsonAsync(method, path, body);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} → {(int)response.StatusCode}");
            Assert.Equal("permission_required", CodeOf(await response.Content.ReadAsStringAsync(Token)));
        }

        // Their powers of the first organization do not reach the fund's people from there either.
        using var elsewhere = await person.GetAsync($"/o/ORG/api/v1/users/{fundEmployeeId}");
        Assert.Equal(HttpStatusCode.NotFound, elsewhere.StatusCode);
        Assert.NotNull(await UserAdministration.FindAsync(admin, Demo.FundEmployee, "FUND"));
        Assert.Contains("Руденко", (await UserAdministration.FindAsync(admin, Demo.FundEmployee, "FUND"))!.FullName, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hr.fund")]
    [InlineData("hr.fund@odc")]
    [InlineData("Савчук")]
    [InlineData("Савчук Ольга")]
    public async Task People_searches_find_nobody_of_another_organization_by_a_part_of_the_address_or_the_surname(string part)
    {
        // Review R7-N02: the fund's HR manager (Савчук Ольга Петрівна, hr.fund@odc.local) takes part in nothing of the
        // first organization. No list of people there shows her to its HR specialist by anything but the whole address,
        // and the pickers then give her name without the address; the list of accounts does not show her at all.
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        var pickers = new[] { "/o/ORG/api/v1/chats/people?term=", "/o/ORG/api/v1/documents/signers?term=" };

        foreach (var picker in pickers)
        {
            Assert.Empty(await hr.GetAsync<List<UserLookupItemDto>>(picker + Uri.EscapeDataString(part)));
            var whole = Assert.Single(await hr.GetAsync<List<UserLookupItemDto>>(picker + Uri.EscapeDataString(Demo.FundHr)));
            Assert.Equal("Савчук Ольга Петрівна", whole.FullName);
            Assert.Empty(whole.Email);

            // A colleague is found by a part, so the empty answers are the rule and not a broken search.
            Assert.Contains(await hr.GetAsync<List<UserLookupItemDto>>(picker + "engineer"), static p => p.Email == Demo.Engineer);
        }

        foreach (var term in new[] { part, Demo.FundHr })
        {
            var accounts = await hr.GetAsync<PagedResult<UserListItemDto>>($"/o/ORG/api/v1/users?Search={Uri.EscapeDataString(term)}&PageSize=100");
            Assert.Empty(accounts.Items);
            Assert.Equal(0, accounts.TotalCount);
        }
    }

    [Fact]
    public async Task A_former_member_is_notified_of_nothing_they_took_part_in_as_a_member()
    {
        // Review R7-N02: a person moves from the first organization to the fund and is let in again through a new chat.
        // They are told of that chat (so their notifications there work and are read), but neither of the group they
        // were in as a member nor of the document they wrote there, while the others of both are told as usual.
        using var admin = await app.Accounts.AdminAsync();
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var engineerId = engineer.Context!.User!.Id;
        var email = $"moved.{Guid.NewGuid():N}"[..18] + "@odc.local";
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee, "ORG");
        await app.Mailbox.WaitForAsync(email);
        using var person = await app.Accounts.ActivateAsync(email, "Moved-To-The-Fund-42");

        async Task PostAsync(Guid chat, string text)
        {
            using var sent = await director.SendFormAsync(HttpMethod.Post, $"/o/ORG/api/v1/chats/{chat}/messages", [("ClientId", Guid.NewGuid().ToString()), ("Body", $"<p>{text}</p>")]);
            await ApiClient.ReadAsync<ChatMessageDto>(sent);
        }

        static async Task<IReadOnlyList<NotificationDto>> NotificationsAsync(ApiClient client)
            => (await client.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?PageSize=100")).Items;

        // As a member: told of the group's message; the author of a document another person is to sign.
        var group = await director.PostAsync<ChatIdResponseDto>("/o/ORG/api/v1/chats", new CreateGroupChatRequestDto("Група до переходу", [id, engineerId]));
        await PostAsync(group.Id, "Повідомлення до переходу");
        await Eventually.UntilAsync(
            async () => (await NotificationsAsync(person)).Any(n => n.EntityId == group.Id),
            TimeSpan.FromSeconds(30),
            "the member is told of the group's message");
        var written = await DocumentRegistry.SubmitAsync(person, "Записка до переходу", "Записка до переходу", engineerId);
        var directors = await DocumentRegistry.SubmitAsync(director, "Записка директора", "Записка директора", engineerId);

        // They move to the fund, and the director lets them in again through a chat of the two.
        await ApiClient.ExpectAsync(await UserAdministration.UpdateUserAsync(admin, id, new UserFormDto(email, "Тестовий", "Користувач", null, null, [await FundPositionAsync(admin)], [], []), "FUND"), HttpStatusCode.NoContent, HttpStatusCode.OK);
        await ApiClient.ExpectAsync(await UserAdministration.UpdateUserAsync(admin, id, new UserFormDto(email, "Тестовий", "Користувач", null, null, [], [], []), "ORG"), HttpStatusCode.NoContent, HttpStatusCode.OK);
        var direct = await director.PostAsync<ChatIdResponseDto>("/o/ORG/api/v1/chats/direct", new OpenDirectChatRequestDto(id));
        await person.RefreshContextAsync();
        await Eventually.UntilAsync(
            async () =>
            {
                using var response = await person.GetAsync($"/o/ORG/api/v1/chats/{direct.Id}/messages");
                return response.IsSuccessStatusCode;
            },
            TimeSpan.FromSeconds(30),
            "the former member is let in again through the chat");

        // What happens now: a message in the old group, both documents rejected, then a message in the new chat.
        const string After = "Повідомлення після переходу";
        await PostAsync(group.Id, After);
        foreach (var document in new[] { written, directors })
        {
            await ApiClient.ExpectAsync(await engineer.PostAsync($"/o/ORG/api/v1/documents/{document}/rejections", new RejectionRequestDto("Потрібні зміни")), HttpStatusCode.Created);
        }

        await PostAsync(direct.Id, "Повідомлення для гостя");

        // The others are told, and so is the former member of the chat that let them in …
        await Eventually.UntilAsync(
            async () => (await NotificationsAsync(engineer)).Any(n => n.EntityId == group.Id && n.Preview == After),
            TimeSpan.FromSeconds(30),
            "the engineer is told of the group's new message");
        await Eventually.UntilAsync(
            async () => (await NotificationsAsync(director)).Any(n => n.EntityId == directors && n.Kind == NotificationKind.DocumentRejected),
            TimeSpan.FromSeconds(30),
            "the director is told of their rejected document");
        await Eventually.UntilAsync(
            async () => (await NotificationsAsync(person)).Any(n => n.EntityId == direct.Id && n.OrganizationCode == "ORG"),
            TimeSpan.FromSeconds(30),
            "the former member is told of the message in the chat that let them in");

        // … but of nothing else that happened after they left.
        var told = await NotificationsAsync(person);
        Assert.DoesNotContain(told, n => n.EntityId == group.Id && n.Preview == After);
        Assert.DoesNotContain(told, n => n.EntityId == written);
        Assert.DoesNotContain(told, n => n.EntityId == directors);
    }

    [Fact]
    public async Task A_guest_of_the_fund_reaches_only_what_admitted_them()
    {
        // Review R7-N02: a person of the first organization let into the fund as a signer works there as a guest
        // (documents.view, documents.sign, chats.use): the fund's other work stays out of reach.
        var fund = await FundWorkAsync();
        var attempts = Attempts(app.Services.GetRequiredService<EndpointDataSource>().Endpoints, fund, out _);
        using var clerk = await app.Accounts.SignInAsync(Demo.Clerk);
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        var admitted = await DocumentRegistry.SubmitAsync(head, "Акт для гостя", "Акт для гостя", clerk.Context!.User!.Id);
        await clerk.RefreshContextAsync();
        Assert.Contains("Акт для гостя", await TextAsync(clerk, $"/o/FUND/api/v1/documents/{admitted}"), StringComparison.Ordinal);

        var held = await PermissionsAtAsync(clerk, "/o/FUND");
        Assert.Contains(Permissions.Documents.View, held);
        Assert.True(held.IsSubsetOf(OrganizationPermissions.Participant.Union(OrganizationPermissions.PlatformWide)), $"A guest holds more than a guest: {string.Join(", ", held)}");
        var failures = new List<string>();
        foreach (var attempt in attempts)
        {
            using var response = await clerk.SendAsync(attempt.Method, "/o/FUND" + attempt.Path, attempt.Body?.Invoke());
            var text = await response.Content.ReadAsStringAsync(Token);
            var expected = Mismatch(attempt, held, response.StatusCode, text);
            if (expected is not null || Leaks(text))
            {
                failures.Add($"guest {attempt.Method} /o/FUND{attempt.Path} → {(int)response.StatusCode} {CodeOf(text)} (expected {expected ?? "no leak"})");
            }
        }

        Assert.True(failures.Count == 0, "A guest reached the fund's other work:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
        Assert.DoesNotContain(fund.DocumentId.ToString(), await TextAsync(clerk, "/o/FUND/api/v1/documents?PageSize=100"), StringComparison.Ordinal);
        Assert.DoesNotContain(fund.ChatId.ToString(), await TextAsync(clerk, "/o/FUND/api/v1/chats"), StringComparison.Ordinal);
        Assert.DoesNotContain(fund.EmployeeId.ToString(), await TextAsync(clerk, "/o/FUND/api/v1/users?PageSize=100"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_guest_of_the_fund_finds_in_its_people_picker_only_the_people_of_their_chats_or_one_person_by_the_whole_address()
    {
        // Review R7-N02 (and R7-Q02): over HTTP at the fund's address, a guest let in by a document — a fresh account, so
        // no other test has put them into a chat there — finds nobody of the fund by a part of a name or an address;
        // once the fund's head opens a chat with them, they find the head by a part and still nobody else; anyone else
        // only by the whole address, as that one person. Someone the fund never let in may not use the picker there.
        using var admin = await app.Accounts.AdminAsync();
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        using var hr = await app.Accounts.SignInAsync(Demo.FundHr);
        using var employee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        var headId = head.Context!.User!.Id;
        var hrId = hr.Context!.User!.Id;
        var employeeId = employee.Context!.User!.Id;

        var email = $"guest.{Guid.NewGuid():N}"[..18] + "@odc.local";
        var guestId = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee, "ORG");
        await app.Mailbox.WaitForAsync(email);
        using var guest = await app.Accounts.ActivateAsync(email, "Guest-Of-The-Fund-42");
        var outsiderEmail = $"outer.{Guid.NewGuid():N}"[..18] + "@odc.local";
        await UserAdministration.CreateUserAsync(admin, outsiderEmail, "ORG", SystemRoles.Employee, "ORG");
        await app.Mailbox.WaitForAsync(outsiderEmail);
        using var outsider = await app.Accounts.ActivateAsync(outsiderEmail, "Outside-Of-The-Fund-42");

        // Never let in: the picker of the fund is refused by its policy before anything is searched.
        using (var refused = await outsider.GetAsync($"/o/FUND/api/v1/chats/people?term={Uri.EscapeDataString(Demo.FundHr)}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("permission_required", CodeOf(await refused.Content.ReadAsStringAsync(Token)));
        }

        // Let in as a signer of a document of the fund's head.
        var document = await DocumentRegistry.SubmitAsync(head, "Акт для гостя фонду", "Акт для гостя фонду", guestId);
        await Eventually.UntilAsync(
            async () =>
            {
                using var response = await guest.GetAsync($"/o/FUND/api/v1/documents/{document}");
                return response.IsSuccessStatusCode;
            },
            TimeSpan.FromSeconds(30),
            "the guest is let into the fund through the document");
        await guest.RefreshContextAsync();
        Assert.Contains(Permissions.Chats.Use, await PermissionsAtAsync(guest, "/o/FUND"));

        async Task<List<Guid>> FindAsync(string term)
            => [.. (await guest.GetAsync<List<UserLookupItemDto>>($"/o/FUND/api/v1/chats/people?term={Uri.EscapeDataString(term)}")).Select(static p => p.Id)];

        // No chat yet: a part of the fund's addresses or of the domain finds nobody.
        foreach (var part in new[] { "fund", "odc", "hr.fund", "projects" })
        {
            Assert.Empty(await FindAsync(part));
        }

        // The whole address finds that one person, whatever else the term would match.
        Assert.Equal([hrId], await FindAsync(Demo.FundHr));
        Assert.Equal([employeeId], await FindAsync(Demo.FundEmployee));

        // The head opens a chat with the guest: the head is found by a part now, nobody else is.
        await head.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(guestId));
        var byPart = await FindAsync("fund");
        Assert.Equal([headId], byPart);
        Assert.Empty(await FindAsync("hr.fund"));
        Assert.Equal([hrId], await FindAsync(Demo.FundHr));

        // The first organization's own picker is untouched by the fund: a member of it finds their colleagues as usual.
        Assert.Contains(await guest.GetAsync<List<UserLookupItemDto>>("/o/ORG/api/v1/chats/people?term=engineer"), static p => p.Email == Demo.Engineer);
    }

    [Fact]
    public async Task A_typing_signal_into_another_organizations_chat_reaches_nobody()
    {
        var fund = await FundWorkAsync();
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        using var employee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);

        await using var listener = app.LiveConnection(employee);
        var typists = new List<Guid>();
        var first = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = listener.On<Guid, UserRefDto>("ChatTyping", (chatId, user) =>
        {
            lock (typists)
            {
                typists.Add(user.Id);
            }

            first.TrySetResult(user.Id);
        });
        await listener.StartAsync(Token);

        // The engineer signals at their own address and at the fund's; each call completes after the hub sent what it
        // sends, so a leaked signal would arrive before the head's own.
        foreach (var prefix in new[] { string.Empty, "/o/FUND" })
        {
            await using var intruder = app.LiveConnection(engineer, prefix);
            await intruder.StartAsync(Token);
            await intruder.InvokeAsync("Typing", fund.ChatId, Token);
        }

        await using var member = app.LiveConnection(head);
        await member.StartAsync(Token);
        await member.InvokeAsync("Typing", fund.ChatId, Token);

        Assert.Equal(head.Context!.User!.Id, await first.Task.WaitAsync(TimeSpan.FromSeconds(15), Token));
        lock (typists)
        {
            Assert.DoesNotContain(engineer.Context!.User!.Id, typists);
        }
    }

    [Fact]
    public async Task Requests_of_two_organizations_through_the_same_pools_never_mix()
    {
        using var admin = await app.Accounts.AdminAsync();
        var requests = Enumerable.Range(0, 40).Select(async i =>
        {
            var code = i % 2 == 0 ? "ORG" : "FUND";
            var units = await admin.GetAsync<JsonElement>($"/o/{code}/api/v1/organization-units");
            var root = units.EnumerateArray().Single();
            return (Asked: code, Got: root.GetProperty("code").GetString());
        });

        foreach (var (asked, got) in await Task.WhenAll(requests))
        {
            Assert.Equal(asked, got);
        }
    }

    [Fact]
    public async Task An_organization_address_without_a_sign_in_opens_nothing()
    {
        using var visitor = app.CreateApiClient();
        foreach (var path in new[] { "/o/FUND/api/v1/organization-units", "/o/FUND/api/v1/documents", "/o/FUND/api/v1/chats", "/o/ORG/api/v1/users" })
        {
            using var response = await visitor.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    /// <summary>
    /// The answer a person is due for a request of the matrix: the 403 of the endpoint's permission policy (code
    /// <c>permission_required</c>: refused before any data was read) when they lack a permission it names — every
    /// <see cref="RequirePermissionAttribute"/> of the endpoint (its own and its group's) needs one of its permissions —,
    /// else 404: the object is not there for them. A handler's refusal (<c>forbidden</c>) would tell that the object
    /// exists, and any other answer did something with it.
    /// </summary>
    /// <param name="attempt">The request.</param>
    /// <param name="held">The permissions the person holds in the organization the request lands in.</param>
    /// <returns>The status and, for a 403, the code.</returns>
    private static (HttpStatusCode Status, string? Code) Expected(Attempt attempt, IReadOnlySet<string> held)
        => attempt.Permissions.Any(any => !any.Any(held.Contains))
            ? (HttpStatusCode.Forbidden, "permission_required")
            : (HttpStatusCode.NotFound, null);

    /// <summary>
    /// What a request should have answered when it answered otherwise (<see cref="Expected"/>).
    /// </summary>
    /// <param name="attempt">The request.</param>
    /// <param name="held">The permissions the person holds in the organization the request lands in.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="text">The body of the answer.</param>
    /// <returns>The expected answer, or <see langword="null"/> when it came.</returns>
    private static string? Mismatch(Attempt attempt, IReadOnlySet<string> held, HttpStatusCode status, string text)
    {
        var (expected, code) = Expected(attempt, held);
        return status == expected && (code is null || CodeOf(text) == code) ? null : $"{(int)expected}{(code is null ? string.Empty : " " + code)}";
    }

    /// <summary>
    /// The route template of an endpoint as the matrix writes it: its parameters without constraints, no trailing slash.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The template (<c>/api/v1/chats/{id}/forward</c>).</returns>
    private static string TemplateOf(RouteEndpoint endpoint)
        => Parameter().Replace("/" + endpoint.RoutePattern.RawText!.TrimStart('/'), "{$1}").TrimEnd('/');

    /// <summary>
    /// The problem detail of an answer's body, if it has one.
    /// </summary>
    /// <param name="text">The body.</param>
    /// <returns>The detail, or an empty text.</returns>
    private static string DetailOf(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String ? detail.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The permissions a person holds at an address: the context of that organization (its own address, or the
    /// person's default organization for none).
    /// </summary>
    /// <param name="client">The person's browser.</param>
    /// <param name="prefix">The organization's address prefix (<c>/o/CODE</c>) or nothing.</param>
    /// <returns>The permissions.</returns>
    private static async Task<HashSet<string>> PermissionsAtAsync(ApiClient client, string prefix)
    {
        var context = await client.GetAsync<AuthContextResponseDto>(prefix + "/api/v1/auth/context");
        return new HashSet<string>(context.User!.Permissions, StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether a body shows something of the fund's work.
    /// </summary>
    /// <param name="text">The body.</param>
    /// <returns>Whether it leaks.</returns>
    private static bool Leaks(string text)
        => text.Contains(SecretDocument, StringComparison.Ordinal)
            || text.Contains(SecretMessage, StringComparison.Ordinal);

    /// <summary>
    /// Builds the requests of the matrix from the application's endpoints: every route of the API (and of the images)
    /// with a parameter, every method it answers.
    /// </summary>
    /// <param name="endpoints">The endpoints of the application.</param>
    /// <param name="fund">The fund's work.</param>
    /// <param name="gaps">The routes the matrix cannot fill (a parameter without a value, a body without a sample).</param>
    /// <returns>The requests (relative to an organization's address).</returns>
    private static List<Attempt> Attempts(IEnumerable<Endpoint> endpoints, FundWork fund, out List<string> gaps)
    {
        var attempts = new List<Attempt>();
        gaps = [];

        foreach (var endpoint in endpoints.OfType<RouteEndpoint>())
        {
            var route = TemplateOf(endpoint);
            if (endpoint.RoutePattern.Parameters.Count == 0 || !(route.StartsWith("/api/v1/", StringComparison.Ordinal) || route.StartsWith("/media/", StringComparison.Ordinal)) || NotOrganizationData.ContainsKey(route))
            {
                continue;
            }

            var path = route;
            foreach (var parameter in endpoint.RoutePattern.Parameters)
            {
                if (Value(route, parameter.Name, fund) is not { } value)
                {
                    gaps.Add($"{route}: no value for {{{parameter.Name}}}");
                    continue;
                }

                path = path.Replace($"{{{parameter.Name}}}", Uri.EscapeDataString(value), StringComparison.Ordinal);
            }

            var query = Query(route);

            // The permission policies of the endpoint (its own and its group's): each needs one of its permissions.
            var permissions = endpoint.Metadata.GetOrderedMetadata<RequirePermissionAttribute>().Select(static a => a.Permissions).ToList();
            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
            {
                Func<HttpContent>? body = null;
                if (endpoint.Metadata.GetMetadata<IAcceptsMetadata>() is { } read)
                {
                    body = Body(method, route, fund);
                    if (body is null)
                    {
                        gaps.Add($"{method} {route}: no sample body ({read.RequestType?.Name})");
                    }
                }

                attempts.Add(new Attempt(new HttpMethod(method), method == HttpMethods.Get ? path + query : path, body, permissions));
            }
        }

        return attempts;
    }

    /// <summary>
    /// The value of a route parameter: an object of the fund (a made-up identifier for one the fund has none of).
    /// </summary>
    /// <param name="route">The route.</param>
    /// <param name="parameter">The parameter.</param>
    /// <param name="fund">The fund's work.</param>
    /// <returns>The value, or null when the matrix knows none.</returns>
    private static string? Value(string route, string parameter, FundWork fund)
    {
        var family = route.StartsWith("/media/", StringComparison.Ordinal) ? "media" : route.Split('/')[3];
        return (family, parameter) switch
        {
            ("audit-entries", "trail") => "FUND",
            ("audit-entries", "id") => fund.AuditEntryId.ToString(),
            ("jobs", "id") => fund.JobId.ToString(),

            // A kind made up: the kind is looked up before anything, so it is 404 like any unknown object (a real one names no object).
            ("imports", "kind") => "unknown.kind",
            ("documents", "id") => fund.DocumentId.ToString(),
            ("documents", "signatureId") => Guid.NewGuid().ToString(),
            ("documents", "commentId") => Guid.NewGuid().ToString(),
            ("documents", "linkId") => fund.LinkId.ToString(),
            ("documents", "annexId") => fund.AnnexId.ToString(),

            // Rounds of acquaintance made up: whoever does not see the document is refused before its round is looked for.
            ("documents", "roundId") => Guid.NewGuid().ToString(),
            ("documents", "entryId") => Guid.NewGuid().ToString(),
            ("documents", "invitationId") => fund.InvitationId.ToString(),
            ("deal-rooms", "id") => fund.DealRoomId.ToString(),
            ("deal-rooms", "userId") => fund.EmployeeId.ToString(),
            ("deal-rooms", "documentId") => fund.DocumentId.ToString(),

            // An offer made up: whoever does not see the room is refused before its offers are looked for.
            ("deal-rooms", "offerId") => Guid.NewGuid().ToString(),
            ("document-types", "id") => fund.DocumentTypeId.ToString(),
            ("registration-journals", "id") => fund.JournalId.ToString(),
            ("counterparties", "id") => fund.CounterpartyId.ToString(),
            ("document-templates", "id") => fund.TemplateId.ToString(),
            ("letterheads", "id") => fund.LetterheadId.ToString(),
            ("resolutions", "id") => fund.ResolutionId.ToString(),
            ("resolutions", "userId") => fund.EmployeeId.ToString(),
            ("resolutions", "signatureId") => Guid.NewGuid().ToString(),
            ("case-files", "id") => fund.CaseFileId.ToString(),
            ("appeals", "id") => fund.AppealId.ToString(),
            ("appeals", "documentId") => fund.DocumentId.ToString(),

            // A topic and a day nobody works made up: they are looked for by their identifier alone.
            ("appeal-topics", "id") => Guid.NewGuid().ToString(),
            ("non-working-days", "id") => Guid.NewGuid().ToString(),
            ("document-integrity", "id") => fund.DocumentId.ToString(),

            // An act and a hold made up: preparing an act needs a case whose retention is over.
            ("destruction-acts", "id") => Guid.NewGuid().ToString(),
            ("legal-holds", "id") => Guid.NewGuid().ToString(),
            ("saved-routes", "id") => fund.SavedRouteId.ToString(),
            ("signer-groups", "id") => fund.SignerGroupId.ToString(),
            ("members", "memberId") => fund.EmployeeId.ToString(),

            // An absence made up: the person whose it would be is looked for first.
            ("members", "id") => Guid.NewGuid().ToString(),
            ("chats", "id") => fund.ChatId.ToString(),
            ("chats", "messageId") => fund.MessageId.ToString(),
            ("chats", "userId") => fund.EmployeeId.ToString(),
            ("chats", "attachmentId") => Guid.NewGuid().ToString(),
            ("chats", "kind") => nameof(ReactionKind.Like),
            ("organization-units", "id") => fund.UnitId.ToString(),
            ("users", "id") => fund.EmployeeId.ToString(),
            ("users", "provider") => Guid.NewGuid().ToString(),
            ("notifications", "id") => fund.NotificationId.ToString(),
            ("tickets", "id") => fund.TicketId.ToString(),
            ("tickets", "attachmentId") => Guid.NewGuid().ToString(),
            ("organizations", "id") => fund.RootId.ToString(),
            ("organizations", "code") => "FUND",
            ("media", "id") => fund.ImageId.ToString(),
            ("signing", "id") => fund.SignedFileId.ToString(),
            ("signing", "originalId") => fund.SignedOriginalId.ToString(),
            ("signing", "userId") => fund.EmployeeId.ToString(),

            // The fund has no API key here (IntegrationTests revokes a real one from the other organization).
            ("integrations", "id") when route.Contains("/scim-connections/", StringComparison.Ordinal) => fund.ScimConnectionId.ToString(),
            ("integrations", "id") => route.Contains("/webhooks/", StringComparison.Ordinal) ? fund.WebhookId.ToString() : Guid.NewGuid().ToString(),
            ("integrations", "deliveryId") => Guid.NewGuid().ToString(),
            _ => null,
        };
    }

    /// <summary>
    /// The query a read requires (without it the request is refused before the object is looked for).
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns>The query, or an empty text.</returns>
    private static string Query(string route) => route switch
    {
        "/api/v1/tickets/{id}/messages" => $"?before={Guid.NewGuid()}",
        _ => string.Empty,
    };

    /// <summary>
    /// A valid body of a request that takes one (a refusal of its content would hide a missing check of the object).
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="route">The route.</param>
    /// <param name="fund">The fund's work.</param>
    /// <returns>A factory of the body, or null when the matrix has no sample.</returns>
    private static Func<HttpContent>? Body(string method, string route, FundWork fund)
    {
        const string Taken = "Захоплено";
        return (method, route) switch
        {
            ("PUT", "/api/v1/documents/{id}") => Form(
                [("Revision", "1"), ("Title", Taken), ("TypeId", BuiltInDocumentTypes.Order.ToString()), ("OrganizationUnitId", fund.UnitId.ToString()), ("Stages[0].Participants[0].UserId", fund.EmployeeId.ToString()), ("Stages[0].Participants[0].Role", nameof(ParticipantRole.Sign)), ("Submit", "true")],
                new UploadedFile("file", "taken.txt", "Захоплений текст"u8.ToArray(), "text/plain")),
            ("POST", "/api/v1/imports/{kind}") => Form([], new UploadedFile("file", "taken.xlsx", [0x50, 0x4B, 0x03, 0x04], "application/octet-stream")),
            ("PUT", "/api/v1/documents/{id}/status") => Json(new DocumentStatusRequestDto(DocumentStatus.Archived)),
            ("POST", "/api/v1/documents/{id}/rejections") => Json(new RejectionRequestDto(Taken)),
            ("POST", "/api/v1/documents/{id}/approval") => Json(new ApprovalRequestDto(DateTimeOffset.UnixEpoch, Taken)),
            ("POST", "/api/v1/documents/{id}/approval-refusal") => Json(new ApprovalRefusalRequestDto(DateTimeOffset.UnixEpoch, Taken)),
            ("POST", "/api/v1/documents/{id}/acknowledgement") => Json(new AcknowledgementRequestDto(DateTimeOffset.UnixEpoch)),
            ("POST", "/api/v1/documents/{id}/comments") => Json(new DocumentCommentRequestDto(Taken)),
            ("PUT", "/api/v1/documents/{id}/comments/{commentId}") => Json(new DocumentCommentRequestDto(Taken)),
            ("PUT", "/api/v1/documents/{id}/deadline") => Json(new DeadlineRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), Taken, DateTimeOffset.UnixEpoch, 1)),
            ("POST", "/api/v1/documents/{id}/resolutions") => Json(new ResolutionRequestDto(Taken, null, false, [LedBy(fund.EmployeeId)])),
            ("POST", "/api/v1/resolutions/{id}/delegations") => Json(new ResolutionRequestDto(Taken, null, false, [LedBy(fund.EmployeeId)])),
            ("POST", "/api/v1/resolutions/{id}/reports") => Json(new ResolutionReportRequestDto(fund.EmployeeId, Taken, null, 1)),
            ("POST", "/api/v1/resolutions/{id}/reports/{userId}/acceptance") => Json(new ResolutionRevisionDto(1)),
            ("POST", "/api/v1/resolutions/{id}/reports/{userId}/return") => Json(new ReportReturnRequestDto(Taken, 1)),
            ("POST", "/api/v1/resolutions/{id}/cancellation") => Json(new ResolutionCancelRequestDto(Taken, 1)),
            ("PUT", "/api/v1/resolutions/{id}/due") => Json(new ResolutionDueRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), Taken, 1)),
            ("PUT", "/api/v1/resolutions/{id}/control") => Json(new ResolutionControlRequestDto(false, 1, Taken)),
            ("POST", "/api/v1/resolutions/{id}/statement") => Json(new ResolutionRevisionDto(1)),
            ("POST", "/api/v1/resolutions/{id}/signature") => Json(new SignResolutionRequestDto(Taken, "MAMCAQA=")),
            ("PUT", "/api/v1/resolutions/{id}/assignees") => Json(new ResolutionAssigneesRequestDto([LedBy(fund.EmployeeId)], 1)),
            ("POST", "/api/v1/documents/{id}/annulment") => Json(new StartAnnulmentRequestDto(Taken)),
            ("POST", "/api/v1/documents/{id}/links") => Json(new DocumentLinkRequestDto(fund.DocumentId, DocumentLinkKind.Related)),
            ("POST", "/api/v1/documents/{id}/annexes") => Form([("Title", Taken)], new UploadedFile("file", "taken.txt", "Захоплений текст"u8.ToArray(), "text/plain")),
            ("PUT", "/api/v1/documents/{id}/annexes/order") => Json(new AnnexOrderRequestDto([fund.AnnexId])),
            ("PUT", "/api/v1/documents/{id}/annexes/{annexId}") => Form([("Revision", "1"), ("Title", Taken), ("TypeId", BuiltInDocumentTypes.Order.ToString())], new UploadedFile("file", "taken.txt", "Захоплений текст"u8.ToArray(), "text/plain")),
            ("POST", "/api/v1/documents/{id}/acquaintance") => Json(new ConfirmAcquaintanceRequestDto(Guid.NewGuid(), new string('0', 64))),
            ("POST", "/api/v1/documents/{id}/acquaintance/statement") => Json(new ConfirmAcquaintanceRequestDto(Guid.NewGuid(), new string('0', 64))),
            ("POST", "/api/v1/documents/{id}/acquaintance/signature") => Json(new SignAcquaintanceRequestDto(Guid.NewGuid(), Taken, "MAMCAQA=")),
            ("POST", "/api/v1/documents/{id}/acquaintance/recipient-counts") => Json(new RecipientCountRequestDto([new AcquaintanceRecipientDto(AcquaintanceSourceKind.Person, fund.EmployeeId)])),
            ("POST", "/api/v1/documents/{id}/acquaintance/rounds") => Json(new StartAcquaintanceRequestDto([new AcquaintanceRecipientDto(AcquaintanceSourceKind.Person, fund.EmployeeId)], Note: Taken)),
            ("POST", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/exports") => Json(new AcquaintanceExportRequestDto(ReportFormat.Csv)),
            ("PUT", "/api/v1/documents/{id}/contract") => Json(new ContractTermsRequestDto(Taken, ContractProlongation.None, false)),
            ("PUT", "/api/v1/documents/{id}/contract/disagreement-note") => Json(new DisagreementNoteRequestDto(DateTimeOffset.UnixEpoch, Taken)),
            ("POST", "/api/v1/documents/{id}/contract/termination") => Json(new ContractTerminationRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), Taken, DateTimeOffset.UnixEpoch)),
            ("POST", "/api/v1/documents/{id}/contract/completion") => Json(new ContractCompletionRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), DateTimeOffset.UnixEpoch, Taken)),
            ("PUT", "/api/v1/deal-rooms/{id}") => Json(new UpdateDealRoomRequestDto(Taken, null, [], "1")),
            ("PUT", "/api/v1/deal-rooms/{id}/state") => Json(new DealRoomStateRequestDto(DealRoomState.Closed, "1")),
            ("POST", "/api/v1/deal-rooms/{id}/members") => Json(new AddDealRoomMembersRequestDto([fund.EmployeeId])),
            ("PUT", "/api/v1/deal-rooms/{id}/members/{userId}") => Json(new DealRoomMemberRoleRequestDto(DealRoomRole.Lead)),
            ("POST", "/api/v1/deal-rooms/{id}/documents") => Json(new AddDealRoomDocumentRequestDto(fund.DocumentId)),
            ("PUT", "/api/v1/deal-rooms/{id}/documents/{documentId}") => Json(new UpdateDealRoomDocumentRequestDto(true)),
            ("POST", "/api/v1/deal-rooms/{id}/offers") => Form([], new UploadedFile("file", "taken.txt", "Захоплений текст"u8.ToArray(), "text/plain")),
            ("POST", "/api/v1/deal-rooms/{id}/offers/{offerId}/acceptance") => Json(new AcceptDealRoomOfferRequestDto(Taken, BuiltInDocumentTypes.Order, fund.UnitId)),
            ("POST", "/api/v1/deal-rooms/{id}/offers/{offerId}/refusal") => Json(new DeclineDealRoomOfferRequestDto(Taken)),
            ("PUT", "/api/v1/document-types/{id}") => Json(new UpdateDocumentTypeRequestDto(null, Taken, null, 0, true, null, false, null, null, false, false, "1")),
            ("PUT", "/api/v1/registration-journals/{id}") => Json(new UpdateRegistrationJournalRequestDto(Taken, true, "1")),
            ("POST", "/api/v1/registration-journals/{id}/exports") => Json(new JournalExportRequestDto(ReportFormat.Csv)),
            ("POST", "/api/v1/documents/{id}/registration") => Json(new RegisterDocumentRequestDto(BuiltInRegistrationJournals.Internal)),
            ("PUT", "/api/v1/documents/{id}/registration") => Json(new RegistrationFactsRequestDto(Summary: Taken)),
            ("PUT", "/api/v1/letterheads/{id}") => Json(new UpdateLetterheadRequestDto(Taken, LetterheadKind.General, LetterheadLayout.Centered, true, false, "1")),
            ("PUT", "/api/v1/document-templates/{id}") => Form([("Name", Taken), ("IsActive", "false")]),
            ("PUT", "/api/v1/case-files/{id}") => Json(new UpdateCaseFileRequestDto(2026, "TAKEN", Taken, fund.UnitId, CaseRetentionKind.Years, 5, null, null, "1")),
            ("POST", "/api/v1/case-files/{id}/holds") => Json(new LegalHoldRequestDto(Taken)),
            ("PUT", "/api/v1/documents/{id}/case-file") => Json(new FileDocumentRequestDto(fund.CaseFileId)),
            ("POST", "/api/v1/documents/{id}/legal-holds") => Json(new LegalHoldRequestDto(Taken)),
            ("POST", "/api/v1/destruction-acts/{id}/approvals") => Json(new DestructionApprovalRequestDto(DestructionApprover.Head)),
            ("POST", "/api/v1/destruction-acts/{id}/refusal") => Json(new DestructionRefusalRequestDto(Taken)),
            ("POST", "/api/v1/destruction-acts/{id}/execution") => Json(new DestructionExecutionRequestDto("2026/1")),
            ("PUT", "/api/v1/appeals/{id}/assignment") => Json(new AppealAssignmentRequestDto(fund.UnitId, fund.EmployeeId, false, Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/extension") => Json(new AppealExtensionRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(40), Taken, DateOnly.FromDateTime(DateTime.UtcNow), null, Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/shortening") => Json(new AppealShorteningRequestDto(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Taken, 1)),
            ("PUT", "/api/v1/appeals/{id}/return-plan") => Json(new AppealReturnPlanRequestDto(AppealReturnReason.Improper, 1)),
            ("POST", "/api/v1/appeals/{id}/return") => Json(new AppealReturnRequestDto(AppealReturnReason.Improper, DateOnly.FromDateTime(DateTime.UtcNow), Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/set-aside") => Json(new AppealSettingAsideRequestDto(AppealSetAsideReason.LateComplaint, null, Taken, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow), Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/redirection") => Json(new AppealRedirectionRequestDto(Taken, DateOnly.FromDateTime(DateTime.UtcNow), DateOnly.FromDateTime(DateTime.UtcNow), Taken, 1)),
            ("PUT", "/api/v1/appeals/{id}/answer") => Json(new AppealDocumentRequestDto(fund.DocumentId, 1)),
            ("POST", "/api/v1/appeals/{id}/closing") => Json(new AppealClosingRequestDto(AppealOutcome.Satisfied, DateOnly.FromDateTime(DateTime.UtcNow), Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/reopening") => Json(new AppealReopeningRequestDto(Taken, 1)),
            ("POST", "/api/v1/appeals/{id}/erasure") => Json(new AppealErasureRequestDto(1)),
            ("POST", "/api/v1/appeals/{id}/files") => Json(new AppealDocumentRequestDto(fund.DocumentId, 1)),
            ("PUT", "/api/v1/appeal-topics/{id}") => Json(new AppealTopicRequestDto(Taken, 10, true)),
            ("PUT", "/api/v1/non-working-days/{id}") => Json(new NonWorkingDayRequestDto(DateOnly.FromDateTime(DateTime.UtcNow), Taken)),
            ("PUT", "/api/v1/counterparties/{id}") => Json(new UpdateCounterpartyRequestDto(CounterpartyKind.Individual, Taken, null, null, null, null, null, "1")),
            ("PUT", "/api/v1/counterparties/{id}/status") => Json(new CounterpartyStatusRequestDto(false)),
            ("PUT", "/api/v1/saved-routes/{id}") => Json(new UpdateSavedRouteRequestDto(Taken, false, null, null, null, [SignedBy(fund.EmployeeId)], "1")),
            ("PUT", "/api/v1/signer-groups/{id}") => Json(new UpdateSignerGroupRequestDto(Taken, [fund.EmployeeId], "1")),
            ("POST", "/api/v1/members/{memberId}/absences") => Json(new AbsenceRequestDto(fund.EmployeeId, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Taken)),
            ("POST", "/api/v1/documents/{id}/signatures") => Form(
                [("Format", nameof(SignatureFormat.CAdES)), ("Packaging", nameof(SignaturePackaging.Detached)), ("KeyMedia", nameof(KeyMediaType.File))],
                new UploadedFile("signature", "taken.p7s", [0x30, 0x03, 0x02, 0x01, 0x00], "application/pkcs7-signature")),
            ("POST", "/api/v1/chats/{id}/messages") => Form([("ClientId", Guid.NewGuid().ToString()), ("Body", $"<p>{Taken}</p>")]),
            ("PUT", "/api/v1/chats/{id}/messages/{messageId}") => Json(new ChatMessageRequestDto($"<p>{Taken}</p>")),
            ("POST", "/api/v1/chats/{id}/members") => Json(new ChatMembersRequestDto([fund.EmployeeId])),
            ("POST", "/api/v1/chats/{id}/forward") => Json(new ForwardChatMessagesRequestDto(fund.ChatId, [fund.MessageId])),
            ("PUT", "/api/v1/chats/{id}/read") => Json(new ChatReadRequestDto(1)),
            ("PUT", "/api/v1/chats/{id}/title") => Json(new ChatTitleRequestDto(Taken)),
            ("PUT", "/api/v1/organization-units/{id}") => Json(new UpdateUnitRequestDto("FUND-PROJ", Taken, null, fund.UnitTypeId, fund.RootId, 1, true, "1")),
            ("PUT", "/api/v1/users/{id}") => Json(new UpdateUserRequestDto("taken@odc.local", Taken, Taken, null, null, [new PositionInputDto(fund.UnitId, fund.RoleId, null, true)], [], [], "1")),
            ("PUT", "/api/v1/users/{id}/status") => Json(new UserStatusRequestDto(false)),
            ("PUT", "/api/v1/tickets/{id}/assignee") => Json(new TicketAssigneeRequestDto(null)),
            ("PUT", "/api/v1/tickets/{id}/status") => Json(new TicketStatusRequestDto(TicketStatus.Closed)),
            ("PUT", "/api/v1/tickets/{id}/classification") => Json(new TicketClassificationRequestDto(TicketCategory.Other, TicketPriority.Low)),
            ("POST", "/api/v1/tickets/{id}/messages") => Form([("Body", Taken)]),
            ("POST", "/api/v1/integrations/scim-connections/{id}/token") => Json(new ScimTokenRequestDto(30)),
            ("PUT", "/api/v1/integrations/webhooks/{id}") => Json(new UpdateWebhookRequestDto(Taken, "https://hooks.example.test/taken", [WebhookEvents.Signed], true, "1")),
            _ => null,
        };
    }

    /// <summary>
    /// The particulars of a case kept for five years.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="title">The title.</param>
    /// <param name="unit">The unit that keeps it.</param>
    /// <returns>The particulars.</returns>
    private static CaseFileRequestDto CaseOf(string index, string title, Guid unit) => new(2026, index, title, unit, CaseRetentionKind.Years, 5, null, null);

    /// <summary>
    /// A stage of a route with one signer.
    /// </summary>
    /// <param name="signer">The signer.</param>
    /// <returns>The stage.</returns>
    private static RouteStageInputDto SignedBy(Guid signer) => new() { Participants = [new() { UserId = signer, Role = ParticipantRole.Sign }] };

    /// <summary>
    /// The responsible person of a resolution.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>Their part.</returns>
    private static ResolutionPersonDto LedBy(Guid person) => new(person, ResolutionPart.Responsible);

    /// <summary>
    /// A JSON body.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The factory.</returns>
    private static Func<HttpContent> Json(object value) => () => JsonContent.Create(value, options: ApiClient.Json);

    /// <summary>
    /// A form body.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="files">The files.</param>
    /// <returns>The factory.</returns>
    private static Func<HttpContent> Form((string Name, string Value)[] fields, params UploadedFile[] files) => () =>
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        foreach (var file in files)
        {
            form.Add(TestFiles.Part(file.Content, file.MediaType), file.Field, file.FileName);
        }

        return form;
    };

    /// <summary>
    /// The problem code of an answer's body, if it has one.
    /// </summary>
    /// <param name="text">The body.</param>
    /// <returns>The code, or an empty text.</returns>
    private static string CodeOf(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("code", out var code) ? code.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Reads an address as text (whatever the status).
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The address.</param>
    /// <returns>The body.</returns>
    private static async Task<string> TextAsync(ApiClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return await response.Content.ReadAsStringAsync(Token);
    }

    /// <summary>
    /// A plain employee's position in the fund's projects unit, for the administrator's form.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <returns>The position.</returns>
    private static async Task<PositionInputDto> FundPositionAsync(ApiClient admin)
    {
        var units = await admin.GetAsync<List<UnitOptionDto>>("/o/FUND/api/v1/users/units");
        var roles = await admin.GetAsync<List<RoleOptionDto>>("/o/FUND/api/v1/users/roles");
        return new PositionInputDto(units.Single(static u => u.Code == "FUND-PROJ").Id, roles.Single(static r => r.Code == SystemRoles.Employee).Id, "Працівник", IsPrimary: true);
    }

    /// <summary>
    /// A route parameter with its constraint (<c>{id:guid}</c>).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\{(\w+)(?::[^}]*)?\}")]
    private static partial Regex Parameter();

    /// <summary>
    /// Orders an import of the fund's head, giving up the earlier unfinished ones first: a person has only a few at once.
    /// </summary>
    /// <param name="head">The fund's head.</param>
    /// <returns>The job.</returns>
    private static async Task<Guid> OrderImportAsync(ApiClient head)
    {
        var earlier = await head.GetAsync<PagedResult<JobDto>>("/api/v1/jobs?PageSize=100");
        foreach (var unfinished in earlier.Items.Where(static j => j.CanCancel))
        {
            using var removed = await head.DeleteAsync($"/api/v1/jobs/{unfinished.Id}");
            await ApiClient.ExpectAsync(removed, HttpStatusCode.NoContent);
        }

        // The check happens in the background; the matrix needs only a job that is the fund's.
        using var ordered = await head.SendFormAsync(HttpMethod.Post, "/api/v1/imports/documents.counterparties", [], new UploadedFile("file", "counterparties.xlsx", [0x50, 0x4B, 0x03, 0x04], "application/octet-stream"));
        await ApiClient.ExpectAsync(ordered, HttpStatusCode.Accepted);
        return (await ordered.Content.ReadFromJsonAsync<JobDto>(ApiClient.Json, Token))!.Id;
    }

    /// <summary>
    /// The refusal a request of the body tests is due (review R7-Q02): the 403 of the endpoint's permission policy
    /// (code <c>permission_required</c>) when the person lacks a permission it names where the request lands, else the
    /// handler's own refusal of the identifier.
    /// </summary>
    /// <param name="client">The person's browser.</param>
    /// <param name="prefix">The organization's address prefix (<c>/o/CODE</c>) or nothing.</param>
    /// <param name="method">The method.</param>
    /// <param name="route">The route template (<see cref="TemplateOf"/>).</param>
    /// <param name="handler">The handler's refusal.</param>
    /// <returns>The refusal due.</returns>
    private async Task<Refusal> DueAsync(ApiClient client, string prefix, string method, string route, Refusal handler)
    {
        var held = await PermissionsAtAsync(client, prefix);
        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(e => TemplateOf(e) == route && (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(method, StringComparer.Ordinal) ?? false));
        return endpoint.Metadata.GetOrderedMetadata<RequirePermissionAttribute>().Any(a => !a.Permissions.Any(held.Contains)) ? Refusal.PermissionRequired : handler;
    }

    /// <summary>
    /// Creates the fund's work: a document of its head for its employee to sign (and with it the employee's
    /// notification), a resolution on it, a shared signing route, a document type of the fund's own, a counterparty, a case of the nomenclature, a citizen's appeal, a link between two documents, a chat of the two with a message, an
    /// image of a news editor in no article yet, a request of the employee to the support, and finds a unit, the employee and an entry of the fund's audit trail.
    /// </summary>
    /// <returns>The identifiers.</returns>
    private async Task<FundWork> FundWorkAsync()
    {
        using var head = await app.Accounts.SignInAsync(Demo.FundHead);
        using var employee = await app.Accounts.SignInAsync(Demo.FundEmployee);
        using var admin = await app.Accounts.AdminAsync();
        var employeeId = employee.Context!.User!.Id;
        var document = await DocumentRegistry.SubmitAsync(head, SecretDocument, SecretDocument, employeeId);
        var resolution = await head.PostAsync<CreatedIdDto>($"/api/v1/documents/{document}/resolutions", new ResolutionRequestDto(SecretDocument, null, true, [LedBy(employeeId)]));
        var savedRoute = await head.PostAsync<CreatedIdDto>("/api/v1/saved-routes", new SavedRouteRequestDto($"Маршрут фонду {Guid.NewGuid():N}", true, null, null, null, [SignedBy(employeeId)]));
        var documentType = await head.PostAsync<CreatedIdDto>("/api/v1/document-types", new DocumentTypeRequestDto($"F{Guid.NewGuid():N}"[..12], $"Вид фонду {Guid.NewGuid():N}", null, 500, true, null, false, null, null, false, false));
        var journal = await head.PostAsync<CreatedIdDto>("/api/v1/registration-journals", new CreateRegistrationJournalRequestDto($"J{Guid.NewGuid():N}"[..12], $"Журнал фонду {Guid.NewGuid():N}", DocumentFlow.Incoming));
        using var templated = await head.SendFormAsync(HttpMethod.Post, "/api/v1/document-templates", [("Name", $"Шаблон фонду {Guid.NewGuid():N}"), ("TypeId", documentType.Id.ToString())], new UploadedFile("file", "template.docx", TestFiles.Docx("{{title}}"), "application/octet-stream"));
        var template = (await ApiClient.ReadAsync<CreatedIdDto>(templated)).Id;
        var letterhead = await head.PostAsync<CreatedIdDto>("/api/v1/letterheads", new LetterheadRequestDto($"Бланк фонду {Guid.NewGuid():N}", LetterheadKind.General, LetterheadLayout.Centered, true, false));
        var counterparty = await head.PostAsync<CreatedIdDto>("/api/v1/counterparties", new CounterpartyRequestDto(CounterpartyKind.Individual, "Контрагент фонду", null, null, null, null, null));
        var dealRoom = await head.PostAsync<CreatedIdDto>("/api/v1/deal-rooms", new CreateDealRoomRequestDto(SecretDocument));
        var signerGroup = await head.PostAsync<CreatedIdDto>("/api/v1/signer-groups", new SignerGroupRequestDto($"Група фонду {Guid.NewGuid():N}", [employeeId]));
        using var drafted = await head.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "Чернетка фонду"), ("TypeId", documentType.Id.ToString()), ("OrganizationUnitId", (await head.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0].Id.ToString()), ("Submit", "false")],
            UploadedFile.Text("file", "draft.txt", "Чернетка"));
        var draft = (await ApiClient.ReadAsync<CreatedIdDto>(drafted)).Id;
        var link = await head.PostAsync<CreatedIdDto>($"/api/v1/documents/{draft}/links", new DocumentLinkRequestDto(document, DocumentLinkKind.Related));
        using var annexed = await head.SendFormAsync(HttpMethod.Post, $"/api/v1/documents/{draft}/annexes", [("Title", "Додаток фонду")], UploadedFile.Text("file", "annex.txt", "Додаток"));
        var annex = (await ApiClient.ReadAsync<CreatedIdDto>(annexed)).Id;
        var invited = await InvitedSigners.SubmitAsync(head, "Договір фонду", SecretDocument, $"partner-{Guid.NewGuid():N}@example.com", "3000011113");
        var invitation = (await InvitedSigners.InvitationAsync(head, invited)).GetProperty("id").GetGuid();
        var chat = await head.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(employeeId));
        using var sent = await head.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{chat.Id}/messages", [("ClientId", Guid.NewGuid().ToString()), ("Body", $"<p>{SecretMessage}</p>")]);
        var message = await ApiClient.ReadAsync<ChatMessageDto>(sent);

        var notifications = await employee.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?UnreadOnly=true&PageSize=100");
        var notification = notifications.Items.First(n => n.EntityId == document);
        var root = (await app.Services.GetRequiredService<OrganizationRegistry>().FindByCodeAsync("FUND", Token))!.Id;
        var tree = await head.GetAsync<JsonElement>("/api/v1/organization-units");
        var unit = tree.EnumerateArray().Single().GetProperty("children").EnumerateArray().First(static u => u.GetProperty("code").GetString() == "FUND-PROJ");
        var caseFile = await head.PostAsync<CreatedIdDto>("/api/v1/case-files", CaseOf($"F{Guid.NewGuid():N}"[..12], "Справа фонду", unit.GetProperty("id").GetGuid()));
        var role = (await admin.GetAsync<JsonElement>("/api/v1/roles")).GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid();

        using var uploaded = await admin.SendFormAsync(HttpMethod.Post, "/o/FUND/api/v1/media", [], new UploadedFile("file", "photo.png", TestFiles.Png(), "image/png"));
        var image = await ApiClient.ReadAsync<MediaDto>(uploaded);

        using var submitted = await employee.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/tickets",
            [("Category", nameof(TicketCategory.Access)), ("Priority", nameof(TicketPriority.Normal)), ("Subject", "Доступ до кошторису"), ("Description", SecretDocument)]);
        var ticket = (await ApiClient.ReadAsync<TicketIdResponseDto>(submitted)).Id;

        var webhook = await admin.PostAsync<WebhookSecretDto>("/o/FUND/api/v1/integrations/webhooks", new WebhookRequestDto($"Вебхук фонду {Guid.NewGuid():N}", "https://hooks.example.test/fund", [WebhookEvents.Signed], IsActive: false));
        var provisioning = await admin.GetAsync<ScimOptionsDto>("/o/FUND/api/v1/integrations/scim-connections/options");
        var connection = await admin.PostAsync<ScimTokenDto>("/o/FUND/api/v1/integrations/scim-connections", new ScimConnectionRequestDto("Каталог фонду", unit.GetProperty("id").GetGuid(), provisioning.Roles[0].Id, 30));

        // A file the employee signed with the signing tool and kept in the cabinet with its copy (a detached signature).
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person("Руденко", "Віктор Андрійович", "3000144437"), now.AddDays(-1), now.AddYears(1));
        await TaxNumbers.ConfirmAsync(employee, key, now);
        var secret = Encoding.UTF8.GetBytes(SecretDocument);
        using var signedUpload = await employee.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/signing/files",
            [("Format", nameof(SignatureFormat.CAdES)), ("Packaging", nameof(SignaturePackaging.Detached))],
            new UploadedFile("signature", "a.txt.p7s", TestAuthority.Sign(key, secret, now), "application/pkcs7-signature"),
            new UploadedFile("files", "a.txt", secret, "text/plain"));
        var signedFile = (await ApiClient.ReadAsync<CreatedIdDto>(signedUpload)).Id;
        var signedFiles = await employee.GetAsync<SignedFilesDto>("/api/v1/signing/files");
        var signedOriginal = signedFiles.Files.Items.Single(f => f.Id == signedFile).Originals[0].Id;
        var appeal = await head.PostAsync<CreatedIdDto>("/api/v1/appeals", new AppealRegistrationRequestDto(
            AppealKind.Statement,
            AppealWay.Post,
            DateOnly.FromDateTime(DateTime.UtcNow),
            null,
            null,
            null,
            null,
            null,
            null,
            "Заявник фонду",
            null,
            null,
            null,
            null,
            null,
            null,
            "Звернення до фонду",
            null,
            null,
            unit.GetProperty("id").GetGuid(),
            null,
            null,
            null));

        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=FUND&Action=documents&PageSize=1");
        var auditEntry = Assert.Single(trail.Items);
        Assert.Equal("FUND", auditEntry.OrganizationCode);

        var job = await OrderImportAsync(head);

        return new FundWork(
            document,
            chat.Id,
            message.Id,
            notification.Id,
            root,
            unit.GetProperty("id").GetGuid(),
            unit.GetProperty("type").GetProperty("id").GetGuid(),
            role,
            employeeId,
            image.Id,
            ticket,
            signedFile,
            signedOriginal,
            savedRoute.Id,
            webhook.Id,
            connection.Id,
            documentType.Id,
            link.Id,
            counterparty.Id,
            annex,
            signerGroup.Id,
            template,
            resolution.Id,
            journal.Id,
            caseFile.Id,
            invitation,
            appeal.Id,
            letterhead.Id,
            auditEntry.Id,
            job,
            dealRoom.Id);
    }

    /// <summary>
    /// A request of the matrix.
    /// </summary>
    /// <param name="Method">The method.</param>
    /// <param name="Path">The address (relative to an organization's address).</param>
    /// <param name="Body">The body, or null.</param>
    /// <param name="Permissions">The permission policies of the endpoint: each needs one of its permissions.</param>
    private sealed record Attempt(HttpMethod Method, string Path, Func<HttpContent>? Body, IReadOnlyList<IReadOnlyList<string>> Permissions);

    /// <summary>
    /// A refusal a request is due (review R7-Q02): its status, its problem code and, for a refusal of the request's
    /// content, the message naming what was refused, so a 400 for another field cannot pass for a check of the
    /// identifier.
    /// </summary>
    /// <param name="Status">The status.</param>
    /// <param name="Code">The problem code.</param>
    /// <param name="Detail">The problem detail, or null when the status and code say it all.</param>
    private sealed record Refusal(HttpStatusCode Status, string Code, string? Detail = null)
    {
        /// <summary>
        /// Gets the refusal of an object that is not there for the person.
        /// </summary>
        public static Refusal NotFound { get; } = new(HttpStatusCode.NotFound, "not_found");

        /// <summary>
        /// Gets the 403 of an endpoint's permission policy, before any data is read.
        /// </summary>
        public static Refusal PermissionRequired { get; } = new(HttpStatusCode.Forbidden, "permission_required");

        /// <summary>
        /// Gets the refusal of a unit outside the person's administration scope.
        /// </summary>
        public static Refusal OutsideScope { get; } = new(HttpStatusCode.Forbidden, "forbidden");

        /// <summary>
        /// A refusal of the request's content with this message.
        /// </summary>
        /// <param name="detail">The message.</param>
        /// <returns>The refusal.</returns>
        public static Refusal Invalid(string detail) => new(HttpStatusCode.BadRequest, "validation", detail);

        /// <summary>
        /// Whether an answer is this refusal.
        /// </summary>
        /// <param name="status">The status of the answer.</param>
        /// <param name="text">The body of the answer.</param>
        /// <returns>Whether it is.</returns>
        public bool Matches(HttpStatusCode status, string text)
            => status == Status && CodeOf(text) == Code && (Detail is null || DetailOf(text) == Detail);

        /// <inheritdoc />
        public override string ToString() => $"{(int)Status} {Code}{(Detail is null ? string.Empty : $" «{Detail}»")}";
    }

    /// <summary>
    /// The fund's work the matrix aims at.
    /// </summary>
    /// <param name="DocumentId">The document.</param>
    /// <param name="ChatId">The chat.</param>
    /// <param name="MessageId">The head's message in the chat.</param>
    /// <param name="NotificationId">The employee's notification of the document.</param>
    /// <param name="RootId">The fund's root unit (the organization's identifier).</param>
    /// <param name="UnitId">A unit of the fund.</param>
    /// <param name="UnitTypeId">Its type.</param>
    /// <param name="RoleId">A role of the catalog.</param>
    /// <param name="EmployeeId">The fund's employee.</param>
    /// <param name="ImageId">An image its uploader put in no article yet.</param>
    /// <param name="TicketId">The employee's request to the support.</param>
    /// <param name="SignedFileId">A file the employee signed with the signing tool.</param>
    /// <param name="SignedOriginalId">A signed file kept beside its detached signature.</param>
    /// <param name="SavedRouteId">A shared signing route of the fund.</param>
    /// <param name="WebhookId">A webhook of the fund, switched off.</param>
    /// <param name="ScimConnectionId">A provisioning connection of the fund.</param>
    /// <param name="DocumentTypeId">A document type of the fund's own.</param>
    /// <param name="LinkId">A link between two documents of the fund.</param>
    /// <param name="CounterpartyId">A counterparty of the fund's directory.</param>
    /// <param name="AnnexId">An annex of the fund's draft.</param>
    /// <param name="SignerGroupId">A group of the fund a step of a route may be addressed to.</param>
    /// <param name="TemplateId">A template of the fund's document type.</param>
    /// <param name="ResolutionId">A resolution of the head on the document for the employee.</param>
    /// <param name="JournalId">A registration journal of the fund's own.</param>
    /// <param name="CaseFileId">A case of the fund's nomenclature.</param>
    /// <param name="InvitationId">An invitation of a person without an account to sign for the fund.</param>
    /// <param name="AppealId">A citizen's appeal registered in the unit.</param>
    /// <param name="LetterheadId">A letterhead of the fund.</param>
    /// <param name="AuditEntryId">An entry of the fund's own audit trail.</param>
    /// <param name="JobId">A background job of the fund's head.</param>
    /// <param name="DealRoomId">A deal room led by the fund's head.</param>
    private sealed record FundWork(
        Guid DocumentId,
        Guid ChatId,
        Guid MessageId,
        Guid NotificationId,
        Guid RootId,
        Guid UnitId,
        Guid UnitTypeId,
        Guid RoleId,
        Guid EmployeeId,
        Guid ImageId,
        Guid TicketId,
        Guid SignedFileId,
        Guid SignedOriginalId,
        Guid SavedRouteId,
        Guid WebhookId,
        Guid ScimConnectionId,
        Guid DocumentTypeId,
        Guid LinkId,
        Guid CounterpartyId,
        Guid AnnexId,
        Guid SignerGroupId,
        Guid TemplateId,
        Guid ResolutionId,
        Guid JournalId,
        Guid CaseFileId,
        Guid InvitationId,
        Guid AppealId,
        Guid LetterheadId,
        Guid AuditEntryId,
        Guid JobId,
        Guid DealRoomId);
}
