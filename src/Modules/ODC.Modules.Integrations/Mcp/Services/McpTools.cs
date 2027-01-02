using System.Text.Json.Nodes;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The tools of the MCP server (scoped). Each is a query of the module Documents run as the key's owner through the whole
/// pipeline, so a tool sees nothing the same key could not read by the API; nothing here changes the cabinet. No tool returns
/// a file, a comment or the reason of a refusal.
/// </summary>
internal sealed class McpTools
{
    /// <summary>
    /// The most rows of a page.
    /// </summary>
    public const int MaxRows = 50;

    /// <summary>The parameter with a document.</summary>
    private const string Id = "id";

    /// <summary>The parameter with the number of a page.</summary>
    private const string Page = "page";

    /// <summary>
    /// The current user: the owner with the permissions the key leaves them.
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// Reads the documents.
    /// </summary>
    private readonly IDocumentReader _documents;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpTools"/> class.
    /// </summary>
    /// <param name="documents">Reads the documents.</param>
    /// <param name="currentUser">The current user.</param>
    public McpTools(IDocumentReader documents, ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(documents);
        _documents = documents;
        _currentUser = currentUser;
        var document = new McpParameter(Id, McpParameterKind.Id, "The identifier of the document, as list_documents returns it.") { IsRequired = true };
        var page = new McpParameter(Page, McpParameterKind.Number, $"The page, from 1. A page has at most {MaxRows} rows.") { Maximum = PageRequest.MaxPage };
        var roles = string.Join(", ", documents.Roles);
        var states = string.Join(", ", documents.ParticipantStates);
        var events = string.Join(", ", documents.EventTypes);
        All =
        [
            new McpTool(
                "list_documents",
                "List documents",
                "Lists the documents the key's owner can see, the most recently created first: number, title, type, status, author, unit, dates and tags. "
                + $"While a document waits for the owner, awaitedRole says what is asked of them ({roles}) and dueAt the deadline of that step, if it has one. "
                + "Without a scope or the Archived status, archived documents are left out.",
                Permissions.Documents.View,
                [
                    new McpParameter("scope", McpParameterKind.Choice, "Which documents: all accessible ones, those waiting for the owner, written by the owner, with the owner on the route, signed by the owner, or the archive.") { Choices = documents.Scopes },
                    new McpParameter("status", McpParameterKind.Choice, "The state of the document.") { Choices = documents.Statuses },
                    new McpParameter("typeId", McpParameterKind.Id, "The identifier of a document type from list_document_types."),
                    new McpParameter("search", McpParameterKind.Text, "A part of the title or of the registration number."),
                    new McpParameter("createdFrom", McpParameterKind.Date, "Created on this day or later (createdAt), yyyy-MM-dd, a day of Kyiv time."),
                    new McpParameter("createdTo", McpParameterKind.Date, "Created on this day or earlier (createdAt), yyyy-MM-dd, a day of Kyiv time."),
                    page,
                    new McpParameter("pageSize", McpParameterKind.Number, "How many rows a page has.") { Maximum = MaxRows },
                ],
                ListDocumentsAsync),
            new McpTool(
                "list_awaiting_me",
                "List documents waiting for me",
                $"Lists the documents that wait for the key's owner now, the most recently created first, with what is asked of them (awaitedRole: {roles}) and the deadline of that step (dueAt; left out when the step has none). "
                + "Acting on them is possible only in the cabinet itself.",
                Permissions.Documents.View,
                [page],
                ListAwaitingAsync),
            new McpTool(
                "get_document",
                "Get a document",
                "Returns the facts of one document: number, title, type, status, the stages of its route with people, roles, states and deadlines, who signed, when and in what format, tags and linked documents. "
                + $"A participant's role is one of {roles}; their state one of {states}. Pending means they have not acted yet: it is their turn only while their stage is the current one (isCurrent). "
                + "Superseded means somebody else acted on a step addressed to several people. isMe marks the key's owner among the participants. The content of the file is not returned.",
                Permissions.Documents.View,
                [document],
                async (arguments, cancellationToken) => ToAnswer(await documents.GetAsync(IdOf(arguments), cancellationToken))),
            new McpTool(
                "get_document_history",
                "Get the history of a document",
                $"Lists what happened to a document, the newest first: the event (type: {events}), when and who. "
                + "isWhole is false when the owner takes part in the route without seeing the whole document's past: they are then told only of the sendings, the decisions and the end since they were put on the route. "
                + "isTruncated is true when the earliest events were left out because there are too many.",
                Permissions.Documents.View,
                [document, page],
                GetHistoryAsync),
            new McpTool(
                "get_verification",
                "Get the signature evidence of a document",
                "Returns the stored evidence of a document's signatures: the SHA-256 of the file, the signers, the times and their source, the certificates' issuers and serial numbers. "
                + "A document nobody has signed yet answers the file's facts with empty lists. It verifies nothing again.",
                Permissions.Documents.View,
                [document],
                async (arguments, cancellationToken) => ToAnswer(await documents.GetVerificationAsync(IdOf(arguments), cancellationToken))),
            new McpTool(
                "list_document_types",
                "List document types",
                "Lists the types of documents of the organization: identifiers and names.",
                Permissions.Documents.View,
                [page],
                async (arguments, cancellationToken) => ToPage(await documents.ListTypesAsync(cancellationToken), arguments)),
            new McpTool(
                "list_saved_routes",
                "List saved routes",
                "Lists the saved signing routes offered to the key's owner: identifiers and names.",
                Permissions.Documents.Create,
                [page],
                async (arguments, cancellationToken) => ToPage(await documents.ListSavedRoutesAsync(cancellationToken), arguments)),
        ];
    }

    /// <summary>
    /// Gets every tool.
    /// </summary>
    public IReadOnlyList<McpTool> All { get; }

    /// <summary>
    /// Whether the key may use a tool: it has the scope of what the tool reads, and its owner still has the permission.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <returns>The result.</returns>
    public bool IsOpen(McpTool tool) => _currentUser.Has(tool.Permission);

    /// <summary>
    /// The document a call names.
    /// </summary>
    /// <param name="arguments">The arguments; the parameter is required.</param>
    /// <returns>The identifier.</returns>
    private static Guid IdOf(McpArguments arguments) => arguments.Value<Guid>(Id).GetValueOrDefault();

    /// <summary>
    /// The answer with what was read, or the refusal.
    /// </summary>
    /// <typeparam name="T">What was read.</typeparam>
    /// <param name="read">The outcome.</param>
    /// <returns>The answer.</returns>
    private static Result<JsonObject> ToAnswer<T>(Result<T> read)
    {
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        return McpJson.ToObject(read.Value);
    }

    /// <summary>
    /// The page of a short list a call asks for.
    /// </summary>
    /// <typeparam name="T">The rows.</typeparam>
    /// <param name="rows">The whole list.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The page as JSON.</returns>
    private static Result<JsonObject> ToPage<T>(IReadOnlyList<T> rows, McpArguments arguments)
    {
        var page = arguments.Value<int>(Page) ?? 1;
        return McpJson.ToObject(new McpPage<T>([.. rows.Skip((page - 1) * MaxRows).Take(MaxRows)], page, MaxRows, rows.Count));
    }

    /// <summary>
    /// Reads the register.
    /// </summary>
    /// <param name="arguments">The filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents.</returns>
    private Task<Result<JsonObject>> ListDocumentsAsync(McpArguments arguments, CancellationToken cancellationToken)
        => ListAsync(
            new DocumentFilterDto(
                arguments.Text("scope"),
                arguments.Text("status"),
                arguments.Value<Guid>("typeId"),
                arguments.Text("search"),
                arguments.Value<DateOnly>("createdFrom"),
                arguments.Value<DateOnly>("createdTo"),
                arguments.Value<int>(Page) ?? 1,
                arguments.Value<int>("pageSize") ?? PageRequest.DefaultPageSize),
            cancellationToken);

    /// <summary>
    /// Reads the documents that wait for the owner.
    /// </summary>
    /// <param name="arguments">The page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents that wait.</returns>
    private Task<Result<JsonObject>> ListAwaitingAsync(McpArguments arguments, CancellationToken cancellationToken)
        => ListAsync(new DocumentFilterDto("AwaitingMe", null, null, null, null, null, arguments.Value<int>(Page) ?? 1, MaxRows), cancellationToken);

    /// <summary>
    /// Reads a page of the register.
    /// </summary>
    /// <param name="filter">What is asked for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private async Task<Result<JsonObject>> ListAsync(DocumentFilterDto filter, CancellationToken cancellationToken)
    {
        var read = await _documents.ListAsync(filter, cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var page = read.Value;
        return McpJson.ToObject(new McpPage<DocumentSummaryDto>(page.Items, page.Page, page.PageSize, page.TotalCount));
    }

    /// <summary>
    /// Reads a page of a document's history.
    /// </summary>
    /// <param name="arguments">The document and the page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The events, with whether they are all there is to tell.</returns>
    private async Task<Result<JsonObject>> GetHistoryAsync(McpArguments arguments, CancellationToken cancellationToken)
    {
        var read = await _documents.GetHistoryAsync(IdOf(arguments), cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var answer = ToPage(read.Value.Events, arguments);
        if (answer.IsSuccess)
        {
            answer.Value["isWhole"] = read.Value.IsWhole;
            answer.Value["isTruncated"] = read.Value.IsTruncated;
        }

        return answer;
    }
}
