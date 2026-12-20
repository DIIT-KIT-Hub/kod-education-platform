using System.Reflection;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Marks the form models of the actions for the OpenAPI document: their fields stand in the form by their own names, not
/// under the name of the action's parameter (<see cref="ContractDescriptions"/> describes such a model as a whole).
/// </summary>
internal sealed class FormModelsConvention : IActionModelConvention
{
    /// <inheritdoc />
    public void Apply(ActionModel action)
    {
        ArgumentNullException.ThrowIfNull(action);
        foreach (var parameter in action.Parameters.Where(static p => p.BindingInfo?.BindingSource == BindingSource.Form && BoundArguments.IsContract(p.ParameterType)))
        {
            foreach (var selector in action.Selectors)
            {
                selector.EndpointMetadata.Add(new FormModel(parameter.ParameterInfo));
            }
        }
    }

    /// <summary>
    /// A form model of an action.
    /// </summary>
    /// <param name="parameter">The parameter of the action.</param>
    private sealed class FormModel(ParameterInfo parameter) : IParameterBindingMetadata
    {
        /// <inheritdoc />
        public string Name => parameter.Name!;

        /// <inheritdoc />
        public bool HasTryParse => false;

        /// <inheritdoc />
        public bool HasBindAsync => false;

        /// <inheritdoc />
        public ParameterInfo ParameterInfo => parameter;

        /// <inheritdoc />
        public bool IsOptional => false;
    }
}
