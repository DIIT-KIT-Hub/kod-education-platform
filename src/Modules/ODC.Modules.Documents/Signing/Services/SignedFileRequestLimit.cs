using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Controllers;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The largest request <see cref="SigningController.SaveSignedFileAsync"/> takes. It follows the settings
/// (<see cref="SignedFilesOptions.MaxRequest"/>), which an attribute in the code cannot name: Kestrel and the form reader refuse a
/// larger request with 413 before the handler runs.
/// </summary>
/// <param name="settings">The signing settings.</param>
internal sealed class SignedFileRequestLimit(IOptions<SigningOptions> settings) : IConfigureOptions<MvcOptions>, IActionModelConvention
{
    /// <inheritdoc />
    public void Configure(MvcOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Conventions.Add(this);
    }

    /// <inheritdoc />
    public void Apply(ActionModel action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Controller.ControllerType != typeof(SigningController) || action.ActionMethod.Name != nameof(SigningController.SaveSignedFileAsync))
        {
            return;
        }

        var limit = settings.Value.SignedFiles.MaxRequest();
        action.Filters.Add(new RequestSizeLimitAttribute(limit));
        action.Filters.Add(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = limit });
    }
}
