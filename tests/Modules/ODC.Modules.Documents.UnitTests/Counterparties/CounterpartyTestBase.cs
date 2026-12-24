using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// What the tests of the directory of counterparties share.
/// </summary>
public abstract class CounterpartyTestBase : DocumentCardTestBase
{
    /// <summary>
    /// The code of a legal entity.
    /// </summary>
    protected const string Edrpou = "14360570";

    /// <summary>
    /// The code of another one.
    /// </summary>
    protected const string OtherEdrpou = "37193071";

    /// <summary>
    /// Initializes a new instance of the <see cref="CounterpartyTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected CounterpartyTestBase(PostgresDatabase database)
        : base(database)
    {
    }

    /// <summary>
    /// The data of a legal entity.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="code">The code.</param>
    /// <param name="contacts">The contacts.</param>
    /// <returns>The data.</returns>
    private protected static CounterpartyData Entity(string name = "ТОВ «Приклад»", string code = Edrpou, params CounterpartyContactData[] contacts)
        => new(CounterpartyKind.LegalEntity, name, null, code, null, null, contacts);

    /// <summary>
    /// The person who keeps the directory.
    /// </summary>
    /// <returns>Their session.</returns>
    private protected DocumentWorld.Session Keeper() => Member(World.RegistrarA);

    /// <summary>
    /// Adds a counterparty as the keeper.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <returns>The result.</returns>
    private protected Task<Result<Guid>> AddAsync(CounterpartyData data) => Keeper().SendAsync(new CreateCounterpartyCommand(data));
}
