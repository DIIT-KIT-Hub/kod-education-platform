using System.Collections.Frozen;
using ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// The import of counterparties as the loading service runs it: a file in, counts and mistakes out
/// (<see cref="CounterpartyImportTests"/> holds what the command does).
/// </summary>
public sealed class CounterpartyImportJobTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_kind_and_what_it_asks_for_stay_as_the_page_knows_them()
    {
        var job = new CounterpartyImportJob(new Command(new CounterpartyImportReportDto(0, 0, 0, 0, false, [])));

        Assert.Equal("documents.counterparties", CounterpartyImportJob.Kind);
        Assert.Equal((Permissions.Counterparties.Manage, false), (job.Permission, job.RequiresStepUp));
        Assert.Equal([".xlsx"], job.Extensions);
        Assert.Equal(5 * 1024 * 1024, job.MaxSize);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_file_goes_to_the_command_and_its_counts_and_mistakes_come_back(bool apply)
    {
        var command = new Command(new CounterpartyImportReportDto(7, 1, 2, 3, apply, [new CounterpartyImportErrorDto(4, "ТОВ «Приклад»", "Помилка")]));
        using var content = new MemoryStream([1, 2, 3]);

        var outcome = (await new CounterpartyImportJob(command).RunAsync(new ImportInput(content, "counterparties.xlsx", 3, FrozenDictionary<string, string>.Empty), apply, Token)).Ok();

        // Only the run the person confirmed changes anything.
        Assert.NotNull(command.Received);
        Assert.Equal(!apply, command.Received.DryRun);
        Assert.Equal(("counterparties.xlsx", 3L), (command.Received.File.FileName, command.Received.File.Length));
        Assert.Same(content, command.Received.File.Content);
        Assert.Equal((7, 1, 2, 3, apply), (outcome.Rows, outcome.Created, outcome.Updated, outcome.Unchanged, outcome.Applied));
        Assert.Equal(new ImportProblem(4, "ТОВ «Приклад»", "Помилка"), Assert.Single(outcome.Problems));
    }

    [Fact]
    public async Task A_refusal_of_the_command_is_the_refusal_of_the_import()
    {
        var refusal = Error.Forbidden();

        var result = await new CounterpartyImportJob(new Command(refusal)).RunAsync(new ImportInput(Stream.Null, "counterparties.xlsx", 0, FrozenDictionary<string, string>.Empty), apply: true, Token);

        Assert.Equal(refusal, result.Error);
    }

    /// <summary>
    /// A command with a given outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    private sealed class Command(Result<CounterpartyImportReportDto> outcome) : IRequestHandler<ImportCounterpartiesCommand, Result<CounterpartyImportReportDto>>
    {
        /// <summary>
        /// Gets the command it was given.
        /// </summary>
        public ImportCounterpartiesCommand? Received { get; private set; }

        /// <inheritdoc />
        public Task<Result<CounterpartyImportReportDto>> HandleAsync(ImportCounterpartiesCommand request, CancellationToken cancellationToken)
        {
            Received = request;
            return Task.FromResult(outcome);
        }
    }
}
