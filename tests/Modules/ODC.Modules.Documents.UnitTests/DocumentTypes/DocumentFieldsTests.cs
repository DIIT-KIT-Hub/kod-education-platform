using System.Globalization;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.DocumentTypes;

/// <summary>
/// The rules of the own fields: which definitions a type may have and which values a document of it.
/// </summary>
public sealed class DocumentFieldsTests
{
    /// <summary>
    /// A type with a field of every kind.
    /// </summary>
    private static readonly IReadOnlyList<DocumentFieldDefinition> Every = DocumentFields.Define(
    [
        Field("subject", DocumentFieldKind.Text, required: true) with { MaxLength = 10 },
        Field("note", DocumentFieldKind.Multiline),
        Field("sum", DocumentFieldKind.Number),
        Field("until", DocumentFieldKind.Date),
        Field("currency", DocumentFieldKind.Choice) with { Options = ["UAH", " EUR "] },
        Field("urgent", DocumentFieldKind.Flag),
    ]);

    [Fact]
    public void Values_are_kept_in_the_order_of_the_fields_in_one_written_form()
    {
        var read = DocumentFields.Read(
            Every,
            [new("urgent", "True"), new("sum", "1250,50"), new("until", "2026-02-28"), new("note", " перший\r\nдругий "), new("currency", "EUR"), new("subject", " Оренда ")]);

        Assert.Equal(
            [("subject", "Оренда"), ("note", "перший\nдругий"), ("sum", "1250.50"), ("until", "2026-02-28"), ("currency", "EUR"), ("urgent", "true")],
            read.Select(static v => (v.Key, v.Value)));
        Assert.Equal("Поле subject", read[0].Label);
    }

    [Fact]
    public void An_empty_value_is_no_value()
        => Assert.Equal(["subject"], DocumentFields.Read(Every, [new("subject", "Оренда"), new("note", "  "), new("sum", null), new("until", string.Empty)]).Select(static v => v.Key));

    [Theory]
    [InlineData("subject", "Довший за десять", "Поле «Поле subject» не може бути довшим за 10 символів.")]
    [InlineData("subject", "два\nрядки", "Поле «Поле subject» має бути одним рядком.")]
    [InlineData("sum", "багато", "Поле «Поле sum» має бути числом.")]
    [InlineData("sum", "1e5", "Поле «Поле sum» має бути числом.")]
    [InlineData("sum", "12345678901234567890123456789", "Поле «Поле sum» має бути числом.")]
    [InlineData("until", "31.12.2026", "Поле «Поле until» має бути датою.")]
    [InlineData("until", "2026-02-30", "Поле «Поле until» має бути датою.")]
    [InlineData("currency", "USD", "Оберіть значення поля «Поле currency» зі списку.")]
    [InlineData("urgent", "може", "Поле «Поле urgent» має бути позначкою «так» або «ні».")]
    [InlineData("colour", "red", "Обраний вид документа не має поля «colour». Оновіть сторінку й заповніть поля ще раз.")]
    public void A_value_the_type_does_not_take_is_refused_by_the_label_of_its_field(string key, string value, string message)
    {
        List<DocumentFieldInput> values = [new(key, value)];
        if (key != "subject")
        {
            values.Add(new("subject", "Оренда"));
        }

        Assert.Equal(message, Assert.Throws<DomainException>(() => DocumentFields.Read(Every, values)).Message);
    }

    [Fact]
    public void A_required_field_left_out_and_a_field_sent_twice_are_refused()
    {
        Assert.Equal("Поле «Поле subject» є обов'язковим.", Assert.Throws<DomainException>(static () => DocumentFields.Read(Every, [])).Message);
        Assert.Throws<DomainException>(static () => DocumentFields.Read(Every, [new("subject", "а"), new("subject", "б")]));
    }

    [Fact]
    public void A_required_flag_must_be_set_and_an_optional_one_may_say_no()
    {
        var consent = DocumentFields.Define([Field("consent", DocumentFieldKind.Flag, required: true)]);

        Assert.Throws<DomainException>(() => DocumentFields.Read(consent, [new("consent", "false")]));
        Assert.Equal("true", Assert.Single(DocumentFields.Read(consent, [new("consent", "true")])).Value);
        Assert.Contains(DocumentFields.Read(Every, [new("subject", "а"), new("urgent", "false")]), static v => v is { Key: "urgent", Value: "false" });
    }

    [Theory]
    [InlineData("")]
    [InlineData("Subject")]
    [InlineData("1st")]
    [InlineData("_a")]
    [InlineData("тема")]
    [InlineData("a-b")]
    [InlineData("a\nb")]
    [InlineData("a23456789012345678901234567890123")]
    public void A_key_is_lower_case_latin(string key)
        => Assert.Throws<DomainException>(() => DocumentFields.Define([Field(key, DocumentFieldKind.Text)]));

    [Fact]
    public void Definitions_that_contradict_each_other_or_themselves_are_refused()
    {
        var text = Field("a", DocumentFieldKind.Text);
        var choice = Field("b", DocumentFieldKind.Choice);

        Assert.Throws<DomainException>(() => DocumentFields.Define([text, text with { Label = "Інша" }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([text, text with { Key = "b", Label = text.Label.ToUpper(CultureInfo.InvariantCulture) }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([text with { MaxLength = 0 }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([text with { MaxLength = DocumentFields.TextMaxLength + 1 }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([text with { Label = " " }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([text with { Kind = (DocumentFieldKind)99 }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([choice]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([choice with { Options = ["Так", "так"] }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([.. Enumerable.Range(0, DocumentFields.MaxFields + 1).Select(static n => Field($"f{n}", DocumentFieldKind.Text))]));
    }

    [Fact]
    public void Only_texts_keep_a_length_and_only_choices_keep_options()
    {
        var defined = DocumentFields.Define(
        [
            Field("a", DocumentFieldKind.Number) with { MaxLength = 5, Options = ["1"] },
            Field("b", DocumentFieldKind.Choice) with { MaxLength = 5, Options = [" Так ", " "] },
        ]);

        Assert.All(defined, static d => Assert.Null(d.MaxLength));
        Assert.Empty(defined[0].Options);
        Assert.Equal(["Так"], defined[1].Options);
    }

    [Fact]
    public void A_meaning_fits_the_kind_of_its_field_and_belongs_to_one()
    {
        var amount = Field("sum", DocumentFieldKind.Number) with { Meaning = DocumentFieldMeaning.Amount };

        Assert.Equal(DocumentFieldMeaning.Amount, Assert.Single(DocumentFields.Define([amount])).Meaning);
        Assert.Throws<DomainException>(() => DocumentFields.Define([amount with { Kind = DocumentFieldKind.Text }]));
        Assert.Throws<DomainException>(() => DocumentFields.Define([amount, amount with { Key = "other", Label = "Інша" }]));
    }

    [Fact]
    public void A_sign_of_a_type_has_words_and_a_weight_and_stands_once()
    {
        var sign = new TypeSign("рахунок", TypeSignPlace.Title, 3);

        Assert.Equal([sign], TypeSign.Define([sign with { Text = " рахунок " }]));
        Assert.Throws<DomainException>(() => TypeSign.Define([sign, sign with { Text = "РАХУНОК" }]));
        Assert.Throws<DomainException>(() => TypeSign.Define([sign with { Weight = 0 }]));
        Assert.Throws<DomainException>(() => TypeSign.Define([sign with { Weight = TypeSign.MaxWeight + 1 }]));
        Assert.Throws<DomainException>(() => TypeSign.Define([sign with { Text = " " }]));
    }

    [Theory]
    [InlineData(DocumentFieldKind.Flag, "true", "Так")]
    [InlineData(DocumentFieldKind.Flag, "false", "Ні")]
    [InlineData(DocumentFieldKind.Date, "2026-02-28", "28.02.2026")]
    [InlineData(DocumentFieldKind.Number, "1250.5", "1250,5")]
    [InlineData(DocumentFieldKind.Text, "Оренда", "Оренда")]
    public void A_value_reads_as_people_write_it(DocumentFieldKind kind, string value, string expected)
        => Assert.Equal(expected, DocumentFields.Display(new DocumentFieldValue("a", "Поле", kind, value)));

    /// <summary>
    /// A definition whose label names its key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="required">Whether it is required.</param>
    /// <returns>The definition.</returns>
    private static DocumentFieldDefinition Field(string key, DocumentFieldKind kind, bool required = false) => new(key, $"Поле {key}", kind, required, null, []);
}
