using System.Globalization;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The rules that read a text for the card of a document: what each takes, and what it must leave alone.
/// </summary>
public sealed class CaptureFinderTests
{
    [Theory]
    [InlineData("АКТ № 15", "15")]
    [InlineData("Рахунок на оплату № 45/2-к від 01.02.2026", "45/2-к")]
    [InlineData("Вих. № 01-12/345 від 01.02.2026", "01-12/345")]
    [InlineData("01.02.2026    № 45-ОД", "45-ОД")]
    [InlineData("Рахунок № 0441234567", null)]
    [InlineData("Рахунок № UA223052990000026001234567890", null)]
    [InlineData("до договору № 7 від 01.02.2026", null)]
    [InlineData("На № 12/3 від 01.02.2026", null)]
    public void A_number_is_the_document_s_own(string line, string? number)
        => Assert.Equal(number, Findings.Settle(NumberFinder.Find(CaptureText.Read(line))) is [var first, ..] ? first.Value : null);

    [Fact]
    public void The_day_of_an_act_is_not_that_of_its_contract()
    {
        var text = CaptureText.Read(CaptureSamples.Act);
        var numbers = Findings.Settle(NumberFinder.Find(text));

        Assert.Equal("15", Assert.Single(numbers).Value);
        Assert.Equal("2026-10-19", Assert.Single(Findings.Settle(DateFinder.Find(text, numbers, latest: null))).Value);
    }

    [Theory]
    [InlineData("Акт № 1 від 31.02.2026")]
    [InlineData("Строк дії до 28.02.2026")]
    [InlineData("Акт № 1 від 01.02.1890")]
    public void What_is_no_day_of_the_document_is_left_alone(string line)
    {
        var text = CaptureText.Read(line);

        Assert.Empty(DateFinder.Find(text, Findings.Settle(NumberFinder.Find(text)), latest: null));
    }

    [Fact]
    public void A_day_after_the_latest_one_is_not_proposed()
    {
        var text = CaptureText.Read("Лист № 5 від 02.02.2026");

        Assert.Empty(DateFinder.Find(text, [], new DateOnly(2026, 2, 1)));
        Assert.NotEmpty(DateFinder.Find(text, [], new DateOnly(2026, 2, 2)));
    }

    [Fact]
    public void A_letter_names_the_one_it_answers()
    {
        var reference = Assert.Single(NumberFinder.FindReferences(CaptureText.Read("Вих. № 9 від 05.02.2026\nНа № 12/3 від 01.02.2026")));

        Assert.Equal(("12/3", new DateOnly(2026, 2, 1)), (reference.Index, reference.Day));
    }

    [Theory]
    [InlineData("UA223052990000026001234567890", true)]
    [InlineData("UA233052990000026001234567890", false)]
    [InlineData("UA22305299000002600123456789", false)]
    [InlineData("", false)]
    public void An_account_is_known_by_its_check_digits(string code, bool isValid) => Assert.Equal(isValid, IbanCode.IsValid(code));

    [Theory]
    [InlineData("Двадцять одна тисяча сто дев'ять гривень 5 копійок", "21109.05")]
    [InlineData("два мільйони гривень", "2000000")]
    [InlineData("Дві гривні 00 коп.", "2")]
    [InlineData("нуль гривень 50 копійок", "0.50")]
    [InlineData("сто двадцять десять гривень", null)]
    [InlineData("дванадцять п'ять гривень", null)]
    [InlineData("багато гривень", null)]
    public void An_amount_is_read_in_words(string line, string? amount)
    {
        decimal[] expected = amount is null ? [] : [decimal.Parse(amount, CultureInfo.InvariantCulture)];

        Assert.Equal(expected, AmountInWords.Find(CaptureText.Read(line)).Select(static f => f.Amount));
    }

    [Fact]
    public void The_whole_amount_is_confirmed_by_its_parts_and_its_words()
    {
        var found = AmountFinder.Find(CaptureText.Read(CaptureSamples.Act)).ToList();

        var amount = Assert.Single(found, static f => f.Field == CapturedField.Amount);
        Assert.Equal(("1200.00", CaptureLevel.Reliable), (amount.Value, amount.Level));
        Assert.Contains(CaptureReason.SumsUp, amount.Reasons);
        Assert.Contains(CaptureReason.MatchesWords, amount.Reasons);
        Assert.Equal("UAH", Assert.Single(found, static f => f.Field == CapturedField.Currency).Value);
    }

    [Fact]
    public void An_amount_the_words_contradict_is_only_possible()
    {
        var found = AmountFinder.Find(CaptureText.Read("Всього з ПДВ: 1 200,00 грн\nОдна тисяча триста гривень 00 копійок")).Where(static f => f.Field == CapturedField.Amount).ToList();

        Assert.Equal(["1200.00", "1300.00"], found.Select(static f => f.Value).Order(StringComparer.Ordinal));
        Assert.All(found, static f => Assert.Equal(CaptureLevel.Possible, f.Level));
        Assert.All(found, static f => Assert.Contains(CaptureReason.DiffersFromWords, f.Reasons));
    }

    [Theory]
    [InlineData("код ЄДРПОУ 14360570", "14360570", true)]
    [InlineData("РНОКПП 1234567899", "1234567899", true)]
    [InlineData("14360570", "14360570", false)]
    [InlineData("код ЄДРПОУ 14360571", null, false)]
    [InlineData("тел. 0441234567", null, false)]
    public void A_code_of_a_party_has_its_check_digit(string line, string? code, bool isNamed)
    {
        var found = PartyFinder.FindCodes(CaptureText.Read(line)).FirstOrDefault();

        Assert.Equal((code, isNamed), (found?.Code, found?.IsNamed ?? false));
    }

    [Fact]
    public void Letters_a_recognition_took_for_digits_are_read_only_there()
    {
        const string misread = "код ЄДРПОУ 1436О57О";

        Assert.Equal("14360570", Assert.Single(PartyFinder.FindCodes(CaptureText.Read(misread, isRecognized: true))).Code);
        Assert.Empty(PartyFinder.FindCodes(CaptureText.Read(misread)));
    }

    [Fact]
    public void Names_stand_after_their_legal_forms()
    {
        var names = PartyFinder.FindNames(CaptureText.Read("Постачальник: ТОВ \"Промінь\"\nФОП Бойко Іван Петрович, РНОКПП 1234567899\nсвято «Промінь»")).ToList();

        Assert.Equal(["Промінь", "Бойко Іван Петрович"], names.Select(static n => n.Name));
        Assert.True(names[0].HasRole);
    }

    [Fact]
    public void Every_built_in_type_is_told_by_its_name()
    {
        foreach (var type in BuiltInDocumentTypes.All.Where(static t => t.Id != BuiltInDocumentTypes.Other))
        {
            var name = type.Name.Split('/')[0].Trim();

            Assert.Equal((type.Id, CaptureLevel.Check), Assert.Single(Classify($"{name}\nдеякий текст").Select(static c => (c.Id, c.Level))));
        }
    }

    [Fact]
    public void Two_types_equally_likely_are_both_proposed()
    {
        var types = Classify("Наказ\nПротокол");

        Assert.Equal([BuiltInDocumentTypes.Order, BuiltInDocumentTypes.Minutes], types.Select(static t => t.Id));
        Assert.All(types, static t => Assert.Equal(CaptureLevel.Possible, t.Level));
    }

    [Fact]
    public void A_letter_without_a_title_is_told_by_its_words_and_nothing_by_none()
    {
        Assert.Equal(BuiltInDocumentTypes.Letter, Assert.Single(Classify("Шановний Іване Петровичу!\nПросимо розглянути.\nЗ повагою, директор")).Id);
        Assert.Empty(Classify(string.Empty));
        Assert.Empty(Classify("Перелік обладнання"));
    }

    [Fact]
    public void An_own_type_without_signs_is_told_by_its_name()
    {
        var own = new KnownType(Guid.NewGuid(), "Паспорт обладнання", []);

        Assert.Equal(own.Id, Assert.Single(TypeClassifier.Classify(CaptureText.Read("Паспорт обладнання № 5"), [own])).Id);
    }

    [Fact]
    public void Requisites_are_found_or_not_found_in_the_text_and_never_judged()
    {
        var act = Known().Single(static t => t.Id == BuiltInDocumentTypes.Act);
        var list = RequisiteLists.Of("ACT");

        var found = RequisiteChecks.Check(CaptureText.Read(CaptureSamples.Act), act, list);
        Assert.Equal(list, found.Select(static c => c.Requisite));
        Assert.All(found, static c => Assert.Equal(c.Requisite == Requisite.Operation ? RequisiteOutcome.NotChecked : RequisiteOutcome.Found, c.Outcome));

        Assert.All(RequisiteChecks.Check(CaptureText.Read("Слова"), act, list), static c => Assert.Equal(c.Requisite == Requisite.Operation ? RequisiteOutcome.NotChecked : RequisiteOutcome.NotFoundInText, c.Outcome));
        Assert.All(RequisiteChecks.Check(text: null, act, list), static c => Assert.Equal(RequisiteOutcome.NotChecked, c.Outcome));
        Assert.Empty(RequisiteLists.Of("Memo"));
    }

    [Fact]
    public void Amounts_are_compared_only_in_one_currency_and_without_a_tolerance()
    {
        var own = new ConfirmedFacts("1", null, 600m, "UAH");

        Assert.Equal((ContractAmountOutcome.Within, (decimal?)1000m), ContractAmountCheck.Judge(1000m, "UAH", includesTax: true, own, [own with { Amount = 400m }]));
        Assert.Equal((ContractAmountOutcome.Exceeds, (decimal?)1000.01m), ContractAmountCheck.Judge(1000m, "UAH", includesTax: true, own, [own with { Amount = 400.01m }]));
        Assert.Equal((ContractAmountOutcome.TaxUnknown, (decimal?)1200m), ContractAmountCheck.Judge(1000m, "UAH", includesTax: false, own, [own]));
        Assert.Equal((ContractAmountOutcome.CurrencyDiffers, (decimal?)null), ContractAmountCheck.Judge(1000m, "USD", includesTax: true, own, []));
        Assert.Equal((ContractAmountOutcome.CurrencyUnknown, (decimal?)null), ContractAmountCheck.Judge(1000m, "UAH", includesTax: true, own with { Currency = null }, []));
        Assert.Equal((ContractAmountOutcome.NoAmount, (decimal?)null), ContractAmountCheck.Judge(1000m, "UAH", includesTax: true, own with { Amount = null }, []));
        Assert.Equal((ContractAmountOutcome.TermsUnavailable, (decimal?)null), ContractAmountCheck.Judge(null, "UAH", includesTax: true, own, []));
    }

    /// <summary>
    /// The built-in types with their signs.
    /// </summary>
    /// <returns>The types a file may be taken for.</returns>
    private static IEnumerable<KnownType> Known()
        => BuiltInDocumentTypes.All.Where(static t => t.Id != BuiltInDocumentTypes.Other).Select(static t => new KnownType(t.Id, t.Name, BuiltInTypeSigns.Of(t.Id)));

    /// <summary>
    /// Tells the type of a text among the built-in ones.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The types.</returns>
    private static IReadOnlyList<ClassifiedType> Classify(string text) => TypeClassifier.Classify(CaptureText.Read(text), Known());
}
