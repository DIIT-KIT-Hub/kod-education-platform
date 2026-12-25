using ODC.Modules.Documents.Composition.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A converter the test turns on and answers for.
/// </summary>
internal sealed class ScriptedConverter : IDocumentConverter
{
    /// <summary>
    /// Gets or sets what the converter answers; null while there is none.
    /// </summary>
    public Result<byte[]>? Answer { get; set; }

    /// <summary>
    /// Gets the files it was given.
    /// </summary>
    public List<byte[]> Given { get; } = [];

    /// <inheritdoc />
    public bool IsConfigured => Answer is not null;

    /// <inheritdoc />
    public Task<Result<byte[]>> ToPdfAsync(byte[] docx, CancellationToken cancellationToken)
    {
        Given.Add(docx);
        return Task.FromResult(Answer!);
    }
}
