using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace ODC.ArchitectureTests.Api;

/// <summary>
/// The REST API table of <c>docs/API.md</c> is generated from the endpoints of the real pipeline, so it cannot drift from
/// the code: a changed endpoint fails this test until the table is written again
/// (<c>ODC_UPDATE_DOCS=1</c> makes the test rewrite it).
/// </summary>
public sealed partial class ApiReferenceTests : IAsyncDisposable
{
    /// <summary>
    /// The marker before the generated table.
    /// </summary>
    private const string Start = "<!-- api-table:start -->";

    /// <summary>
    /// The marker after the generated table.
    /// </summary>
    private const string End = "<!-- api-table:end -->";

    /// <summary>
    /// The base path of the API (left out of the addresses in the table).
    /// </summary>
    private const string BasePath = "/api/v1";

    /// <summary>
    /// The sections of the table in their order: the endpoints' OpenAPI tag and its Ukrainian title.
    /// </summary>
    private static readonly (string Tag, string Title)[] Sections =
    [
        ("Auth", "Вхід і сеанс"),
        ("AccountActivation", "Активація облікового запису"),
        ("SignInProviders", "Постачальники входу"),
        ("Dashboard", "Головна"),
        ("Documents", "Документи"),
        ("DocumentTypes", "Види документів"),
        ("DocumentPacks", "Готові набори видів документів"),
        ("SavedRoutes", "Збережені маршрути"),
        ("DocumentTemplates", "Шаблони документів"),
        ("Letterheads", "Бланки"),
        ("SignerGroups", "Групи підписантів"),
        ("Absences", "Відсутності та заміщення"),
        ("DocumentReassignments", "Передавання документів"),
        ("Counterparties", "Контрагенти"),
        ("Contracts", "Договори"),
        ("Seals", "Печатка організації"),
        ("Acquaintance", "Ознайомлення з документами"),
        ("Resolutions", "Доручення"),
        ("RegistrationJournals", "Журнали реєстрації"),
        ("IncomingDocuments", "Вхідні документи"),
        ("CaseFiles", "Справи та номенклатура"),
        ("Appeals", "Звернення громадян"),
        ("DealRooms", "Угоди"),
        ("External signing", "Підписання запрошеною особою"),
        ("Signing", "Підпис"),
        ("News", "Новини"),
        ("NewsDiscussion", "Обговорення новин"),
        ("Media", "Зображення"),
        ("Chats", "Чати"),
        ("Tickets", "Звернення"),
        ("Notifications", "Сповіщення"),
        ("OrganizationUnits", "Структура"),
        ("UnitTypes", "Типи підрозділів"),
        ("Organizations", "Організації"),
        ("Backups", "Резервні копії"),
        ("Maintenance", "Обслуговування"),
        ("Users", "Користувачі"),
        ("UserImports", "Імпорт користувачів"),
        ("UserExports", "Експорт користувачів"),
        ("Roles", "Ролі"),
        ("Permissions", "Дозволи"),
        ("Profile", "Профіль"),
        ("AuditEntries", "Журнал аудиту"),
        ("ApiKeys", "Ключі доступу до API"),
        ("Exchange", "Файли та імпорт"),
        ("Webhooks", "Вебхуки"),
        ("Mcp", "Сервер MCP"),
        ("ScimConnections", "З'єднання SCIM"),
        ("Scim", "Протокол SCIM 2.0"),
    ];

    /// <summary>
    /// The order of the methods in a row.
    /// </summary>
    private static readonly string[] MethodOrder = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void The_api_document_lists_every_endpoint_of_the_api()
    {
        var path = Path.Combine(RepositoryRoot(), "docs", "API.md");
        var readme = File.ReadAllText(path);
        var start = readme.IndexOf(Start, StringComparison.Ordinal);
        var end = readme.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"docs/API.md has no {Start} … {End} block.");

        var newLine = readme.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var current = readme[(start + Start.Length)..end];
        var table = Table(newLine);
        if (current != table && Environment.GetEnvironmentVariable("ODC_UPDATE_DOCS") == "1")
        {
            File.WriteAllText(path, readme[..(start + Start.Length)] + table + readme[end..]);
            return;
        }

        Assert.True(
            current == table,
            "The REST API table of docs/API.md differs from the endpoints. Write it again: set ODC_UPDATE_DOCS=1 and run "
            + "dotnet test tests/ODC.ArchitectureTests -c <your configuration> --no-build -- --filter-class ODC.ArchitectureTests.Api.ApiReferenceTests");
    }

    /// <summary>
    /// Finds the repository root (the folder with the solution file).
    /// </summary>
    /// <returns>The path.</returns>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OrganizationalDocumentsCabinet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    /// <summary>
    /// Matches a route parameter with its constraints (<c>{id:guid}</c>).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\{([^:}]+):[^}]+\}")]
    private static partial Regex Constrained();

    /// <summary>
    /// Builds the table: a section per tag, a row per address with its methods.
    /// </summary>
    /// <param name="newLine">The line break of the document.</param>
    /// <returns>The Markdown between the markers.</returns>
    private string Table(string newLine)
    {
        var endpoints = (
            from endpoint in _pipeline.Endpoints()
            let route = "/" + endpoint.RoutePattern.RawText!.Trim('/')
            where route.StartsWith(BasePath + "/", StringComparison.Ordinal) && !route.StartsWith(BasePath + "/live", StringComparison.Ordinal)
            from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []
            select new
            {
                Tag = endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags is [var tag, ..] ? tag : "(none)",
                Address = Constrained().Replace(route[BasePath.Length..], "{$1}"),
                Method = method,
                Anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null,
            }).ToList();

        var known = Sections.Select(static s => s.Tag).ToHashSet();
        var unknown = endpoints.Where(e => !known.Contains(e.Tag)).Select(static e => $"{e.Tag} {e.Method} {e.Address}").ToList();
        Assert.True(unknown.Count == 0, $"Tag these endpoints or give their tags a title in {nameof(Sections)}: {string.Join(", ", unknown)}");

        var text = new StringBuilder(newLine);
        foreach (var (tag, title) in Sections)
        {
            var rows = endpoints.Where(e => e.Tag == tag).GroupBy(static e => e.Address).OrderBy(static g => g.Key, StringComparer.Ordinal).ToList();
            if (rows.Count == 0)
            {
                continue;
            }

            text.Append(newLine).Append("## ").Append(title).Append(newLine).Append(newLine)
                .Append("| Адреса | Методи |").Append(newLine)
                .Append("| --- | --- |").Append(newLine);
            foreach (var row in rows)
            {
                var methods = row
                    .OrderBy(static e => Array.IndexOf(MethodOrder, e.Method) is var i and >= 0 ? i : MethodOrder.Length)
                    .ThenBy(static e => e.Method, StringComparer.Ordinal)
                    .Select(static e => e.Anonymous ? $"`{e.Method}` (без входу)" : $"`{e.Method}`");
                text.Append("| `").Append(row.Key.Replace("|", "\\|", StringComparison.Ordinal)).Append("` | ")
                    .AppendJoin(", ", methods).Append(" |").Append(newLine);
            }
        }

        return text.Append(newLine).ToString();
    }
}
