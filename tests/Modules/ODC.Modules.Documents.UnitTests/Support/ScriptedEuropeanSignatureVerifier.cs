using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Validation;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The verifier of signatures made with a certificate issued in the EU, scripted: a signed file is the file it was made of
/// followed by what the scripted verifier of the world reads as a signature.
/// </summary>
/// <param name="inner">The scripted verifier of the world.</param>
internal sealed class ScriptedEuropeanSignatureVerifier(DocumentWorld.ScriptedSignatureVerifier inner) : IEuropeanSignatureVerifier
{
    /// <summary>
    /// Gets or sets the refusal every check answers, or <see langword="null"/>.
    /// </summary>
    public Error? Refusal { get; set; }

    /// <summary>
    /// Gets what the last check was given.
    /// </summary>
    public SignatureEvidence? Last { get; private set; }

    /// <summary>
    /// Gets how many checks were asked for.
    /// </summary>
    public int Asked { get; private set; }

    /// <summary>
    /// A file signed in a program of the person's own.
    /// </summary>
    /// <param name="file">The file that was signed: the statement, the document, or its newest signed version.</param>
    /// <param name="serial">The serial number of the certificate.</param>
    /// <returns>The signed file.</returns>
    public static byte[] Signed(byte[] file, string serial) => [.. file, .. DocumentWorld.ScriptedSignatureVerifier.File(serial)];

    /// <inheritdoc />
    public async Task<Result<EuropeanVerification>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
    {
        Last = evidence;
        Asked++;
        if (Refusal is { } refusal)
        {
            return refusal;
        }

        var basis = evidence.Previous ?? evidence.Document;
        if (evidence.Signed.Length <= basis.Length || !evidence.Signed.Span[..basis.Length].SequenceEqual(basis.Span))
        {
            return Error.Validation("Підпис не стосується цього документа.", "signature_document_mismatch");
        }

        var verified = await inner.VerifyAsync(evidence with { Signed = evidence.Signed[basis.Length..], Previous = null }, cancellationToken);
        return verified.IsSuccess
            ? new EuropeanVerification(verified.Value with { Check = SignatureCheck.European }, new EuropeanFinding(new string('a', 64), EuropeanFinding.TotalPassed, Qualification: EuropeanFinding.QualifiedSignature), DocumentWorld.Start)
            : verified.Error;
    }
}
