using System.Reflection;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace ODC.Platform.Endpoints;

/// <summary>
/// How MVC reads the values of a request: an empty text stays an empty text (MVC would make it <see langword="null"/>, also
/// where the type promises one), and a parameter of an action that is neither nullable nor has a default must be sent —
/// without it an action would get <see langword="null"/> for a file that was left out. The fields of a contract are not
/// required here: <see cref="RequestContracts"/> names the missing one.
/// </summary>
internal sealed class RequestMetadata : IDisplayMetadataProvider, IBindingMetadataProvider
{
    /// <inheritdoc />
    public void CreateDisplayMetadata(DisplayMetadataProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.DisplayMetadata.ConvertEmptyStringToNull = false;
    }

    /// <inheritdoc />
    public void CreateBindingMetadata(BindingMetadataProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Key.ParameterInfo is { } parameter && IsRequired(parameter))
        {
            context.BindingMetadata.IsBindingRequired = true;
        }
    }

    /// <summary>
    /// Whether a request must hold the value of a parameter.
    /// </summary>
    /// <param name="parameter">The parameter of an action.</param>
    /// <returns>The result.</returns>
    private static bool IsRequired(ParameterInfo parameter)
    {
        if (parameter.HasDefaultValue || BoundArguments.IsContract(parameter.ParameterType))
        {
            return false;
        }

        // A context is not thread-safe: one per call.
        return new NullabilityInfoContext().Create(parameter).WriteState == NullabilityState.NotNull;
    }
}
