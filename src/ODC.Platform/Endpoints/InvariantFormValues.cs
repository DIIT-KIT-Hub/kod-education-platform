using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ODC.Platform.Endpoints;

/// <summary>
/// The values of a form, in place of the framework's reader of them. Numbers and dates are read the same whatever the
/// language of the person (the framework reads those of a form in it: <c>0.5</c> would be no number in Ukrainian). A request
/// larger than its action allows stays a refusal with its own status (413), not a form that cannot be read. And only an action that takes
/// a form reads one.
/// </summary>
internal sealed class InvariantFormValues : IValueProviderFactory
{
    /// <inheritdoc />
    public async Task CreateValueProviderAsync(ValueProviderFactoryContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var action = context.ActionContext;
        var request = action.HttpContext.Request;
        if (!request.HasFormContentType
            || !action.ActionDescriptor.Parameters.Any(static p => p.BindingInfo?.BindingSource is { } source && (source == BindingSource.Form || source == BindingSource.FormFile)))
        {
            return;
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(action.HttpContext.RequestAborted);
        }
        catch (Exception exception) when (exception is InvalidDataException || (exception is IOException and not BadHttpRequestException))
        {
            throw new ValueProviderException("The form cannot be read.", exception);
        }

        context.ValueProviders.Add(new FormValueProvider(BindingSource.Form, form, CultureInfo.InvariantCulture));
    }
}
