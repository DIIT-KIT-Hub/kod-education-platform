using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Describes the requests of the actions as they are read, for the OpenAPI document and the client's types made from it. The
/// framework's description takes every contract apart: a form model would lose what its schema says of its fields (which
/// are required, how long they may be), and a filter would offer its computed properties as parameters.
/// </summary>
/// <param name="metadata">Describes the types of the form models.</param>
internal sealed class ContractDescriptions(IModelMetadataProvider metadata) : IApiDescriptionProvider
{
    /// <summary>
    /// Gets the order: after the framework's provider (-1000), whose description it corrects.
    /// </summary>
    public int Order => 0;

    /// <inheritdoc />
    public void OnProvidersExecuting(ApiDescriptionProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var description in context.Results)
        {
            KeepForms(description.ParameterDescriptions);
            foreach (var computed in description.ParameterDescriptions.Where(static p => p.ModelMetadata is { ContainerType: not null, IsBindingAllowed: false }).ToList())
            {
                description.ParameterDescriptions.Remove(computed);
            }
        }
    }

    /// <inheritdoc />
    public void OnProvidersExecuted(ApiDescriptionProviderContext context)
    {
    }

    /// <summary>
    /// Puts one description of a form model in place of those of its fields.
    /// </summary>
    /// <param name="parameters">The parameters of an action.</param>
    private void KeepForms(IList<ApiParameterDescription> parameters)
    {
        var forms = parameters
            .Where(static p => p.Source == BindingSource.Form && BoundArguments.IsContract(p.ParameterDescriptor.ParameterType))
            .GroupBy(static p => p.ParameterDescriptor)
            .ToList();
        foreach (var form in forms)
        {
            var place = parameters.IndexOf(form.First());
            foreach (var field in form)
            {
                parameters.Remove(field);
            }

            parameters.Insert(place, new ApiParameterDescription
            {
                Name = form.Key.Name,
                ParameterDescriptor = form.Key,
                Source = BindingSource.Form,
                Type = form.Key.ParameterType,
                ModelMetadata = metadata.GetMetadataForType(form.Key.ParameterType),
            });
        }
    }
}
