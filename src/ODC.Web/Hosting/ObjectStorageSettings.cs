using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Web.Hosting;

/// <summary>
/// Checks the settings of the object storage (<c>Storage:S3</c>) while it is the store in use; with the folder they may be
/// absent or half written (the operator's <c>storage copy</c> checks them itself).
/// </summary>
/// <param name="s3">The settings of the object storage.</param>
/// <param name="environment">The host environment.</param>
internal sealed class ObjectStorageSettings(IOptions<S3Options> s3, IHostEnvironment environment) : IValidateOptions<StorageOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Provider))
        {
            return ValidateOptionsResult.Fail("Storage:Provider must be Folder or S3.");
        }

        if (options.Provider != StorageProvider.S3)
        {
            return ValidateOptionsResult.Success;
        }

        var problems = s3.Value.FindProblems(environment.IsDevelopment());
        return problems.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
    }
}
