namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// How a person closed a contract. Only this part of its state is stored (<see cref="ContractStates"/>).
/// </summary>
public enum ContractClosure
{
    /// <summary>The parties, or one of them, ended it early.</summary>
    Terminated = 0,

    /// <summary>The parties did what they had agreed on.</summary>
    Completed = 1,
}
