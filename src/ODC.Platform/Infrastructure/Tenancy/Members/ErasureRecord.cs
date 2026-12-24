namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What the record of the erased accounts holds (<see cref="ErasureLedger"/>).
/// </summary>
/// <param name="Exists">Whether there is a record at all: without one nobody knows who was erased after a backup.</param>
/// <param name="Accounts">The erased accounts.</param>
/// <param name="Refused">How many lines are damaged or carry no seal of this installation: none of them erases anybody.</param>
public sealed record ErasureRecord(bool Exists, IReadOnlySet<Guid> Accounts, int Refused);
