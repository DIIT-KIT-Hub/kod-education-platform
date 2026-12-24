using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// The check digit of the code of a legal entity.
/// </summary>
public sealed class EdrpouCodeTests
{
    [Theory]
    [InlineData("00032129")] // The ordinary weights, zeros at the beginning.
    [InlineData("14360570")] // The ordinary weights.
    [InlineData("37193071")] // The weights of the middle range.
    [InlineData("30000015")] // The beginning of the middle range.
    [InlineData("10000062")] // The remainder is 10, so the weights grow by two.
    [InlineData("30000119")] // The same in the middle range.
    [InlineData("10000640")] // The remainder is 10 twice, so the digit is 0.
    [InlineData("30000440")] // The same in the middle range.
    public void A_right_code_is_accepted(string code)
    {
        Assert.True(EdrpouCode.IsValid(code));
        Assert.Equal(code, EdrpouCode.Read($" {code} "));
    }

    [Theory]
    [InlineData("00032128")]
    [InlineData("37193070")]
    [InlineData("10000063")]
    [InlineData("10000641")]
    [InlineData("1436057")]
    [InlineData("143605700")]
    [InlineData("1436057O")]
    [InlineData("١٤٣٦٠٥٧٠")]
    [InlineData("")]
    [InlineData(null)]
    public void A_wrong_code_is_refused(string? code)
    {
        Assert.False(EdrpouCode.IsValid(code));
        Assert.Throws<DomainException>(() => EdrpouCode.Read(code));
    }

    [Fact]
    public void Every_other_last_digit_is_wrong()
        => Assert.Single(Enumerable.Range(0, 10), static digit => EdrpouCode.IsValid($"1436057{digit}"));
}
