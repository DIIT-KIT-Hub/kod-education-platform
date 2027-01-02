using System.Text;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The check by the trusted lists of the EU as a test sets it; none is configured at first.
/// </summary>
internal sealed class ScriptedEuropeanValidator : IEuropeanValidator
{
    /// <inheritdoc />
    public bool IsConfigured { get; set; }

    /// <summary>
    /// Gets or sets what the service answers.
    /// </summary>
    public EuropeanValidationAnswer Answer { get; set; } = new(EuropeanValidationResult.Unavailable);

    /// <summary>
    /// Gets the files it was asked about, each with the original and the time it was given.
    /// </summary>
    public List<(byte[] Signed, byte[] Original, TimeSpan Limit)> Asked { get; } = [];

    /// <summary>
    /// An answer about the given signatures.
    /// </summary>
    /// <param name="mark">What tells its reports from others.</param>
    /// <param name="findings">The conclusions.</param>
    /// <returns>The answer.</returns>
    public static EuropeanValidationAnswer Done(string mark, params EuropeanFinding[] findings)
        => new(
            EuropeanValidationResult.Done,
            new EuropeanValidation(findings, DocumentWorld.Start.AddHours(-1), Encoding.UTF8.GetBytes($"<ValidationReport>{mark}</ValidationReport>"), Encoding.UTF8.GetBytes($"%PDF-1.4 {mark}")));

    /// <inheritdoc />
    public Task<EuropeanValidationAnswer> ValidateAsync(ReadOnlyMemory<byte> signed, ReadOnlyMemory<byte> original, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        Asked.Add((signed.ToArray(), original.ToArray(), timeLimit));
        return Task.FromResult(Answer);
    }
}
