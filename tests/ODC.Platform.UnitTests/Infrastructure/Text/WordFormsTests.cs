using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ODC.Platform.Infrastructure.Morphology;

namespace ODC.Platform.UnitTests.Infrastructure.Text;

/// <summary>
/// The embedded Ukrainian dictionary: the very archive its authors publish, and the forms of a word it gives. A new version
/// changes the pinned numbers here (<c>src/ODC.Platform/Infrastructure/Morphology/README.md</c>).
/// </summary>
public sealed class WordFormsTests
{
    /// <summary>
    /// The SHA-256 of the archive of version <see cref="WordForms.DictionaryVersion"/>.
    /// </summary>
    private const string ArchiveSha256 = "043ae50d3a30beda0d4aa67562fdbee576e2f862eb6120357c1e5ae5ed3d5e9e";

    [Fact]
    public async Task The_embedded_archive_is_the_published_one()
    {
        await using var archive = typeof(WordForms).Assembly.GetManifestResourceStream(WordForms.ArchiveName);

        Assert.NotNull(archive);
        Assert.Equal("6.8.6", WordForms.DictionaryVersion);
        Assert.Equal(ArchiveSha256, Convert.ToHexStringLower(await SHA256.HashDataAsync(archive, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void Every_word_without_a_hyphen_and_every_rule_is_read()
    {
        var dictionary = ((WordForms)SharedWordForms.Instance).Dictionary;

        Assert.Equal(320_270, dictionary.WordCount);
        Assert.Equal(5_710, dictionary.RuleCount);
    }

    [Theory]
    [InlineData("договору", "договір договори договором договорів")]
    [InlineData("року", "рік роки років роком")]
    [InlineData("людей", "людина людини люди людям людьми")]
    [InlineData("столу", "стіл столи столом столів")]
    [InlineData("дня", "день дні днів днем")]
    [InlineData("сторін", "сторона сторони стороною стороні")]
    [InlineData("робіт", "робота роботи роботою роботі")]
    [InlineData("шкіл", "школа школи школою школі")]
    [InlineData("рішенням", "рішення рішень рішеннями")]
    [InlineData("відповідей", "відповідь відповіді відповіддю")]
    [InlineData("затвердили", "затвердити затвердив затвердила затверджу затвердить")]
    [InlineData("йшов", "йти йшла йшли йдуть")]
    [InlineData("угоди", "угода угод угодою угоді")]
    [InlineData("наказом", "наказ накази наказу наказів")]

    // What the dictionary keeps as words of their own is linked by the supplement, in both directions.
    [InlineData("дитини", "дитина діти дітей")]
    [InlineData("очима", "око ока очей оці")]
    [InlineData("діти", "дитина дитини дітей дітям")]
    [InlineData("дитиною", "діти дітей дітьми")]
    [InlineData("очей", "око очі оком очима")]
    [InlineData("око", "очі очей")]
    [InlineData("друзів", "друг друзі другом друзям")]
    [InlineData("друг", "друзі друзів")]
    [InlineData("дівчат", "дівчина дівчата дівчині")]
    [InlineData("небесах", "небо небеса неба")]
    public void A_word_gives_all_of_its_forms(string word, string expected)
    {
        var forms = Find(word);

        Assert.NotNull(forms);
        Assert.Contains(word, forms);
        Assert.Empty(expected.Split(' ').Except(forms, StringComparer.Ordinal));
        Assert.Equal(forms.Count, forms.Distinct(StringComparer.Ordinal).Count());
        Assert.InRange(forms.Count, 1, HunspellDictionary.MaxForms);
    }

    [Fact]
    public void A_word_of_the_same_look_is_not_taken_for_a_form()
    {
        Assert.DoesNotContain("договірний", Find("договір")!);
        Assert.DoesNotContain("друг", Find("друга")!);
    }

    [Theory]
    [InlineData("п'яти")]
    [InlineData("п’яти")]
    [InlineData("пʼяти")]
    [InlineData("п`яти")]
    [InlineData("П'ЯТИ")]
    [InlineData("п'я\u0301ти")]
    public void The_apostrophe_the_case_and_a_stress_mark_do_not_matter(string word)
    {
        var forms = Find(word)!;

        Assert.Contains("п'ять", forms);
        Assert.Contains("п'яти", forms);
    }

    [Fact]
    public void A_word_with_one_letter_is_found_where_the_dictionary_has_the_other()
    {
        Assert.Contains("ґанку", Find("ганок")!);
        Assert.Contains("ґрати", Find("грат")!);
        Assert.Contains("ґудзя", Find("ґудзь")!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\u0301")]
    [InlineData("'")]
    [InlineData("рнокпп")]
    [InlineData("зайвенко")]
    [InlineData("догов")]
    [InlineData("pdf")]
    [InlineData("2027")]
    [InlineData("договip")]
    [InlineData("наказ1")]
    [InlineData("науково-дослідний")]
    [InlineData("наказ наказ")]
    public void What_is_no_word_of_the_dictionary_has_no_forms(string word) => Assert.Null(Find(word));

    [Fact]
    public void A_word_of_any_length_is_answered()
    {
        Assert.Null(Find(new string('г', 40)));
        Assert.Null(Find(new string('а', 41)));
        Assert.Null(Find(new string('а', 1_000_000)));
    }

    [Fact]
    public void The_dictionary_is_small_and_quick()
    {
#pragma warning disable S1215 // The test measures what the dictionary keeps, which only a collection tells.
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var watch = Stopwatch.StartNew();
        var forms = new WordForms();
        Assert.NotNull(forms.FindForms("договору"));
        var loading = watch.Elapsed;

        // Generous limits, since other tests run at the same time. Measured on 2027-01-02 on a loaded laptop: read in 1.5 s,
        // 10.6 MB kept, 0.09 ms for a word of fourteen forms; the output of the test tells what this run measured.
        Assert.InRange(loading, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        var kept = GC.GetTotalMemory(forceFullCollection: true) - before;
        Assert.InRange(kept, long.MinValue, 64L * 1024 * 1024);
#pragma warning restore S1215

        watch.Restart();
        for (var i = 0; i < 10_000; i++)
        {
            _ = forms.FindForms("договору");
        }

        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Read in {loading.TotalMilliseconds:F0} ms, keeps {kept / 1024d / 1024d:F1} MB, a word takes {watch.Elapsed.TotalMilliseconds / 10:F1} µs.");
        GC.KeepAlive(forms);
    }

    [Fact]
    public async Task Requests_that_come_together_get_one_dictionary()
    {
        var forms = new WordForms();

        var found = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => forms.Dictionary, TestContext.Current.CancellationToken)));

        Assert.All(found, dictionary => Assert.Same(found[0], dictionary));
    }

    [Theory]
    [InlineData("проекту", "проєкт проєкту проект проекти проєктів проектів")]
    [InlineData("проєкт", "проекту проектом проєктом")]
    [InlineData("проектування", "проєктування проєктуванням проектуванням")]
    public void A_word_written_in_two_ways_is_found_in_both(string word, string expected)
    {
        var forms = Find(word)!;

        Assert.Equal(word, forms[0]);
        Assert.Empty(expected.Split(' ').Except(forms, StringComparer.Ordinal));
        Assert.Equal(forms.Count, forms.Distinct(StringComparer.Ordinal).Count());
        Assert.Null(Find("проекк"));
    }

    [Fact]
    public void A_group_of_the_supplement_brings_no_other_word_written_the_same()
    {
        // «діти» is also a verb with the forms «діло» and «діла», and «друга» far more often «другий» than «друг».
        Assert.DoesNotContain("діло", Find("дитина")!);
        Assert.DoesNotContain("діла", Find("діти")!);
        Assert.DoesNotContain("дитина", Find("діло")!);
        Assert.Contains("друга", Find("друзів")!);
        Assert.Contains("другий", Find("друга")!);
        Assert.DoesNotContain("друзі", Find("друга")!);
        Assert.DoesNotContain("очей", Find("оці")!);
    }

    [Fact]
    public void A_line_that_is_not_understood_is_passed_over()
    {
        const string rules = "SET UTF-8\nSFX a Y 3\nSFX a 0 у .\nSFX a 0 ом [р\nSFX ab 0 и .\nSFX a\nSFX a р рам [^а]р";
        const string words = "4\n+cs=abc\nтвір/a\n\n/a\nавто-мото/a\nтвір";
        using var archive = Archive(rules, words);
        using var supplement = new MemoryStream(Encoding.UTF8.GetBytes("# примітка\n\nвитвір утвір | твір\n~ ві ви\n~ зайве\n"));

        var dictionary = HunspellDictionary.Load(archive, supplement);

        Assert.Equal((1, 2), (dictionary.WordCount, dictionary.RuleCount));

        // A part written in two ways («ві» and «ви» here) gives every form in both.
        Assert.Equal(["твіру", "твір", "твірам", "твиру", "твир", "твирам"], dictionary.FindForms("твіру")!);

        // A word of the supplement is answered by its group alone; one after the bar is in it without standing for it.
        Assert.Equal(["утвір", "витвір", "твір", "утвир", "витвир", "твир"], dictionary.FindForms("утвір")!);
        Assert.Equal(["твір", "твіру", "твірам", "твир", "твиру", "твирам"], dictionary.FindForms("твір")!);
        Assert.Equal(["твиру", "твір", "твіру", "твірам", "твир", "твирам"], dictionary.FindForms("твиру")!);
        Assert.Null(dictionary.FindForms("авто"));
    }

    /// <summary>
    /// Finds the forms of a word.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>The forms, or <see langword="null"/>.</returns>
    private static IReadOnlyList<string>? Find(string word) => SharedWordForms.Instance.FindForms(word);

    /// <summary>
    /// Packs a dictionary.
    /// </summary>
    /// <param name="rules">Its rules.</param>
    /// <param name="words">Its words.</param>
    /// <returns>The archive.</returns>
    private static MemoryStream Archive(string rules, string words)
    {
        var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[] { ("uk_UA.aff", rules), ("uk_UA.dic", words) })
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        archive.Position = 0;
        return archive;
    }
}
