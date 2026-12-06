using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Commands.RecordFilesSigned;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The journal of the file signing tool: only names and parameters reach the server.
/// </summary>
public sealed class SigningJournalTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SigningJournalTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public SigningJournalTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Signed_files_are_journaled_by_name_without_paths_with_the_parameters_only()
    {
        var result = await As(_world.Admin).SendAsync(new RecordFilesSignedCommand(
            ["C:\\Users\\me\\Desktop\\contract.pdf", " act.docx ", "  ", "re\u0000port\n.xlsx"],
            SignatureFormat.CAdES,
            " B-LT "));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.FilesSigned, entry.Action);
        Assert.Equal("contract.pdf, act.docx, report.xlsx: CAdES B-LT", entry.Details);
    }

    [Fact]
    public async Task A_level_outside_the_known_list_or_an_unknown_format_is_refused()
    {
        var admin = As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new RecordFilesSignedCommand(["a.pdf"], SignatureFormat.CAdES, "<script>alert(1);</script>"))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new RecordFilesSignedCommand(["a.pdf"], (SignatureFormat)42, null))).Failure());
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_journal_entry_without_a_level_has_the_format_only()
    {
        Assert.True((await As(_world.Admin).SendAsync(new RecordFilesSignedCommand(["a.txt"], SignatureFormat.XAdES, null))).IsSuccess);

        Assert.Equal("a.txt: XAdES", Assert.Single(_audit.Entries).Details);
    }

    [Fact]
    public async Task Overlong_names_are_cut_to_255_characters()
    {
        var name = new string('я', 300) + ".pdf";

        Assert.True((await As(_world.Admin).SendAsync(new RecordFilesSignedCommand([name], SignatureFormat.PAdES, null))).IsSuccess);

        Assert.StartsWith(new string('я', 255) + ": ", Assert.Single(_audit.Entries).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_or_too_long_list_of_files_is_refused()
    {
        var admin = As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new RecordFilesSignedCommand([" "], SignatureFormat.CAdES, null))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new RecordFilesSignedCommand([.. Enumerable.Range(0, 51).Select(static i => $"{i}.pdf")], SignatureFormat.CAdES, null))).Failure());
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Only_users_of_the_signing_tool_journal_signed_files()
    {
        var result = await As(_world.EmployeeA).SendAsync(new RecordFilesSignedCommand(["a.pdf"], SignatureFormat.CAdES, null));

        Assert.Equal(ErrorType.Forbidden, result.Failure());
    }

    /// <summary>
    /// The services of a user with the recorded audit.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, _audit.Register);
}
