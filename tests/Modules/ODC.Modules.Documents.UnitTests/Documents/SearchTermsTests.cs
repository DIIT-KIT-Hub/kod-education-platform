using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// What a search asks PostgreSQL for: a word of the dictionary in all of its forms, any other by its beginning, a phrase as
/// it was typed, and nothing a person types as an operator.
/// </summary>
public sealed class SearchTermsTests
{
    /// <summary>
    /// The query of «договір».
    /// </summary>
    private const string Contract = "(договір | договорі | договорові | договору | договором | договорів | договорам | договорами | договорах | договори)";

    [Theory]
    [InlineData("Договір", Contract, "договір")]
    [InlineData("наказ НАКАЗ рнокпп", "(наказ | наказові | наказом | наказі | наказу | наказів | наказам | наказами | наказах | накази) & рнокпп:*", "наказ & рнокпп:*")]
    [InlineData("п'яти", "((п & яти) | (п & ята) | (п & ятою) | (п & яту) | (п & яті) | (п & ят) | (п & ятам) | (п & ятами) | (п & ятах) | (п & ять) | (п & ятьом) | (п & ятьма) | (п & ятьома) | (п & ятьох))", "(п & яти)")]
    [InlineData("пʼять", "((п & ять) | (п & яти) | (п & ятьом) | (п & ятьма) | (п & ятьома) | (п & ятьох))", "(п & ять)")]
    public void A_known_word_is_looked_for_in_every_form_and_as_it_was_typed(string search, string query, string exact)
    {
        var terms = Parse(search)!;

        Assert.Equal(query, terms.Query);
        Assert.Equal(exact, terms.ExactQuery);
    }

    [Theory]
    [InlineData("догов", "догов:*")]
    [InlineData("догов*", "догов:*")]

    // A word of the dictionary with an asterisk is the beginning of others.
    [InlineData("договір*", "договір:*")]
    [InlineData("п’ять*", "п:* & ять:*")]
    [InlineData("зайвенко", "зайвенко:*")]
    [InlineData("d & !f | (g) <-> j:* '", "d:* & f:* & g:* & j:*")]
    [InlineData("01-02/2026", "01:* & 02:* & 2026:*")]
    [InlineData("1 2 3 4 5 6 7 8 9 d f g", "1:* & 2:* & 3:* & 4:* & 5:* & 6:* & 7:* & 8:* & 9:* & d:*")]

    // The letters a scan and a keyboard mix up count as one: a Latin letter as the Cyrillic one its capital looks like.
    [InlineData("PHOKПП OPH", "рнокпп:* & орн:*")]
    [InlineData("Contract bank", "соnтrаст:* & ваnк:*")]
    public void Any_other_word_is_looked_for_by_its_beginning(string search, string query)
    {
        var terms = Parse(search)!;

        Assert.Equal(query, terms.Query);
        Assert.Null(terms.ExactQuery);
    }

    [Theory]
    [InlineData("\"на підставі наказу\"", "(на <-> підставі <-> наказу)")]
    [InlineData("«На підставі, наказу»", "(на <-> підставі <-> наказу)")]
    [InlineData("“на підставі” „підставі наказу“", "(на <-> підставі) & (підставі <-> наказу)")]
    [InlineData("„на підставі” рнокпп", "(на <-> підставі) & рнокпп:*")]
    [InlineData("\"на підставі", "(на <-> підставі)")]
    [InlineData("«п'ять»", "(п <-> ять)")]
    [InlineData("\"Наказ\"", "наказ")]
    [InlineData("\"1 2 3 4 5 6 7 8 9 10 11\" 12", "(1 <-> 2 <-> 3 <-> 4 <-> 5 <-> 6 <-> 7 <-> 8 <-> 9 <-> 10)")]
    public void A_phrase_in_quotes_is_looked_for_as_it_was_typed(string search, string query)
    {
        var terms = Parse(search)!;

        Assert.Equal(query, terms.Query);
        Assert.Null(terms.ExactQuery);
        Assert.Contains(terms.Terms, static t => t.IsPhrase);
        Assert.DoesNotContain(terms.Terms, static t => t.IsExpanded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("&|!:*()\\")]
    [InlineData("«» \"\"")]
    [InlineData("'ʼ`")]
    public void Without_a_word_there_is_nothing_to_look_for(string? search) => Assert.Null(Parse(search));

    [Fact]
    public void Latin_letters_the_other_g_and_a_stress_mark_do_not_hide_a_known_word()
    {
        // «o», «p» and «i» are Latin here; the exact form is the folded one, as the index has it.
        Assert.Equal("договір", Parse("дoгoвip")!.ExactQuery);
        Assert.Contains(" | гудзя | ", Parse("Ґудзь")!.Query, StringComparison.Ordinal);
        Assert.Contains(" | ганку | ", Parse("ганок")!.Query, StringComparison.Ordinal);
        Assert.Equal(Contract, Parse("до\u0301говір")!.Query);
    }

    [Fact]
    public void A_word_has_at_most_so_many_forms()
    {
        var terms = SearchTerms.Parse("слово", new ScriptedForms(static word => [.. Enumerable.Range(0, 200).Select(n => word + Letters(n)), word]))!;

        var term = Assert.Single(terms.Terms);
        Assert.Equal(SearchTerms.MaxForms, term.Alternatives.Count);
        Assert.Equal(["слово"], term.Alternatives[0]);
        Assert.Equal("слово", terms.ExactQuery);
    }

    [Fact]
    public void A_word_whose_forms_find_no_room_in_the_query_is_looked_for_by_its_beginning()
    {
        // 128 forms each: four words fit, and the fifth does not.
        var forms = new ScriptedForms(static word => [.. Enumerable.Range(0, 200).Select(n => word + Letters(n))]);
        var terms = SearchTerms.Parse("а б в г д е", forms)!;

        Assert.Equal([false, false, false, false, true, true], terms.Terms.Select(static t => t.IsPrefix));
        Assert.EndsWith(" & д:* & е:*", terms.Query, StringComparison.Ordinal);
        Assert.InRange(terms.Terms.Sum(static t => t.Alternatives.Sum(static a => a.Count)), 1, SearchTerms.MaxQueryWords);
    }

    [Fact]
    public void A_form_the_dictionary_writes_with_other_characters_brings_none_of_them_into_the_query()
    {
        var terms = SearchTerms.Parse("слово", new ScriptedForms(static _ => ["сло & во", "!", "слово:*", "сло|ва"]))!;

        Assert.Equal("(слово | (сло & во) | (сло & ва))", terms.Query);
    }

    [Fact]
    public void Whatever_is_typed_only_letters_and_digits_reach_the_query()
    {
        const string signs = "&|!():*<->'\"\\«»“”„`ʼ’ \t%_;,.\u0301\uFFFE\uD83D";
        string[] words = ["договір", "п'ять", "PHOK", "15", "догов", "ґанок", "x"];
        var random = new Random(20270102);
        for (var round = 0; round < 2_000; round++)
        {
            var search = string.Concat(Enumerable.Range(0, random.Next(1, 30)).Select(_ => random.Next(3) == 0 ? words[random.Next(words.Length)] : signs[random.Next(signs.Length)].ToString()));
            if (Parse(search) is not { } terms)
            {
                continue;
            }

            var lexemes = terms.Terms.SelectMany(static t => t.Alternatives).SelectMany(static a => a).ToList();
            Assert.All(lexemes, static lexeme => Assert.True(lexeme.Length > 0 && lexeme.All(SearchTerms.IsWordCharacter), lexeme));
            Assert.All(terms.Terms, static t => Assert.True(t.Alternatives.Count > 0 && t.Alternatives.All(static a => a.Count > 0)));
            Assert.InRange(terms.Terms.Count, 1, SearchTerms.MaxWords);
        }
    }

    [Theory]
    [InlineData("договір", "Копія договору оренди", "Копія \uE000договору\uE001 оренди")]
    [InlineData("договір", "Договірний відділ", null)]
    [InlineData("догов*", "Договірний відділ", "\uE000Договірний\uE001 відділ")]
    [InlineData("п'ять", "Через п’яти днів, п 5", "Через \uE000п\uE001’\uE000яти\uE001 днів, п 5")]
    [InlineData("\"підставі наказу\"", "На підставі, НАКАЗУ і підставі", "На \uE000підставі\uE001, \uE000НАКАЗУ\uE001 і підставі")]
    [InlineData("\"підставі наказу\" наказ", "На підставі наказу, наказ", "На \uE000підставі\uE001 \uE000наказу\uE001, \uE000наказ\uE001")]
    [InlineData("\"підставі наказу\"", "наказу на підставі", null)]
    public void A_snippet_marks_what_the_index_finds(string search, string text, string? snippet)
        => Assert.Equal(snippet, SnippetText.Cut(text, Parse(search)!));

    /// <summary>
    /// Reads a search with the real dictionary.
    /// </summary>
    /// <param name="search">What was typed.</param>
    /// <returns>The terms, or <see langword="null"/>.</returns>
    private static SearchTerms? Parse(string? search) => SearchTerms.Parse(search, SharedWordForms.Instance);

    /// <summary>
    /// Writes a number in two letters.
    /// </summary>
    /// <param name="number">The number, below 1024.</param>
    /// <returns>The letters, different for every number.</returns>
    private static string Letters(int number) => $"{(char)('а' + (number / 32))}{(char)('а' + (number % 32))}";

    /// <summary>
    /// A dictionary that knows every word and gives the forms a test names.
    /// </summary>
    /// <param name="forms">The forms of a word.</param>
    private sealed class ScriptedForms(Func<string, IReadOnlyList<string>> forms) : IWordForms
    {
        /// <inheritdoc />
        public IReadOnlyList<string>? FindForms(ReadOnlySpan<char> word) => forms(word.ToString());
    }
}
