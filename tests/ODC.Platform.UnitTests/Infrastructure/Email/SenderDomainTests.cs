using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.UnitTests.Infrastructure.Email;

/// <summary>
/// What the command <c>email domain</c> finds in the records of the sender's domain.
/// </summary>
public sealed class SenderDomainTests
{
    /// <summary>
    /// A record that names the servers of the domain.
    /// </summary>
    private const string Spf = "v=spf1 include:mail.example -all";

    [Theory]
    [InlineData(Spf, "v=DMARC1; p=reject", true, "p=reject")]
    [InlineData(Spf, "v=DMARC1; p=none", true, "weak")]
    [InlineData(Spf, "v=DMARC1; rua=mailto:a@b.example", false, "no valid policy")]
    [InlineData(Spf, null, false, "DMARC: missing")]
    [InlineData(null, "v=DMARC1; p=reject", false, "SPF: missing")]
    [InlineData("v=spf1 +all", "v=DMARC1; p=reject", false, "every server")]
    [InlineData("v=spf10 -all", "v=DMARC1; p=reject", false, "SPF: missing")]
    public async Task The_records_decide(string? spf, string? dmarc, bool isProtected, string finding)
    {
        var records = new Records();
        records.Add("mail.org.example", spf);
        records.Add("_dmarc.mail.org.example", dmarc);

        var report = await Check(records);

        Assert.Equal(isProtected, report.Protected);
        Assert.Contains(report.Findings, f => f.Contains(finding, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("v=DMARC1; p=reject; sp=none", "weak")]
    [InlineData("v=DMARC1; p=quarantine", "p=quarantine")]
    public async Task The_policy_of_the_domain_above_holds_for_one_without_its_own(string dmarc, string finding)
    {
        var records = new Records();
        records.Add("mail.org.example", Spf);
        records.Add("_dmarc.org.example", dmarc);

        var report = await Check(records);

        Assert.True(report.Protected);
        Assert.Contains(report.Findings, f => f.Contains(finding, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_records_count_as_none()
    {
        var records = new Records();
        records.Add("mail.org.example", Spf);
        records.Add("mail.org.example", "v=spf1 -all");
        records.Add("_dmarc.mail.org.example", "v=DMARC1; p=reject");

        Assert.False((await Check(records)).Protected);
    }

    [Theory]
    [InlineData("v=DKIM1; k=rsa; p=MIIB", true)]
    [InlineData("v=DKIM1; p=", false)]
    [InlineData(null, false)]
    public async Task A_named_selector_must_have_its_key(string? key, bool isProtected)
    {
        var records = new Records();
        records.Add("mail.org.example", Spf);
        records.Add("_dmarc.mail.org.example", "v=DMARC1; p=reject");
        records.Add("mail2026._domainkey.mail.org.example", key);

        Assert.Equal(isProtected, (await Check(records, "mail2026")).Protected);
    }

    [Theory]
    [InlineData("odc@Mail.Org.Example", "mail.org.example")]
    [InlineData("odc@", null)]
    [InlineData(null, null)]
    public void The_domain_is_that_of_the_senders_address(string? address, string? domain)
        => Assert.Equal(domain, new SenderDomain(Options.Create(new EmailOptions { FromAddress = address }), new Records()).Find());

    [Fact]
    public void Every_letter_leads_to_the_page_about_the_letters()
    {
        var letter = EmailLayout.Render("a@example.com", "А", EmailPriority.Notice, new EmailContent("Тема", "Мітка", "Заголовок", "Вступ", [], null, null, null, "Підпис"));

        var queued = EmailLayout.WithSite(letter, "https://odc.example/");

        Assert.Contains("https://odc.example/about-emails", queued.Text, StringComparison.Ordinal);
        Assert.Contains("href=\"https://odc.example/about-emails\"", queued.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("site.invalid", queued.Text + queued.Html, StringComparison.Ordinal);
    }

    /// <summary>
    /// Checks the domain of the tests.
    /// </summary>
    /// <param name="records">Its records.</param>
    /// <param name="selector">The selector of DKIM.</param>
    /// <returns>What was found.</returns>
    private static Task<SenderDomainReport> Check(Records records, string? selector = null)
        => new SenderDomain(Options.Create(new EmailOptions { DkimSelector = selector }), records).CheckAsync("mail.org.example", TestContext.Current.CancellationToken);

    /// <summary>
    /// The records of the tests.
    /// </summary>
    private sealed class Records : IDomainRecords
    {
        /// <summary>
        /// The texts by their names.
        /// </summary>
        private readonly List<(string Name, string Text)> _texts = [];

        /// <summary>
        /// Publishes a record.
        /// </summary>
        /// <param name="name">Its name.</param>
        /// <param name="text">The text, or <see langword="null"/> for none.</param>
        public void Add(string name, string? text)
        {
            if (text is not null)
            {
                _texts.Add((name, text));
            }
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<string>> ReadTextAsync(string name, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>([.. _texts.Where(t => t.Name == name).Select(static t => t.Text)]);
    }
}
