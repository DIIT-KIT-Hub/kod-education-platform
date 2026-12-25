using ODC.Platform.Infrastructure.Email;

namespace ODC.Web.Hosting;

/// <content>
/// The command that checks what protects the letters of the cabinet from forgery.
/// </content>
internal static partial class OperatorCommands
{
    /// <summary>
    /// Runs <c>email domain</c>: prints the SPF, DMARC and DKIM records of the sender's domain. It changes nothing.
    /// </summary>
    /// <param name="sender">Reads the records.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 1 when SPF or DMARC is missing or invalid, a named DKIM key is not there, or nothing could be read.</returns>
    private static async Task<int> RunEmailDomainAsync(SenderDomain sender, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (sender.Find() is not { } domain)
        {
            await error.WriteLineAsync("Email:FromAddress is not set, so there is no domain to check.".AsMemory(), cancellationToken);
            return 1;
        }

        SenderDomainReport report;
        try
        {
            report = await sender.CheckAsync(domain, cancellationToken);
        }
        catch (IOException exception)
        {
            await error.WriteLineAsync(exception.Message.AsMemory(), cancellationToken);
            return 1;
        }

        await output.WriteLineAsync($"The letters come from {report.Domain}.".AsMemory(), cancellationToken);
        foreach (var finding in report.Findings)
        {
            await output.WriteLineAsync(finding.AsMemory(), cancellationToken);
        }

        if (!report.Protected)
        {
            await error.WriteLineAsync("Anybody can write in the name of this domain unnoticed. Repair the records before Documents:External:SenderDomainVerified is set.".AsMemory(), cancellationToken);
            return 1;
        }

        await output.WriteLineAsync("Now send a letter to a mailbox of another provider and see that its headers say spf=pass, dkim=pass and dmarc=pass.".AsMemory(), cancellationToken);
        return 0;
    }
}
