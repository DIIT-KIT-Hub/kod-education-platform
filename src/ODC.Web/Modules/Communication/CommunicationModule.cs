using ODC.Web.Modules.Communication.Chats;
using ODC.Web.Modules.Communication.Contracts;
using ODC.Web.Modules.Communication.News;
using ODC.Web.Modules.Communication.News.Discussion;
using ODC.Web.Modules.Communication.Tickets;
using ODC.Web.Modules.Organizations.Contracts;
using ODC.Web.Shared.Media;

namespace ODC.Web.Modules.Communication;

/// <summary>
/// How people talk in the cabinet: chats, news with their discussion and images, requests to the platform support.
/// </summary>
public sealed class CommunicationModule : IModule
{
    /// <inheritdoc />
    public string Name => "Communication";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<NewsDesk>();
        services.AddScoped<INewsImageAccess, NewsImageAccess>();
        services.AddScoped<DiscussionAccess>();
        services.AddScoped<GeneralNews>();
        services.AddScoped<ChatRoom>();
        services.AddScoped<TicketDesk>();
        services.AddScoped<CommunicationFacts>();
        services.AddScoped<ICommunicationFacts>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<ITicketFacts, TicketFactsReader>();
    }
}
