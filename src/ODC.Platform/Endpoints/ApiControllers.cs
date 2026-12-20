using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Registers and maps the controllers of the modules (<see cref="ApiControllerBase"/>) with the conventions they share.
/// </summary>
public static class ApiControllers
{
    /// <summary>
    /// The error code of a request the server cannot read.
    /// </summary>
    public const string UnreadableCode = "bad_request";

    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the controllers of the assemblies. Only what the API uses of MVC: no views, and no data annotations
        /// (<see cref="RequestContracts"/> checks the contracts and answers in the person's language with a code).
        /// </summary>
        /// <param name="assemblies">The assemblies with the controllers (the modules).</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddApiControllers(IReadOnlyList<Assembly> assemblies)
        {
            ArgumentNullException.ThrowIfNull(assemblies);
            services.AddMvcCore(static options =>
                {
                    options.Conventions.Add(new PlainNamesConvention());
                    options.Conventions.Add(new FormModelsConvention());
                    options.ModelMetadataDetailsProviders.Add(new RequestMetadata());

                    options.ValueProviderFactories.Clear();
                    options.ValueProviderFactories.Add(new InvariantFormValues());
                    options.ValueProviderFactories.Add(new RouteValueProviderFactory());
                    options.ValueProviderFactories.Add(new QueryStringValueProviderFactory());

                    // JSON is the only text the API reads; a form is read by its value provider.
                    var json = options.InputFormatters.OfType<SystemTextJsonInputFormatter>().Single();
                    json.SupportedMediaTypes.Clear();
                    json.SupportedMediaTypes.Add("application/json");

                    // An unsupported media type is answered with the other requests that cannot be read (Unreadable).
                    options.Filters.Remove(options.Filters.OfType<UnsupportedContentTypeFilter>().Single());
                })
                .AddApiExplorer()
                .ConfigureApplicationPartManager(parts =>
                {
                    parts.ApplicationParts.Clear();
                    parts.FeatureProviders.Clear();
                    parts.FeatureProviders.Add(new Discovery());
                    foreach (var assembly in assemblies)
                    {
                        parts.ApplicationParts.Add(new AssemblyPart(assembly));
                    }
                })
                .ConfigureApiBehaviorOptions(static options => options.InvalidModelStateResponseFactory = static context => Unreadable(context.ModelState));
            services.TryAddEnumerable(ServiceDescriptor.Transient<IApiDescriptionProvider, ContractDescriptions>());
            return services;
        }
    }

    /// <param name="app">The endpoint route builder.</param>
    extension(IEndpointRouteBuilder app)
    {
        /// <summary>
        /// Maps the controllers. Every state-changing request needs the antiforgery token (the <c>X-CSRF-TOKEN</c> header,
        /// <see cref="AntiforgeryEndpointFilter"/>), a value holding U+0000 is refused before any handler runs
        /// (<see cref="NulCharacters"/>), and so is one that breaks the annotations of its contract
        /// (<see cref="RequestContracts"/>).
        /// </summary>
        /// <returns>The builder of the controllers' endpoints.</returns>
        public IEndpointConventionBuilder MapApiControllers()
            => app.MapControllers()
                .AddEndpointFilter<ControllerActionEndpointConventionBuilder, AntiforgeryEndpointFilter>()
                .WithMetadata(AntiforgeryTokenRequired.Instance)
                .AddEndpointFilterFactory(NulCharacters.Filter)
                .AddEndpointFilterFactory(RequestContracts.Filter);
    }

    /// <summary>
    /// The error of a request the server cannot read: broken JSON, a value of another type, a missing file.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error UnreadableRequest() => Error.Validation(Texts.T("Запит некоректний. Оновіть сторінку та спробуйте ще раз."), UnreadableCode);

    /// <summary>
    /// Whether a type is a controller of the cabinet.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    public static bool IsController(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return !type.IsAbstract && type.IsSubclassOf(typeof(ApiControllerBase));
    }

    /// <summary>
    /// Answers a request whose values could not be read: 415 for a media type the action does not take, else 400. What was
    /// wrong is not told (the client sends only what its forms allow), as for every request the server cannot read.
    /// </summary>
    /// <param name="state">What was read.</param>
    /// <returns>The answer.</returns>
    private static ObjectResult Unreadable(ModelStateDictionary state)
    {
        var unsupported = state.Values.Any(static entry => entry.Errors.Any(static error => error.Exception is UnsupportedContentTypeException));
        var problem = (unsupported ? Error.Validation(UnreadableRequest().Message, "unsupported_media_type") : UnreadableRequest()).ToProblem().ProblemDetails;
        problem.Status = unsupported ? StatusCodes.Status415UnsupportedMediaType : StatusCodes.Status400BadRequest;
        return new ObjectResult(problem) { StatusCode = problem.Status, ContentTypes = { "application/problem+json" } };
    }

    /// <summary>
    /// Finds the controllers: they are internal to their modules, like the handlers, so the framework's rule (public classes)
    /// does not see them.
    /// </summary>
    private sealed class Discovery : ControllerFeatureProvider
    {
        /// <inheritdoc />
        protected override bool IsController(TypeInfo typeInfo) => ApiControllers.IsController(typeInfo);
    }
}
