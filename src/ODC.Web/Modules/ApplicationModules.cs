using ODC.Web.Modules.Communication;
using ODC.Web.Modules.Documents;
using ODC.Web.Modules.Identity;
using ODC.Web.Modules.Notifications;
using ODC.Web.Modules.Organizations;
using ODC.Web.Modules.People;

namespace ODC.Web.Modules;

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
    ];
}
