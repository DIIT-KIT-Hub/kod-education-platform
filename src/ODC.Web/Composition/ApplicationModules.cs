using ODC.Modules.Communication;
using ODC.Modules.Documents;
using ODC.Modules.Identity;
using ODC.Modules.Integrations;
using ODC.Modules.Notifications;
using ODC.Modules.Organizations;
using ODC.Modules.People;
using ODC.Platform.Modules;

namespace ODC.Web.Composition;

/// <summary>
/// The modules of the cabinet, in the order of their dependencies (a module comes after the modules whose contracts it
/// uses).
/// </summary>
public static class ApplicationModules
{
    /// <summary>
    /// Gets every module.
    /// </summary>
    public static IReadOnlyList<IModule> All { get; } =
    [
        new OrganizationsModule(),
        new PeopleModule(),
        new IdentityModule(),
        new CommunicationModule(),
        new DocumentsModule(),
        new NotificationsModule(),
        new IntegrationsModule(),
    ];
}
