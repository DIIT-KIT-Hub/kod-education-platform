using System.Diagnostics;
using ODC.Web.Telemetry;

namespace ODC.Web.UnitTests.Telemetry;

/// <summary>
/// What the spans leave out before the collector gets them (review R4-C05): the path of every outgoing address and the
/// text of a statement about secrets.
/// </summary>
public sealed class SpanRedactionTests
{
    [Theory]
    [InlineData("url.full")]
    [InlineData("http.url")]
    public void An_outgoing_call_names_only_its_server(string tag)
    {
        // The service of breached passwords is asked by the first five digits of the new password's hash.
        using var redactor = new OutgoingAddressRedactor();
        using var span = Client();
        span.SetTag(tag, "https://api.pwnedpasswords.com/range/21BD1");
        span.SetTag("url.path", "/range/21BD1");
        span.SetTag("server.address", "api.pwnedpasswords.com");

        redactor.OnEnd(span);

        Assert.Equal("https://api.pwnedpasswords.com/", span.GetTagItem(tag));
        Assert.Equal("api.pwnedpasswords.com", span.GetTagItem("server.address"));
        Assert.DoesNotContain(span.TagObjects, static t => t.Value?.ToString()?.Contains("21BD1", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("https://ca.example.ua:8443/ocsp/MFkwVzBV?x=1#y", "https://ca.example.ua:8443/")]
    [InlineData("http://somebody:secret@ca.example.ua/crl", "http://ca.example.ua/")]
    [InlineData("/range/21BD1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Of_an_address_the_scheme_the_host_and_the_port_stay(string? address, string? server)
        => Assert.Equal(server, OutgoingAddressRedactor.ServerOf(address));

    [Fact]
    public void A_request_the_cabinet_serves_keeps_its_path()
    {
        using var redactor = new OutgoingAddressRedactor();
        using var span = new Activity("GET");
        span.Start();
        span.SetTag("url.path", "/api/v1/news");

        redactor.OnEnd(span);

        Assert.Equal("/api/v1/news", span.GetTagItem("url.path"));
    }

    [Theory]
    [InlineData("url.path")]
    [InlineData("http.target")]
    public void The_code_of_a_printed_copy_is_no_part_of_a_served_request(string tag)
    {
        using var redactor = new IncomingAddressRedactor();
        using var span = new Activity("GET");
        span.Start();
        span.SetTag(tag, "/api/v1/verification/ORG-0123-4567");

        redactor.OnEnd(span);

        Assert.Equal("/api/v1/verification/***", span.GetTagItem(tag));
    }

    [Theory]
    [InlineData("ALTER ROLE odc_app PASSWORD 'SCRAM-SHA-256$4096:x'")]
    [InlineData("UPDATE users SET password_hash = $1, security_stamp = $2 WHERE id = $3")]
    [InlineData("UPDATE users SET security_stamp = $1 WHERE id = $2")]
    [InlineData("INSERT INTO user_tokens (user_id, login_provider, name, value) VALUES ($1, $2, $3, $4)")]
    [InlineData("UPDATE refresh_token_families SET generation = $1")]
    [InlineData("INSERT INTO activation_challenges (id) VALUES ($1)")]
    [InlineData("SELECT p.value FROM platform_secrets AS p")]
    [InlineData("SELECT d.xml FROM data_protection_keys AS d")]
    [InlineData("UPDATE organizations SET file_key = $1")]
    public void A_statement_about_secrets_loses_its_text(string statement)
    {
        using var redactor = new SecretStatementRedactor();
        using var span = Client();
        span.SetTag("db.query.text", statement);
        redactor.OnStart(span);
        span.SetStatus(ActivityStatusCode.Error, "syntax error at or near \"SCRAM-SHA-256$4096:x\"");

        redactor.OnEnd(span);

        Assert.Null(span.GetTagItem("db.query.text"));
        Assert.True(span.GetTagItem("odc.db.statement_redacted") is true);
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Null(span.StatusDescription);
    }

    [Fact]
    public void Any_other_statement_keeps_its_text()
    {
        using var redactor = new SecretStatementRedactor();
        using var span = Client();
        span.SetTag("db.query.text", "SELECT d.id, d.title FROM documents AS d WHERE d.id = $1");
        span.SetStatus(ActivityStatusCode.Error, "canceling statement due to statement timeout");

        redactor.OnEnd(span);

        Assert.Equal("SELECT d.id, d.title FROM documents AS d WHERE d.id = $1", span.GetTagItem("db.query.text"));
        Assert.NotNull(span.StatusDescription);
    }

    /// <summary>
    /// Begins the span of an outgoing call.
    /// </summary>
    /// <returns>The span.</returns>
    private static Activity Client()
    {
        // Only a source gives a span its kind, and only while somebody listens to it.
        using var source = new ActivitySource("ODC.Web.UnitTests.SpanRedaction");
        using var listener = new ActivityListener
        {
            ShouldListenTo = heard => ReferenceEquals(heard, source),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return source.StartActivity("outgoing", ActivityKind.Client) ?? throw new InvalidOperationException("The span was not started.");
    }
}
