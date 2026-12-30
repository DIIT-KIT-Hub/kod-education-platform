namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// What the current user may do with the terms of a contract now.
/// </summary>
/// <param name="CanEdit">Whether they may set and change every term.</param>
/// <param name="CanClose">Whether they may record its end.</param>
/// <param name="Supplements">
/// The supplementary agreements they may carry over to the terms: whoever may not change the terms otherwise does it only by
/// one of these, which the parties of the contract completed, and leaves the responsible person and unit as they are.
/// </param>
internal sealed record ContractRights(bool CanEdit, bool CanClose, IReadOnlyList<ContractSupplement> Supplements)
{
    /// <summary>
    /// Gets the rights of whoever may only read.
    /// </summary>
    public static ContractRights None { get; } = new(false, false, []);
}
