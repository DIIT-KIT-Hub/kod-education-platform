using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Letterheads;

/// <summary>
/// The rules of a letterhead and of the choice of a type.
/// </summary>
public sealed class LetterheadRulesTests
{
    /// <summary>
    /// Everything a letterhead may hold.
    /// </summary>
    private static readonly LetterheadContent Full = new(
        LetterheadKind.Letter, LetterheadLayout.Cornered, " Міністерство ", "Організація", "О", false, "Відділ", "Наказ", "вул. Садова, 1", "044 000 00 00", "office@example.com", "example.com");

    [Fact]
    public void Only_what_its_kind_prints_is_kept()
    {
        var letterhead = new Letterhead(" Листи ", Full);
        Assert.Equal(("Листи", "Міністерство", "вул. Садова, 1"), (letterhead.Name, letterhead.HigherBody, letterhead.Address));
        Assert.Null(letterhead.KindName);
        Assert.True(letterhead.IsActive);

        letterhead.Print(Full with { Kind = LetterheadKind.Specific });
        Assert.Equal("Наказ", letterhead.KindName);
        Assert.Null(letterhead.Address);
        Assert.Null(letterhead.Phone);
        Assert.Null(letterhead.Email);
        Assert.Null(letterhead.Website);
    }

    [Fact]
    public void The_unit_is_the_documents_or_a_fixed_one()
        => Assert.Null(new Letterhead("Листи", Full with { UsesDocumentUnit = true }).Unit);

    [Fact]
    public void A_nameless_one_and_too_long_a_text_are_refused()
    {
        Assert.Throws<DomainException>(static () => new Letterhead(" ", Full));
        Assert.Throws<DomainException>(static () => new Letterhead("Накази", Full with { Kind = LetterheadKind.Specific, KindName = " " }));
        Assert.Throws<DomainException>(static () => new Letterhead("Листи", Full with { FullName = new string('а', Letterhead.LongMaxLength + 1) }));
    }

    [Fact]
    public void A_type_has_a_letterhead_with_its_requisites_or_neither()
    {
        var type = new DocumentType("INVOICE", "Рахунок");
        var requisites = new LetterheadRequisites(" ", " Київ ", true, true, false, false, true, false);

        type.PrintOn(Guid.CreateVersion7(), requisites);
        Assert.Equal(requisites with { KindName = null, Place = "Київ" }, type.LetterheadRequisites);

        type.PrintOn(null, requisites);
        Assert.Null(type.LetterheadId);
        Assert.Null(type.LetterheadRequisites);
    }
}
