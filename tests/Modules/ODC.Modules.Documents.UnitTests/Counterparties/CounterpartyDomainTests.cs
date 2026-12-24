using ODC.Modules.Documents.Counterparties.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// What a counterparty keeps and refuses.
/// </summary>
public sealed class CounterpartyDomainTests
{
    /// <summary>
    /// The code of a legal entity.
    /// </summary>
    private const string Edrpou = "14360570";

    [Fact]
    public void Each_kind_has_a_code_of_its_own()
    {
        var number = TestTaxNumbers.Next();
        var entity = new Counterparty(CounterpartyKind.LegalEntity, "ТОВ «Приклад»", Edrpou);
        Assert.Equal(Edrpou, entity.Edrpou);
        Assert.Null(entity.TaxNumber);
        var entrepreneur = new Counterparty(CounterpartyKind.Entrepreneur, "Мельник Андрій", number);
        Assert.Equal(number, entrepreneur.TaxNumber);
        Assert.Null(entrepreneur.Edrpou);
        Assert.Null(new Counterparty(CounterpartyKind.Individual, "Коваль Олена", null).TaxNumber);

        Assert.Throws<DomainException>(static () => new Counterparty(CounterpartyKind.LegalEntity, "ТОВ", null));
        Assert.Throws<DomainException>(() => new Counterparty(CounterpartyKind.LegalEntity, "ТОВ", number));
        Assert.Throws<DomainException>(static () => new Counterparty(CounterpartyKind.Entrepreneur, "ФОП", null));
        Assert.Throws<DomainException>(static () => new Counterparty(CounterpartyKind.Individual, "Людина", "1234567890"));
        Assert.Throws<DomainException>(static () => new Counterparty(CounterpartyKind.Individual, " ", null));
    }

    [Fact]
    public void The_search_reads_the_names_and_the_public_code_and_never_a_taxpayer_number()
    {
        var number = TestTaxNumbers.Next();
        var entity = new Counterparty(CounterpartyKind.LegalEntity, "ТОВ «Приклад»", Edrpou);
        entity.Identify(CounterpartyKind.LegalEntity, "ТОВ «Приклад»", "Приклад", Edrpou);
        Assert.Equal($"ТОВ «Приклад» Приклад {Edrpou}", entity.SearchText);
        Assert.DoesNotContain(number, new Counterparty(CounterpartyKind.Entrepreneur, "Мельник Андрій", number).SearchText, StringComparison.Ordinal);
    }

    [Fact]
    public void The_texts_and_the_contacts_are_limited()
    {
        var counterparty = new Counterparty(CounterpartyKind.Individual, new string('а', Counterparty.NameMaxLength), null);
        Assert.Throws<DomainException>(static () => new Counterparty(CounterpartyKind.Individual, new string('а', Counterparty.NameMaxLength + 1), null));
        Assert.Throws<DomainException>(() => counterparty.Describe(new string('а', Counterparty.AddressMaxLength + 1), null));
        Assert.Throws<DomainException>(() => counterparty.Describe(null, new string('а', Counterparty.NoteMaxLength + 1)));

        var contacts = Enumerable.Range(1, Counterparty.MaxContacts + 1).Select(static n => new CounterpartyContactData($"Людина {n}", null, null, null, null)).ToList();
        Assert.Throws<DomainException>(() => counterparty.SetContacts(contacts));
        Assert.True(counterparty.SetContacts(contacts[1..]));
        Assert.False(counterparty.SetContacts(contacts[1..]));
        Assert.Equal(Counterparty.MaxContacts, counterparty.Contacts.Count);
        Assert.Throws<DomainException>(() => counterparty.SetContacts([new CounterpartyContactData(" ", null, null, null, null)]));
        Assert.Throws<DomainException>(() => counterparty.SetContacts([new CounterpartyContactData("Людина", null, "not an address", null, null)]));
    }

    [Fact]
    public void A_document_names_each_counterparty_once_and_at_most_ten()
    {
        var id = Guid.NewGuid();
        Assert.Equal([id], DocumentCounterparty.Read([id, id]));
        Assert.Throws<DomainException>(static () => DocumentCounterparty.Read([.. Enumerable.Range(0, DocumentCounterparty.MaxPerDocument + 1).Select(static _ => Guid.NewGuid())]));
    }
}
