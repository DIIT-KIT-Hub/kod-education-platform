using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.DocumentTypes;

/// <summary>
/// The templates of the registration numbers.
/// </summary>
public sealed class NumberTemplatesTests
{
    [Theory]
    [InlineData("{yyyy}/{n}", "2026/", "")]
    [InlineData("{code}-{yy}{mm}-{n}/{unit}", "HR-2602-", "/ORG-1")]
    [InlineData("№ {n}", "№ ", "")]
    public void Tokens_become_the_day_the_type_and_the_unit(string template, string prefix, string suffix)
        => Assert.Equal((prefix, suffix), NumberTemplates.Around(NumberTemplates.Check(template, hasOwnNumbers: false), "HR", "ORG-1", new DateOnly(2026, 2, 3)));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_blank_template_is_the_default_one(string? template)
        => Assert.Equal("{yyyy}/{n}", NumberTemplates.Check(template, hasOwnNumbers: true));

    [Theory]
    [InlineData("{yyyy}/")]
    [InlineData("{n}/{n}")]
    [InlineData("{n}/{day}")]
    [InlineData("{n")]
    [InlineData("{N}/{yyyy}")]
    [InlineData("{n}\n{yyyy}")]
    public void A_template_that_makes_no_number_is_refused(string template)
        => Assert.Throws<DomainException>(() => NumberTemplates.Check(template, hasOwnNumbers: false));

    [Fact]
    public void Numbers_of_its_own_name_their_year()
    {
        Assert.Throws<DomainException>(static () => NumberTemplates.Check("{code}-{n}", hasOwnNumbers: true));
        Assert.Equal("{code}-{yy}-{n}", NumberTemplates.Check("{code}-{yy}-{n}", hasOwnNumbers: true));
        Assert.Equal("{code}-{n}", NumberTemplates.Check("{code}-{n}", hasOwnNumbers: false));
    }

    [Fact]
    public void A_template_leaves_room_for_seven_digits_of_the_counter()
    {
        Assert.True(NumberTemplates.Fits(new string('x', 25) + "{n}", "C", "U"));
        Assert.False(NumberTemplates.Fits(new string('x', 26) + "{n}", "C", "U"));
        Assert.False(NumberTemplates.Fits("{unit}-{n}", "C", new string('U', 30)));
    }

    [Theory]
    [InlineData(1, "000001")]
    [InlineData(1_234_567, "1234567")]
    public void The_counter_has_six_digits_at_least(long number, string expected) => Assert.Equal(expected, NumberTemplates.Write(number));

    [Fact]
    public void Two_templates_that_read_the_same_are_told()
        => Assert.Equal(NumberTemplates.Resolve("{code}-{n}", "HR"), NumberTemplates.Resolve("hr-{n}", "other"));
}
