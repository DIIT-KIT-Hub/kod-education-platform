using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Verification.Services;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// What the public page sends.
/// </summary>
/// <param name="Code">The end of the public address: the organization's code and the document's one.</param>
public sealed record VerifyDocumentRequestDto(
    [FromRoute(Name = "code")]
    [MaxLength(VerificationAddress.MaxLength)]
    [Display(Name = "Код перевірки")]
    string Code);
