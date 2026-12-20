using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.UnitTests.Shared;

/// <summary>
/// The rules of a passkey: a name, and a counter that only grows.
/// </summary>
public sealed class PasskeyTests
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_passkey_needs_a_name() => Assert.ThrowsAny<DomainException>(() => Create("  ", 0));

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(0, 1, true)]
    [InlineData(5, 6, true)]
    [InlineData(5, 5, false)]
    [InlineData(5, 4, false)]
    [InlineData(5, 0, false)]
    public void The_counter_of_a_device_that_keeps_one_must_grow(uint before, uint used, bool accepted)
    {
        var passkey = Create("Телефон", before);

        Assert.Equal(accepted, passkey.RecordUse(used, isBackedUp: true, Now));
        Assert.Equal(accepted ? used : before, passkey.SignCount);
        Assert.Equal(accepted, passkey.IsBackedUp);
        Assert.Equal(accepted ? Now : null, passkey.LastUsedAt);
    }

    /// <summary>
    /// Creates a passkey.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="signCount">The counter.</param>
    /// <returns>The passkey.</returns>
    private static Passkey Create(string name, uint signCount)
        => new(Guid.NewGuid(), [1, 2, 3], [4, 5, 6], name, signCount, ["internal"], isBackupEligible: true, isBackedUp: false, Now.AddDays(-1));
}
