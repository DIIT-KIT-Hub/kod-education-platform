using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.RegisterDocument;
using ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Queries.ListJournalEntries;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Registration;

/// <summary>
/// The common steps of the registration tests: incoming documents, registrations by hand and the books.
/// </summary>
public abstract class RegistrationTestBase : DocumentCardTestBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegistrationTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected RegistrationTestBase(PostgresDatabase database)
        : base(database)
    {
    }

    /// <summary>
    /// A letter of a correspondent that is not in the directory.
    /// </summary>
    /// <param name="number">The number the correspondent gave it.</param>
    /// <param name="from">The correspondent.</param>
    /// <returns>The facts.</returns>
    internal static RegistrationFacts Letter(string number, string from = "ТОВ «Промінь»")
        => new(CorrespondentName: from, CorrespondentNumber: number, CorrespondentDate: new DateOnly(2026, 10, 19), Way: CorrespondenceWay.Post, Summary: $"Про постачання {number}");

    /// <summary>
    /// The registration of a received document of the HR division.
    /// </summary>
    /// <param name="facts">What the registrar writes.</param>
    /// <param name="journal">The journal (the built-in one of incoming documents by default).</param>
    /// <returns>The command.</returns>
    internal RegisterIncomingDocumentCommand Incoming(RegistrationFacts facts, Guid? journal = null)
        => new("Лист про постачання", BuiltInDocumentTypes.Letter, World.World.AHr.Id, journal ?? BuiltInRegistrationJournals.Incoming, facts, [], [], Upload("letter.pdf"));

    /// <summary>
    /// Registers a received document as the registrar of A.
    /// </summary>
    /// <param name="number">The number the correspondent gave it.</param>
    /// <returns>The document.</returns>
    internal async Task<Guid> ReceiveAsync(string number)
        => (await Member(World.RegistrarA).SendAsync(Incoming(Letter(number)))).Ok();

    /// <summary>
    /// Registers a document in a journal as the registrar of A.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="facts">What the registrar writes.</param>
    /// <returns>The result.</returns>
    internal Task<Result> TakeInAsync(Guid document, Guid journal, RegistrationFacts? facts = null)
        => Member(World.RegistrarA).SendAsync(new RegisterDocumentCommand(document, journal, facts ?? new RegistrationFacts(), null));

    /// <summary>
    /// Reads the book of a journal in its order.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="filter">The filter.</param>
    /// <returns>The page.</returns>
    internal async Task<PagedResult<JournalEntryDto>> ReadAsync(User reader, Guid journal, JournalFilterDto? filter = null)
        => (await Member(reader).SendAsync(new ListJournalEntriesQuery(journal, filter ?? new JournalFilterDto { Descending = false }))).Ok();

    /// <summary>
    /// Creates a journal as the registrar of A.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="flow">The kind of documents.</param>
    /// <param name="units">The units it is limited to.</param>
    /// <returns>The journal.</returns>
    internal async Task<Guid> OpenJournalAsync(string code, DocumentFlow flow, params Guid[] units)
        => (await Member(World.RegistrarA).SendAsync(new CreateRegistrationJournalCommand(code, $"Журнал {code}", flow, new RegistrationJournalSettingsDto(null, 100, true, units)))).Ok();

    /// <summary>
    /// Has the orders numbered when they are registered.
    /// </summary>
    /// <param name="journal">The journal the end of the route registers them in, if any.</param>
    /// <returns>A task.</returns>
    internal async Task NumberOnRegistrationAsync(Guid? journal)
    {
        var saved = await Member(World.RegistrarA).SendAsync(new UpdateDocumentTypeCommand(
            BuiltInDocumentTypes.Order,
            "Вид",
            new DocumentTypeSettings(null, 10, true, null, false, null, [], DocumentNumbering.OnRegistration, journal)));
        Assert.True(saved.IsSuccess, saved.Error?.Message);
    }
}
