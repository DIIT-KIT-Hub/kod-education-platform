using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// A document compared with its contract and with the other documents of its counterparty, by what people entered.
/// </summary>
public sealed class DocumentCheckTests : ContractTestBase, IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The fields whose meaning the cabinet knows.
    /// </summary>
    private static readonly DocumentFieldDefinition[] Fields =
    [
        new("number", "Номер постачальника", DocumentFieldKind.Text, false, 60, [], DocumentFieldMeaning.Number),
        new("day", "Дата постачальника", DocumentFieldKind.Date, false, null, [], DocumentFieldMeaning.Date),
        new("amount", "Сума", DocumentFieldKind.Number, false, null, [], DocumentFieldMeaning.Amount),
        new("currency", "Валюта", DocumentFieldKind.Text, false, 10, [], DocumentFieldMeaning.Currency),
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentCheckTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public DocumentCheckTests(PostgresDatabase database)
        : base(database)
        => World.Configure = static services =>
        {
            services.AddMetrics();
            services.TryAddSingleton<OdcMetrics>();
            services.AddSingleton<ITextRecognizer, NoRecognizer>();
        };

    [Fact]
    public async Task The_acts_of_a_contract_are_added_up_against_its_amount()
    {
        var type = await TypeAsync();
        var contract = await ContractAsync();
        var first = await ActAsync(type, contract, "1", "600");

        var one = Assert.Single((await ChecksAsync(first)).Contracts);
        Assert.Equal((contract, ContractAmountOutcome.Within, 600m, 1000m), (one.ContractId, one.Amount, one.Total!.Value, one.ContractAmount!.Value));

        var second = await ActAsync(type, contract, "2", "400.01");
        var both = Assert.Single((await ChecksAsync(second)).Contracts);
        Assert.Equal((ContractAmountOutcome.Exceeds, 1000.01m, "UAH"), (both.Amount, both.Total!.Value, both.Currency));

        var empty = await ActAsync(type, contract, "3", null);
        Assert.Equal((ContractAmountOutcome.NoAmount, (decimal?)null), ((await ChecksAsync(empty)).Contracts[0].Amount, (await ChecksAsync(empty)).Contracts[0].Total));
    }

    [Fact]
    public async Task The_same_number_of_one_counterparty_is_a_possible_duplicate()
    {
        var type = await TypeAsync();
        var supplier = (await Member(World.RegistrarA).SendAsync(new CreateCounterpartyCommand(new CounterpartyData(CounterpartyKind.LegalEntity, "ТОВ «Промінь»", null, CaptureSamples.Supplier, null, null, [])))).Ok();
        var first = await ActAsync(type, null, "15-А", "600", supplier);
        _ = await ActAsync(type, null, "16", "600", supplier);
        _ = await ActAsync(type, null, "15-А", "600");
        var same = await ActAsync(type, null, "15-а", "600", supplier);
        var other = await ActAsync(type, null, "15-А", "700", supplier);

        Assert.Equal([(first, true), (other, false)], (await ChecksAsync(same)).Duplicates.Select(static d => (d.DocumentId, d.IsSame)));
    }

    /// <summary>
    /// Adds a type with the fields.
    /// </summary>
    /// <returns>The type.</returns>
    private async Task<Guid> TypeAsync()
        => (await Member(World.RegistrarA).SendAsync(new CreateDocumentTypeCommand("supply", "Приймання", new DocumentTypeSettings(null, 300, true, null, false, null, Fields)))).Ok();

    /// <summary>
    /// Creates a draft of an act.
    /// </summary>
    /// <param name="type">Its type.</param>
    /// <param name="contract">The contract it is linked to.</param>
    /// <param name="number">Its number.</param>
    /// <param name="amount">Its amount.</param>
    /// <param name="counterparties">The counterparties it names.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> ActAsync(Guid type, Guid? contract, string number, string? amount, params Guid[] counterparties)
    {
        var id = (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand(
            "Приймання",
            null,
            type,
            World.World.AHr.Id,
            [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve))],
            Cades,
            false,
            Upload(),
            [new("number", number), new("day", "2026-10-01"), new("amount", amount), new("currency", "грн")],
            null,
            counterparties))).Ok();
        if (contract is { } to)
        {
            (await Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(id, to, DocumentLinkKind.ActTo))).Ok();
        }

        return id;
    }

    /// <summary>
    /// Asks for the checks as the author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The answer.</returns>
    private async Task<DocumentChecksDto> ChecksAsync(Guid id) => (await Member(World.AuthorA).SendAsync(new GetDocumentChecksQuery(id))).Ok();

    /// <summary>
    /// A cabinet without the processing service: no scan is recognized.
    /// </summary>
    private sealed class NoRecognizer : ITextRecognizer
    {
        /// <inheritdoc />
        public Task<bool> IsReadyAsync(CancellationToken cancellationToken) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<RecognitionAnswer> RecognizeAsync(Stream content, long length, int firstPage, int maxPages, CancellationToken cancellationToken)
            => Task.FromResult(new RecognitionAnswer(RecognitionVerdict.Unavailable));

        /// <inheritdoc />
        public Task<RecognitionAnswer> RecognizeLinesAsync(Stream content, long length, int maxPages, TimeSpan timeLimit, CancellationToken cancellationToken)
            => Task.FromResult(new RecognitionAnswer(RecognitionVerdict.Unavailable));
    }
}
