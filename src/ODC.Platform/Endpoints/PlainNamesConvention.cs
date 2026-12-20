using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Reads the fields of a filter or a form model by their own names only. MVC takes the name of the action's parameter for a
/// prefix as soon as the request holds a value of that name: <c>?query=1</c> would make it look for <c>query.Page</c> and
/// leave every filter out.
/// </summary>
internal sealed class PlainNamesConvention : IParameterModelConvention
{
    /// <inheritdoc />
    public void Apply(ParameterModel parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (parameter.BindingInfo is { BinderModelName: null } binding
            && (binding.BindingSource == BindingSource.Query || binding.BindingSource == BindingSource.Form)
            && BoundArguments.IsContract(parameter.ParameterType))
        {
            binding.BinderModelName = string.Empty;
        }
    }
}
