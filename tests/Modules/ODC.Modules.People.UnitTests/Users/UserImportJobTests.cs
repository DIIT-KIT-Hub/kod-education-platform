using System.Collections.Frozen;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The import of people as the loading service runs it: a file in, counts and mistakes out (<see cref="UserImportTests"/> holds what
/// the command does).
/// </summary>
public sealed class UserImportJobTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_kind_and_what_it_asks_for_stay_as_the_page_knows_them()
    {
        var job = new UserImportJob(new Command(new UserImportReportDto(0, 0, 0, 0, false, [], 0, 0, false)));

        Assert.Equal("people.users", UserImportJob.Kind);
        Assert.Equal((Permissions.Users.Import, true), (job.Permission, job.RequiresStepUp));
        Assert.Equal([".xlsx", ".csv"], job.Extensions);
        Assert.Equal(5 * 1024 * 1024, job.MaxSize);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_file_goes_to_the_command_and_its_counts_and_mistakes_come_back(bool apply)
    {
        var command = new Command(new UserImportReportDto(7, 1, 2, 3, apply, [new ImportRowErrorDto(4, "a@example.com", "Помилка")], 1, 0, true));
        using var content = new MemoryStream([1, 2, 3]);

        var outcome = (await new UserImportJob(command).RunAsync(new ImportInput(content, "people.csv", 3, FrozenDictionary<string, string>.Empty), apply, Token)).Ok();

        // Only the run the person confirmed changes anything.
        Assert.NotNull(command.Received);
        Assert.Equal(!apply, command.Received.DryRun);
        Assert.Equal(("people.csv", 3L), (command.Received.File.FileName, command.Received.File.Length));
        Assert.Same(content, command.Received.File.Content);
        Assert.Equal((7, 1, 2, 3, apply), (outcome.Rows, outcome.Created, outcome.Updated, outcome.Unchanged, outcome.Applied));
        Assert.Equal(new ImportProblem(4, "a@example.com", "Помилка"), Assert.Single(outcome.Problems));
    }

    [Fact]
    public async Task A_refusal_of_the_command_is_the_refusal_of_the_import()
    {
        var refusal = Error.Forbidden();

        var result = await new UserImportJob(new Command(refusal)).RunAsync(new ImportInput(Stream.Null, "people.csv", 0, FrozenDictionary<string, string>.Empty), apply: true, Token);

        Assert.Equal(refusal, result.Error);
    }

    /// <summary>
    /// A command with a given outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    private sealed class Command(Result<UserImportReportDto> outcome) : IRequestHandler<ImportUsersCommand, Result<UserImportReportDto>>
    {
        /// <summary>
        /// Gets the command it was given.
        /// </summary>
        public ImportUsersCommand? Received { get; private set; }

        /// <inheritdoc />
        public Task<Result<UserImportReportDto>> HandleAsync(ImportUsersCommand request, CancellationToken cancellationToken)
        {
            Received = request;
            return Task.FromResult(outcome);
        }
    }
}
