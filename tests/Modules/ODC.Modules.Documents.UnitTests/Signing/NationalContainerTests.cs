using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// What is remembered of a container with many signatures of the national algorithms while it is inspected (review R3-E02).
/// </summary>
public sealed class NationalContainerTests
{
    [Fact]
    public void The_signatures_of_one_certificate_are_verified_once_unless_the_library_did_not_answer()
    {
        using var authority = new TestAuthority();
        using var first = authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1));
        using var second = authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(1));
        var container = new NationalContainer([1, 2, 3]);

        Assert.Null(container.OutcomeOf(first));
        Assert.Equal(NationalSignatureResult.Unavailable, container.Keep(first, NationalSignatureResult.Unavailable));
        Assert.Null(container.OutcomeOf(first));

        Assert.Equal(NationalSignatureResult.Verified, container.Keep(first, NationalSignatureResult.Verified));
        Assert.Equal(NationalSignatureResult.Verified, container.OutcomeOf(first));
        Assert.Null(container.OutcomeOf(second));
    }
}
