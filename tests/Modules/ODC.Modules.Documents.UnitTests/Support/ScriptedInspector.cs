using ODC.Modules.Documents.Signing.Services;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The inspection of files signed outside the cabinet as a test sets it: the real one, an answer of its own, or none.
/// </summary>
internal sealed class ScriptedInspector : ISignatureInspector
{
    /// <summary>
    /// Gets or sets the inspection that answers.
    /// </summary>
    public ISignatureInspector? Inner { get; set; }

    /// <summary>
    /// Gets or sets the refusal answered instead.
    /// </summary>
    public Error? Refusal { get; set; }

    /// <summary>
    /// Gets the files that were inspected, in order.
    /// </summary>
    public List<SignedContainer> Inspected { get; } = [];

    /// <inheritdoc />
    public async Task<Result<InspectedContainer>> InspectAsync(SignedContainer container, CancellationToken cancellationToken)
    {
        Inspected.Add(container);
        if (Refusal is { } refusal)
        {
            return refusal;
        }

        return Inner is { } inner
            ? await inner.InspectAsync(container, cancellationToken)
            : throw new InvalidOperationException("The test set no inspection.");
    }
}
