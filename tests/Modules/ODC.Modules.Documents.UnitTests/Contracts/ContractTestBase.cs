using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The support of the tests of the contracts: a contract of author A in the HR unit with its terms, completed when a test
/// needs it.
/// </summary>
public abstract class ContractTestBase : DocumentCardTestBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContractTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected ContractTestBase(PostgresDatabase database)
        : base(database)
    {
    }

    /// <summary>
    /// Gets the terms the tests start from: the contract ends in more than two months.
    /// </summary>
    private protected static ContractTermValues Terms { get; } = new(
        "12-К", new DateOnly(2026, 1, 1), "Постачання паперу", 1000m, "UAH", true, new DateOnly(2026, 1, 1), new DateOnly(2027, 3, 31), ContractProlongation.None, null, null, null, null, "Нотатка");

    /// <summary>
    /// Registers a draft of author A that signer A approves.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="typeId">The type (a contract by default).</param>
    /// <returns>The document.</returns>
    private protected async Task<Guid> DraftAsync(string title = "Договір постачання", Guid? typeId = null)
    {
        var stage = RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve));
        return (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand(title, null, typeId ?? BuiltInDocumentTypes.Contract, World.World.AHr.Id, [stage], Cades, false, Upload()))).Ok();
    }

    /// <summary>
    /// Sends a draft and has it approved.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private protected async Task CompleteAsync(Guid id)
    {
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.InSigning))).IsSuccess);
        var sent = (await GetAsync(World.SignerA, id)).SubmittedAt!.Value;
        var approved = await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, sent, null));
        Assert.True(approved.IsSuccess, approved.Error?.Message);
        Pass(TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// Makes a completed contract.
    /// </summary>
    /// <param name="values">Its terms.</param>
    /// <param name="title">Its title.</param>
    /// <returns>The document.</returns>
    private protected async Task<Guid> ContractAsync(ContractTermValues? values = null, string title = "Договір постачання")
    {
        var id = await DraftAsync(title);
        Assert.True((await SetAsync(World.AuthorA, id, values ?? Terms)).IsSuccess);
        await CompleteAsync(id);
        return id;
    }

    /// <summary>
    /// Makes a completed supplementary agreement of author A to a contract.
    /// </summary>
    /// <param name="contractId">The contract.</param>
    /// <returns>The document.</returns>
    private protected async Task<Guid> SupplementAsync(Guid contractId)
    {
        var id = await DraftAsync("Додаткова угода", BuiltInDocumentTypes.Memo);
        (await Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(id, contractId, DocumentLinkKind.SupplementTo))).Ok();
        await CompleteAsync(id);
        return id;
    }

    /// <summary>
    /// Reads the card of a contract.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="id">The document.</param>
    /// <returns>The card.</returns>
    private protected async Task<ContractDto> CardAsync(User user, Guid id) => (await Member(user).SendAsync(new GetContractQuery(id))).Ok();

    /// <summary>
    /// Saves the terms of the card as it is now.
    /// </summary>
    /// <param name="user">Who saves.</param>
    /// <param name="id">The document.</param>
    /// <param name="values">The terms.</param>
    /// <param name="basisId">The supplementary agreement.</param>
    /// <returns>The answer.</returns>
    private protected async Task<Result> SetAsync(User user, Guid id, ContractTermValues values, Guid? basisId = null)
    {
        var shown = (await CardAsync(World.AuthorA, id)).ChangedAt;
        return await Member(user).SendAsync(new SetContractTermsCommand(id, values, shown, basisId));
    }
}
