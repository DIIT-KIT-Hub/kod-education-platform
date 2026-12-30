using System.Text;
using ODC.Web.Reports;

namespace ODC.Web.UnitTests.Reports;

/// <summary>
/// What is taken from a report about the Content-Security-Policy (audit WEB-07): anybody may send one, so only known
/// directives, no path or query of an address, and bounded texts reach the log.
/// </summary>
public sealed class CspReportsTests
{
    [Theory]
    [InlineData("""{"csp-report":{"effective-directive":"script-src-elem","blocked-uri":"https://evil.example/a.js?x=1","document-uri":"https://odc.example.com/o/ORG/documents/1?token=2"}}""", "script-src-elem", "https://evil.example", "/o/ORG/documents/1")]
    [InlineData("""{"csp-report":{"violated-directive":"style-src 'self'","blocked-uri":"inline","document-uri":"https://odc.example.com/"}}""", "style-src", "inline", "/")]
    [InlineData("""{"csp-report":{"effective-directive":"made-up","blocked-uri":"data:text/html,x","document-uri":"nonsense"}}""", "other", "data", "")]
    [InlineData("""{"csp-report":{"effective-directive":7,"blocked-uri":[]}}""", "other", "", "")]
    public void A_report_is_read_without_what_an_address_may_hold(string report, string directive, string blocked, string page)
        => Assert.Equal((directive, blocked, page, true), Assert.Single(CspReports.Read(Encoding.UTF8.GetBytes(report))));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("[7]")]
    [InlineData("""[{"type":"deprecation","body":{"effectiveDirective":"img-src"}}]""")]
    [InlineData("""[{"type":"csp-violation","body":"text"}]""")]
    [InlineData("""{"csp-report":"text"}""")]
    [InlineData("""{"csp-report":{"effective-directive":"\ud800"}}""")]
    public void Anything_else_is_no_report(string report)
        => Assert.Empty(CspReports.Read(Encoding.UTF8.GetBytes(report)));

    [Fact]
    public void A_list_of_the_reporting_api_is_read_report_by_report()
    {
        const string Reports = """
            [
                {"type":"csp-violation","age":10,"url":"https://odc.example.com/news/1?x=1","body":{"effectiveDirective":"script-src-elem","blockedURL":"https://evil.example/a.js?x=1","documentURL":"https://odc.example.com/news/1?x=1","disposition":"enforce"}},
                {"type":"deprecation","body":{"id":"x"}},
                {"type":"csp-violation","age":20,"url":"https://odc.example.com/","body":{"effectiveDirective":"require-trusted-types-for","blockedURL":"trusted-types-sink","documentURL":"https://odc.example.com/","disposition":"report"}}
            ]
            """;

        Assert.Equal(
            [("script-src-elem", "https://evil.example", "/news/1", true), ("require-trusted-types-for", "trusted-types-sink", "/", false)],
            CspReports.Read(Encoding.UTF8.GetBytes(Reports)));
    }

    [Theory]
    [InlineData("https://odc.example.com/verify/ORG-0123-4567", "/verify/***")]
    [InlineData("https://odc.example.com/o/ORG/verify/ORG-0123-4567?x=1", "/o/ORG/verify/***")]
    public void The_code_of_a_printed_copy_stays_out_of_a_report(string address, string page)
    {
        // Review R4-E03: the log keeps every other address without the code, but a report wrote the page as it came.
        var report = $$$"""{"csp-report":{"effective-directive":"require-trusted-types-for","blocked-uri":"trusted-types-sink","document-uri":"{{{address}}}"}}""";

        Assert.Equal(page, Assert.Single(CspReports.Read(Encoding.UTF8.GetBytes(report))).Page);
    }

    [Fact]
    public void A_long_value_is_cut()
    {
        var report = $$$"""{"csp-report":{"effective-directive":"img-src","blocked-uri":"{{{new string('a', 5000)}}}","document-uri":"https://odc.example.com/{{{new string('b', 5000)}}}"}}""";

        var read = Assert.Single(CspReports.Read(Encoding.UTF8.GetBytes(report)));

        Assert.Equal(200, read.Blocked.Length);
        Assert.Equal(200, read.Page.Length);
    }
}
