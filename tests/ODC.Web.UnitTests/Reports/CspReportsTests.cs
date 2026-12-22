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
        => Assert.Equal((directive, blocked, page), CspReports.Read(Encoding.UTF8.GetBytes(report)));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"csp-report":"text"}""")]
    [InlineData("""{"csp-report":{"effective-directive":"\ud800"}}""")]
    public void Anything_else_is_no_report(string report)
        => Assert.Null(CspReports.Read(Encoding.UTF8.GetBytes(report)));

    [Fact]
    public void A_long_value_is_cut()
    {
        var report = $$$"""{"csp-report":{"effective-directive":"img-src","blocked-uri":"{{{new string('a', 5000)}}}","document-uri":"https://odc.example.com/{{{new string('b', 5000)}}}"}}""";

        var read = Assert.NotNull(CspReports.Read(Encoding.UTF8.GetBytes(report)));

        Assert.Equal(200, read.Blocked.Length);
        Assert.Equal(200, read.Page.Length);
    }
}
