using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Endpoints;

namespace ODC.ArchitectureTests.Api;

/// <summary>
/// Checks the request contracts of the REST API.
/// </summary>
public sealed class ApiContractTests
{
    /// <summary>
    /// The flags a request may leave out, with what a missing one means. Leaving one out only ever asks for less: an extra
    /// step that is not taken, a check without a change, a shorter sign-in.
    /// </summary>
    private static readonly Dictionary<string, string> FlagsLeftOut = new(StringComparer.Ordinal)
    {
        ["CodeRequestDto.RememberMe"] = "the sign-in ends with the browser",
        ["CreateDocumentFormDto.Submit"] = "the document stays a draft",
        ["CreateRegistrationJournalRequestDto.IsActive"] = "a new journal takes documents; no journal that exists changes",
        ["ImportDocumentsFormDto.Commit"] = "the files are only checked",
        ["InstallDocumentPackRequestDto.IncludeRoute"] = "the pack's route is not created",
        ["LoginRequestDto.RememberMe"] = "the sign-in ends with the browser",
        ["NewsRequestDto.RemoveCover"] = "the cover stays",
        ["PasskeySignInRequestDto.RememberMe"] = "the sign-in ends with the browser",
        ["UpdateDocumentFormDto.Submit"] = "the document is saved and not sent",
    };

    /// <summary>
    /// Validation attributes of records belong on the primary constructor parameters (<c>[Required]</c>), never on
    /// their properties (<c>[property: Required]</c>): the request validation reads both, and one place keeps
    /// a rule from being written twice.
    /// </summary>
    [Fact]
    public void Validation_attributes_of_record_contracts_are_on_the_constructor_parameters()
    {
        var offenders = ServerAssemblies.Types()
            .Where(static type => type.GetMethod("<Clone>$") is not null)
            .SelectMany(static type => type.GetConstructors()
                .SelectMany(static constructor => constructor.GetParameters())
                .Select(parameter => type.GetProperty(parameter.Name!, BindingFlags.Public | BindingFlags.Instance))
                .Where(static property => property?.GetCustomAttributes<ValidationAttribute>().Any() == true)
                .Select(property => $"{type.Name}.{property!.Name}"))
            .Distinct()
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>
    /// Every annotated field of a request contract is one <see cref="RequestContracts"/> can refuse with a clear message: it
    /// knows the annotation and the field has a Ukrainian name (<c>[Display(Name = "…")]</c>); a message of the annotation's
    /// own (<c>ErrorMessage</c>) would be ignored.
    /// </summary>
    [Fact]
    public void Every_annotated_field_of_a_contract_has_a_name_and_only_annotations_the_filter_knows()
    {
        var fields = AnnotatedFields();

        // The scan must see the contracts of the modules at all: that is what went unchecked before.
        var modules = fields.Select(static f => ServerAssemblies.ModuleOf(f.Property.DeclaringType!)).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(ServerAssemblies.Modules.Select(static assembly => assembly.GetName().Name!["ODC.Modules.".Length..]).Order(StringComparer.Ordinal), modules);

        Assert.Empty(fields.Where(static f => !HasName(f.Property)).Select(Describe));
        Assert.Empty(fields.Where(static f => !f.Rules.All(RequestContracts.IsSupported)).Select(Describe));
        Assert.Empty(fields.Where(static f => HasOwnMessage(f.Property)).Select(Describe));
        Assert.Empty(fields.Where(static f => !f.Rules.All(rule => RequestContracts.Applies(rule, f.Property.PropertyType))).Select(Describe));
    }

    /// <summary>
    /// <c>[Required]</c> of a value type (an enum, a number, a flag) refuses nothing: a value that was not sent arrives as the
    /// default one. Such a field is nullable; only an identifier may stay as it is, since an empty one counts as missing.
    /// </summary>
    [Fact]
    public void A_required_field_of_a_contract_can_be_seen_to_be_missing()
        => Assert.Empty(AnnotatedFields()
            .Where(static f => f.Rules.Any(static r => r is RequiredAttribute) && AlwaysHasValue(f.Property.PropertyType))
            .Select(Describe));

    /// <summary>
    /// An enum a request leaves out would arrive as its first value (review R4-A02): a document without a kind became an
    /// order, a news without a category an announcement. Every enum of a contract an endpoint binds is nullable, with
    /// <c>[Required]</c> where the request must name it.
    /// </summary>
    /// <returns>The task.</returns>
    [Fact]
    public async Task An_enum_of_a_contract_can_be_seen_to_be_missing()
    {
        await using var pipeline = new RealPipeline();
        var contracts = BoundContracts(pipeline, pipeline.Endpoints());

        // The scan must see bodies, forms and filters, and the lists inside them.
        Assert.Contains(typeof(NewsRequestDto), contracts);
        Assert.Contains(typeof(CreateDocumentFormDto), contracts);
        Assert.Contains(typeof(UserFilterDto), contracts);
        Assert.Contains(typeof(PositionInputDto), contracts);

        Assert.Empty(contracts
            .SelectMany(static type => BoundArguments.Readable(type))
            .Where(static property => property.PropertyType.IsEnum)
            .Select(static property => $"{property.DeclaringType!.Name}.{property.Name}"));
    }

    /// <summary>
    /// A flag a request leaves out would arrive as <see langword="false"/>, or as the default its contract gave it (review
    /// R4-B03): a change without it unpublished an article, reopened a discussion or put a letterhead aside, and nobody asked
    /// for that. Every flag of a contract an endpoint binds is nullable with <c>[Required]</c>, but those of
    /// <see cref="FlagsLeftOut"/>; a flag that is worked out from other fields is no part of the request.
    /// </summary>
    /// <returns>The task.</returns>
    [Fact]
    public async Task A_flag_of_a_contract_can_be_seen_to_be_missing()
    {
        await using var pipeline = new RealPipeline();
        var flags = BoundContracts(pipeline, pipeline.Endpoints())
            .SelectMany(static type => BoundArguments.Readable(type))
            .Where(static property => property.PropertyType == typeof(bool) && property.CanWrite)
            .Select(static property => $"{property.DeclaringType!.Name}.{property.Name}")
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(FlagsLeftOut.Keys.Order(StringComparer.Ordinal), flags);
    }

    /// <summary>
    /// Audit RATE-12: before the sign-in nobody is known who could be held to anything, so every text such a request holds has
    /// a length — a password of a megabyte would be hashed.
    /// </summary>
    /// <returns>The task.</returns>
    [Fact]
    public async Task Every_text_of_an_anonymous_request_has_a_length()
    {
        await using var pipeline = new RealPipeline();
        var contracts = BoundContracts(pipeline, pipeline.Endpoints().Where(static e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null));
        Assert.Contains(typeof(LoginRequestDto), contracts);

        Assert.Empty(contracts
            .SelectMany(static type => BoundArguments.Readable(type))
            .Where(static property => property.PropertyType == typeof(string) && RequestContracts.AnnotationsOf<MaxLengthAttribute>(property).Count == 0)
            .Select(static property => $"{property.DeclaringType!.Name}.{property.Name}"));
    }

    /// <summary>
    /// The filter checks the contracts an endpoint binds, not annotations on the endpoint's own parameters: one there would
    /// hold nobody to anything.
    /// </summary>
    [Fact]
    public void No_parameter_of_an_endpoint_carries_an_annotation_itself()
        => Assert.Empty(ServerAssemblies.Endpoints()
            .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(static method => method.GetParameters().Any(static p => p.GetCustomAttributes<ValidationAttribute>().Any()))
            .Select(static method => $"{method.DeclaringType!.Name}.{method.Name}"));

    /// <summary>
    /// Finds the contracts the endpoints take, with those nested in their fields and lists.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <param name="endpoints">The endpoints.</param>
    /// <returns>The contracts.</returns>
    private static HashSet<Type> BoundContracts(RealPipeline pipeline, IEnumerable<RouteEndpoint> endpoints)
    {
        var contracts = new HashSet<Type>();
        var waiting = new Stack<Type>(endpoints
            .SelectMany(endpoint => EndpointParameters.FromRequest(endpoint, pipeline.App.Services))
            .Select(static parameter => parameter.ParameterType));
        while (waiting.TryPop(out var type))
        {
            foreach (var held in type.IsArray ? [type.GetElementType()!] : type.GetGenericArguments())
            {
                waiting.Push(held);
            }

            if (!BoundArguments.IsContract(type) || !contracts.Add(type))
            {
                continue;
            }

            foreach (var property in BoundArguments.Readable(type))
            {
                waiting.Push(property.PropertyType);
            }
        }

        return contracts;
    }

    /// <summary>
    /// Finds the annotated fields of the server's types, the settings aside (validated at the start).
    /// </summary>
    /// <returns>The fields with their annotations.</returns>
    private static List<(PropertyInfo Property, IReadOnlyList<ValidationAttribute> Rules)> AnnotatedFields()
        => ServerAssemblies.Types()
            .Where(static type => !type.Name.EndsWith("Options", StringComparison.Ordinal))
            .SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(static property => (Property: property, Rules: RequestContracts.AnnotationsOf<ValidationAttribute>(property)))
            .Where(static field => field.Rules.Count > 0)
            .ToList();

    /// <summary>
    /// Whether a field has a Ukrainian name for the messages.
    /// </summary>
    /// <param name="property">The field.</param>
    /// <returns>The result.</returns>
    private static bool HasName(PropertyInfo property)
    {
        var names = RequestContracts.AnnotationsOf<DisplayAttribute>(property);
        return names.Count == 1 && !string.IsNullOrWhiteSpace(names[0].Name);
    }

    /// <summary>
    /// Whether a field of a type holds a value even when none was sent (an identifier's empty one counts as missing).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    private static bool AlwaysHasValue(Type type)
        => type.IsValueType && type != typeof(Guid) && Nullable.GetUnderlyingType(type) is null;

    /// <summary>
    /// Whether an annotation of a field sets <c>ErrorMessage</c>.
    /// </summary>
    /// <param name="property">The field.</param>
    /// <returns>The result.</returns>
    private static bool HasOwnMessage(PropertyInfo property)
        => property.GetCustomAttributesData()
            .Concat(property.DeclaringType!.GetConstructors().SelectMany(static c => c.GetParameters()).Where(p => p.Name == property.Name).SelectMany(static p => p.GetCustomAttributesData()))
            .Any(static data => data.NamedArguments.Any(static argument => argument.MemberName == nameof(ValidationAttribute.ErrorMessage)));

    /// <summary>
    /// Names a field.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The name.</returns>
    private static string Describe((PropertyInfo Property, IReadOnlyList<ValidationAttribute> Rules) field)
        => $"{field.Property.DeclaringType!.Name}.{field.Property.Name}";
}
