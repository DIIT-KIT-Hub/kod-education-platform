using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using NetArchTest.Rules;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;
using ODC.Web.Composition;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The rules of the modules and their slices, checked on the project files and the compiled assemblies (our own tests,
/// no library): the kernel references nothing of the cabinet, the platform and the contracts only the kernel, a module
/// the platform and contracts — never another module (the compiler then keeps a module's internals, entities and
/// database sets to itself, and the platform cannot name a module at all) —, the host takes a module only through its
/// module class, only the tests see internals, every module project is registered, handlers and endpoints stay
/// internal and registered, the domain knows nothing of persistence or HTTP.
/// </summary>
public sealed class ModuleArchitectureTests
{
    /// <summary>
    /// The requests that run only after a fresh confirmation with a second factor (audit AUTH-01, AUTH-04): they change who
    /// may do what, other people's accounts or a whole organization, or take one of the person's own ways in away. A request
    /// leaves this list only by a decision of whoever reviews the change, never by a lost attribute.
    /// </summary>
    private static readonly string[] StepUpRequests =
    [
        "ApproveDestructionActCommand",
        "BeginMaintenanceBypassCommand",
        "CancelOrganizationDeletionCommand",
        "ChangeMaintenanceCommand",
        "ChangePasswordCommand",
        "CheckSignInDirectoryCommand",
        "CreateApiKeyCommand",
        "CreateRoleCommand",
        "CreateScimConnectionCommand",
        "CreateSignInProviderCommand",
        "CreateUserCommand",
        "CreateWebhookCommand",
        "DeleteOrganizationCommand",
        "DeleteRoleCommand",
        "DeleteSignInProviderCommand",
        "EndMaintenanceCommand",
        "EndSessionCommand",
        "EraseAppealApplicantCommand",
        "ExecuteDestructionActCommand",
        "ImportUsersCommand",
        "LiftLegalHoldCommand",
        "ReassignDocumentsCommand",
        "RemovePasskeyCommand",
        "RemoveSignInLinkCommand",
        "RemoveUserSignInLinkCommand",
        "RenewScimTokenCommand",
        "RequestBackupCommand",
        "ResetUserAuthenticatorCommand",
        "ResetUserPasswordCommand",
        "ResumeOrganizationCommand",
        "RotateOrganizationPasswordsCommand",
        "RotateWebhookSecretCommand",
        "ScheduleMaintenanceCommand",
        "SetUserStatusCommand",
        "SuspendOrganizationCommand",
        "UnlockUserCommand",
        "UpdateRoleCommand",
        "UpdateSignInProviderCommand",
        "UpdateUserCommand",
        "UpdateWebhookCommand",
    ];

    /// <summary>
    /// The commands whose handler itself asks for the fresh confirmation, only for some of the objects they change (review
    /// SF-2): the root unit is a whole organization, the units below it are not; one's own absence is one's own, somebody
    /// else's gives their documents to the substitute (review R2-E02).
    /// </summary>
    private static readonly string[] StepUpInTheHandler = ["CreateUnitCommand", "RecordAbsenceCommand", "UpdateUnitCommand"];

    /// <summary>
    /// The commands on people, roles, organizations, the structure and one's own profile that ask for no fresh confirmation,
    /// with the reason: a new command there needs the attribute or a line here.
    /// </summary>
    private static readonly Dictionary<string, string> WithoutStepUp = new(StringComparer.Ordinal)
    {
        ["RevokeUserSessionsCommand"] = "It only ends sign-ins: what an administrator does in a hurry against an intruder. The locks stay (UnlockUserCommand).",
        ["SendUserInvitationCommand"] = "It e-mails the account's own address and gives nobody anything.",
        ["CreateUnitTypeCommand"] = "A new entry of a catalog: no unit has it yet, so it changes nobody's scope.",
        ["UpdateUnitTypeCommand"] = "Names and order; whether a type is an organization changes only while no unit has it.",
        ["DeleteUnitTypeCommand"] = "Only a type no unit has is deleted.",
        ["AddPasskeyCommand"] = "It finishes StartAddingPasskeyCommand, whose challenge only the authenticator's code gave.",
        ["StartAddingPasskeyCommand"] = "The authenticator's code travels with the very request.",
        ["RegenerateRecoveryCodesCommand"] = "The authenticator's code travels with the very request.",
        ["StartReplacingAuthenticatorCommand"] = "The former authenticator's code or a recovery code travels with the very request.",
        ["ReplaceAuthenticatorCommand"] = "It finishes StartReplacingAuthenticatorCommand with its short-lived draft and the new key's code.",
        ["UpdateProfileCommand"] = "A new address, the only change of a way in, needs the authenticator's code in the very request.",
        ["SendEmailConfirmationCommand"] = "It e-mails a code to the address the account already has.",
        ["ConfirmEmailCommand"] = "The code e-mailed to the address is the proof.",
        ["UpdateProfileTaxNumberCommand"] = "A number typed in binds nothing: only a signature with the owner's own key confirms it.",
        ["SignOutEverywhereCommand"] = "It only ends the person's other sign-ins: what one does in a hurry against an intruder.",
        ["SetProfilePhotoCommand"] = "A photo opens nothing.",
        ["UpdateColorsCommand"] = "The colours of the interface open nothing.",
        ["EndMaintenanceBypassCommand"] = "It only takes the administrator's own exception away: this sign-in is refused like everybody's again.",
    };

    [Fact]
    public void Every_project_references_only_what_its_layer_may_use()
    {
        var violations =
            from project in ServerAssemblies.SourceProjects()
            let name = Path.GetFileName(project)
            from reference in ProjectReferences(project)
            where !MayReference(name, reference)
            select $"{name} → {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_assembly_uses_only_what_its_layer_may_use()
    {
        var violations =
            from assembly in ServerAssemblies.All
            let name = assembly.GetName().Name!
            from reference in assembly.GetReferencedAssemblies()
            where reference.Name!.StartsWith("ODC.", StringComparison.Ordinal) && !MayReference(name, reference.Name)
            select $"{name} → {reference.Name}";

        Assert.Empty(violations);
    }

    [Fact]
    public void A_separate_service_takes_nothing_of_the_cabinet_but_the_leaf_libraries()
    {
        // A service that parses other people's files or speaks to other people's servers must not carry the cabinet's code, its
        // database or its keys along: the leaf libraries are all it gets.
        var services = Path.Combine(ServerAssemblies.RepositoryRoot(), "services");
        var projects = Directory.EnumerateFiles(services, "*.csproj", SearchOption.AllDirectories).ToList();
        var own = projects.Select(static p => Path.GetFileNameWithoutExtension(p)).ToHashSet(StringComparer.Ordinal);
        var violations =
            from project in projects
            from reference in ProjectReferences(Path.GetDirectoryName(project)!)
            where reference is not ("ODC.Processing.Core" or "ODC.Channels.Core") && !own.Contains(reference)
            select $"{Path.GetFileNameWithoutExtension(project)} → {reference}";
        var backwards =
            from project in ServerAssemblies.SourceProjects()
            from reference in ProjectReferences(project)
            where own.Contains(reference)
            select $"{Path.GetFileName(project)} → {reference}";

        Assert.NotEmpty(projects);
        Assert.Empty(violations);
        Assert.Empty(backwards);
    }

    [Fact]
    public void The_host_takes_a_module_only_through_its_module_class()
    {
        var insides = ServerAssemblies.Modules
            .SelectMany(static a => a.GetTypes())
            .Where(static t => !t.IsNested && t.Namespace is not null && !typeof(IModule).IsAssignableFrom(t) && ServerAssemblies.ModuleOf(t) is not null)
            .Select(static t => t.FullName!)
            .ToArray();

        var failing = Types.InAssembly(ServerAssemblies.Host).ShouldNot().HaveDependencyOnAny(insides).GetResult().FailingTypeNames ?? [];

        Assert.Empty(failing);
    }

    /// <summary>
    /// Audit OPS-10: a handler taken by its class runs without the decorators — no permission is checked, nothing is audited —
    /// so everything takes <c>IRequestHandler</c>, which resolves to the whole pipeline.
    /// </summary>
    [Fact]
    public void A_handler_is_taken_only_by_its_interface()
    {
        var handlers = ServerAssemblies.Types()
            .Where(static type => type is { IsClass: true, IsAbstract: false } && type.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)))
            .ToHashSet();
        Assert.NotEmpty(handlers);

        Assert.Empty(ServerAssemblies.Types()
            .SelectMany(static type => type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Cast<MethodBase>()
                .Concat(typeof(IEndpoint).IsAssignableFrom(type) ? type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly) : []))
            .Where(method => method.GetParameters().Any(p => handlers.Contains(p.ParameterType)))
            .Select(static method => $"{method.DeclaringType!.FullName}.{method.Name}"));
    }

    [Fact]
    public void Only_the_tests_see_the_internals_of_a_server_assembly()
    {
        var tests = ServerAssemblies.TestProjects().Select(static p => Path.GetFileName(p)).ToHashSet(StringComparer.Ordinal);
        var violations =
            from assembly in ServerAssemblies.All
            from friend in assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
            where !tests.Contains(friend.AssemblyName)
            select $"{assembly.GetName().Name} → {friend.AssemblyName}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_module_project_is_a_registered_module_with_its_contracts()
    {
        var folders = Directory.EnumerateDirectories(Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "Modules"))
            .Select(static f => Path.GetFileName(f))
            .ToList();
        var registered = ApplicationModules.All.Select(static m => m.Name).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(registered.Select(static m => $"ODC.Modules.{m}"), folders.Where(static f => !f.EndsWith(".Contracts", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal(registered.Select(static m => $"ODC.Modules.{m}.Contracts"), folders.Where(static f => f.EndsWith(".Contracts", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.All(ApplicationModules.All, static m =>
        {
            Assert.Equal($"ODC.Modules.{m.Name}", m.GetType().Namespace);
            Assert.Equal($"ODC.Modules.{m.Name}", m.GetType().Assembly.GetName().Name);
        });
        Assert.Equal(ApplicationModules.All, ModuleCatalog.All);
    }

    [Fact]
    public void Every_type_lives_in_the_namespace_of_its_assembly()
    {
        var violations = ServerAssemblies.All
            .SelectMany(static a => a.GetTypes().Where(static t => t.Namespace is not null && !t.IsNested).Select(t => (Assembly: a.GetName().Name!, Type: t)))
            .Where(static x => x.Type.Namespace != x.Assembly && !x.Type.Namespace!.StartsWith(x.Assembly + ".", StringComparison.Ordinal))
            .Where(static x => !x.Type.Namespace!.StartsWith("Microsoft.", StringComparison.Ordinal) && !x.Type.Namespace.StartsWith("System.", StringComparison.Ordinal))
            .Select(static x => $"{x.Assembly}: {x.Type.FullName}");

        Assert.Empty(violations);
    }

    [Fact]
    public void Handlers_endpoints_and_reactions_are_internal_and_sealed()
    {
        var violations =
            from type in ServerAssemblies.Modules.SelectMany(static a => a.GetTypes())
            where (typeof(IEndpoint).IsAssignableFrom(type)
                   || type.GetInterfaces().Any(static i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) || i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>))))
                  && (type.IsVisible || !type.IsSealed)
            select type.FullName;

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_request_names_its_permission_or_says_why_it_needs_none()
    {
        var unmarked = Requests()
            .Where(static t => t.GetCustomAttribute<RequirePermissionAttribute>() is null && t.GetCustomAttribute<NoPermissionAttribute>() is null)
            .Select(static t => t.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(unmarked.Count == 0, "Requests without [RequirePermission] or [NoPermission]: " + string.Join(", ", unmarked));
    }

    [Fact]
    public void The_requests_that_need_a_fresh_confirmation_are_exactly_the_listed_ones()
    {
        var marked = Requests().Where(static t => t.IsDefined(typeof(RequiresStepUpAttribute), inherit: true)).Select(static t => t.Name).Order(StringComparer.Ordinal);

        Assert.Equal(StepUpRequests, marked);
    }

    [Fact]
    public void Every_command_on_accounts_roles_organizations_and_the_profile_needs_a_fresh_confirmation_or_says_why_not()
    {
        string[] places =
        [
            "ODC.Modules.People.Users.Commands.",
            "ODC.Modules.People.Roles.Commands.",
            "ODC.Modules.People.Structure.",
            "ODC.Modules.Identity.Profile.",
            "ODC.Modules.Organizations.",
        ];
        var commands = Requests()
            .Where(t => places.Any(place => t.FullName!.StartsWith(place, StringComparison.Ordinal)) && t.Name.EndsWith("Command", StringComparison.Ordinal))
            .Select(static t => t.Name)
            .ToList();

        Assert.NotEmpty(commands);
        Assert.Empty(commands.Except(StepUpRequests).Except(StepUpInTheHandler).Except(WithoutStepUp.Keys));
        Assert.Empty(WithoutStepUp.Keys.Except(commands));
    }

    [Fact]
    public void The_handlers_that_ask_for_a_fresh_confirmation_themselves_are_exactly_the_listed_ones()
    {
        var asking = ServerAssemblies.Types()
            .Where(static type => type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Any(static c => c.GetParameters().Any(static p => p.ParameterType == typeof(IStepUp))))
            .SelectMany(static type => type.GetInterfaces())
            .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) && !i.GetGenericArguments()[0].IsGenericParameter)
            .Select(static i => i.GetGenericArguments()[0].Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(StepUpInTheHandler, asking);
    }

    [Fact]
    public void Every_request_has_exactly_one_handler_and_it_is_registered_with_the_pipeline()
    {
        var handlers = ServerAssemblies.All.SelectMany(MessagingServiceCollectionExtensions.FindHandlers).ToList();
        var duplicates = handlers.GroupBy(static h => h.Contract).Where(static g => g.Count() > 1).Select(static g => g.Key.ToString());
        Assert.Empty(duplicates);

        var handled = handlers.Select(static h => h.Contract.GetGenericArguments()[0]).ToHashSet();
        Assert.Empty(Requests().Where(r => !handled.Contains(r)).Select(static r => r.FullName));

        var services = new ServiceCollection().AddApplication();
        var registered = services.Where(static d => d.ImplementationFactory is not null).Select(static d => d.ServiceType).ToHashSet();
        Assert.Empty(handlers.Where(h => !registered.Contains(h.Contract)).Select(static h => h.Handler.FullName));
    }

    [Fact]
    public void The_domain_knows_nothing_of_persistence_http_or_the_pipeline()
    {
        // Checked on the compiled code: the Web SDK's implicit global usings (Microsoft.AspNetCore.Http, …) are in every
        // file, so a source's usings would say nothing, while the IL names only what a type really uses.
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "Microsoft.AspNetCore.Routing", "ODC.Platform.Infrastructure", "ODC.Platform.Endpoints", "ODC.Platform.Messaging"];
        var violations =
            from assembly in ServerAssemblies.All
            let otherModules = ServerAssemblies.Modules.Where(m => m != assembly).SelectMany(static m => OwnTypeNames(m))
            let rule = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny([.. forbidden, .. otherModules])
            from type in rule.GetResult().FailingTypeNames ?? []
            where IsDomain(type.Split('+', '/')[0])
            select $"{assembly.GetName().Name}: {type}";

        Assert.Empty(violations);
    }

    [Fact]
    public void The_domain_rule_sees_every_domain_folder()
    {
        // The rule above reads the compiled types: every project with a Domain folder must have them in a Domain namespace.
        var unseen =
            from project in ServerAssemblies.SourceProjects()
            where ServerAssemblies.SourceFiles(project).Any(f => Path.GetRelativePath(project, f).Split(Path.DirectorySeparatorChar).Contains("Domain"))
            let name = Path.GetFileName(project)
            where !ServerAssemblies.All.Single(a => a.GetName().Name == name).GetTypes().Any(static t => IsDomain(t.FullName!))
            select name;

        Assert.Empty(unseen);
    }

    /// <summary>
    /// Tells whether a type lives in a domain namespace (a segment <c>Domain</c>).
    /// </summary>
    /// <param name="fullName">The type's full name (an outer type).</param>
    /// <returns>Whether it is a domain type.</returns>
    private static bool IsDomain(string fullName) => fullName.Split('.').SkipLast(1).Contains("Domain");

    /// <summary>
    /// The names of a module's own outer types: those in its namespace. Types the compiler or a tool puts into every
    /// assembly under one name (embedded attributes, the tracker of the code coverage's static instrumentation, which
    /// rewrites the assemblies on Linux) are left out, or every type would seem to depend on every other module.
    /// </summary>
    /// <param name="module">The module's assembly.</param>
    /// <returns>The full names.</returns>
    private static IEnumerable<string> OwnTypeNames(Assembly module)
    {
        var root = module.GetName().Name + ".";
        return module.GetTypes()
            .Where(static t => !t.IsNested)
            .Select(static t => t.FullName!)
            .Where(name => name.StartsWith(root, StringComparison.Ordinal));
    }

    /// <summary>
    /// Decides whether a project of the server may reference another: the kernel and the leaf library of the processing
    /// nothing of the cabinet, the contracts only the kernel, the platform the kernel and the leaf library, a module the
    /// kernel, the platform and any module's contracts (Documents the leaf library too), the host everything.
    /// </summary>
    /// <param name="project">The referencing project (its assembly name).</param>
    /// <param name="reference">The referenced project (its assembly name).</param>
    /// <returns>Whether the reference is allowed.</returns>
    private static bool MayReference(string project, string reference)
    {
        var contracts = reference.StartsWith("ODC.Modules.", StringComparison.Ordinal) && reference.EndsWith(".Contracts", StringComparison.Ordinal);
        return project switch
        {
            "ODC.SharedKernel" => false,
            "ODC.Processing.Core" or "ODC.Channels.Core" => false,
            "ODC.Platform" => reference is "ODC.SharedKernel" or "ODC.Processing.Core" or "ODC.Channels.Core",
            "ODC.Web" => true,
            _ when project.EndsWith(".Contracts", StringComparison.Ordinal) => reference == "ODC.SharedKernel",
            "ODC.Modules.Documents" => reference is "ODC.SharedKernel" or "ODC.Platform" or "ODC.Processing.Core" || contracts,
            "ODC.Modules.Notifications" => reference is "ODC.SharedKernel" or "ODC.Platform" or "ODC.Channels.Core" || contracts,
            _ when project.StartsWith("ODC.Modules.", StringComparison.Ordinal) => reference is "ODC.SharedKernel" or "ODC.Platform" || contracts,
            _ => throw new InvalidOperationException($"Unknown project {project}: give it a layer here."),
        };
    }

    /// <summary>
    /// Reads the projects a project file references.
    /// </summary>
    /// <param name="project">The project folder.</param>
    /// <returns>The referenced projects (their file names without the extension).</returns>
    private static IEnumerable<string> ProjectReferences(string project)
    {
        var file = Path.Combine(project, Path.GetFileName(project) + ".csproj");
        return XDocument.Load(file).Descendants("ProjectReference")
            .Select(static r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)));
    }

    /// <summary>
    /// Lists the request types of the server (a request nested in a type outside the modules is a test's or the
    /// platform's own helper and is left out).
    /// </summary>
    /// <returns>The request types.</returns>
    private static IEnumerable<Type> Requests()
        => ServerAssemblies.Types()
            .Where(static t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .Where(static t => !t.IsNested || ServerAssemblies.ModuleOf(t.DeclaringType!) is not null);
}
