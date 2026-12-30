using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// An import of a module, run by the loading service (ADR 0012) in a scope of its own as the person who gave the file: their
/// organization, their permissions of that moment, their language and their name in the audit trail. It sends the module's
/// own command through the pipeline, so an import in the background keeps every rule of the module; it never decides by
/// itself who may do what. Registered with <c>AddImportJob&lt;T&gt;(kind)</c>.
/// </summary>
/// <remarks>
/// A job whose worker died is run again, so an import must bear a second run: all of it saved at once, and rows already
/// saved are found unchanged.
/// </remarks>
public interface IImportJob
{
    /// <summary>
    /// Gets the permission without which nobody gives a file, confirms the import or reads its report.
    /// </summary>
    string Permission { get; }

    /// <summary>
    /// Gets a value indicating whether the person confirms with the second factor before the file is taken and before the
    /// import is confirmed.
    /// </summary>
    bool RequiresStepUp { get; }

    /// <summary>
    /// Gets the largest file in bytes.
    /// </summary>
    long MaxSize { get; }

    /// <summary>
    /// Gets the extensions a file may have, with their dots, in lower case.
    /// </summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>
    /// Checks the file, or saves what it holds.
    /// </summary>
    /// <param name="input">The file with the choices made beside it.</param>
    /// <param name="apply">Whether to save; otherwise nothing is changed and the outcome says what the import would do.</param>
    /// <param name="cancellationToken">The cancellation token: the worker stops, the lease was lost or the job was given up.</param>
    /// <returns>The outcome, or the refusal of the whole file.</returns>
    Task<Result<ImportOutcome>> RunAsync(ImportInput input, bool apply, CancellationToken cancellationToken);
}
