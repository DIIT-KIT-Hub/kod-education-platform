using ODC.Web.Infrastructure.Tenancy;
using ODC.Web.Modules.Communication.Chats;
using ODC.Web.Modules.Communication.Chats.Domain;
using ODC.Web.Modules.Communication.Contracts;
using ODC.Web.Modules.Communication.Media;
using ODC.Web.Modules.Communication.News;
using ODC.Web.Modules.Communication.News.Discussion;
using ODC.Web.Modules.Communication.News.Domain;
using ODC.Web.Modules.Communication.Tickets;
using ODC.Web.Modules.Communication.Tickets.Domain;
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
    public ModuleData Data { get; } = new(
        [typeof(Ticket), typeof(TicketMessage), typeof(TicketAttachment), typeof(GeneralArticle)],
        [typeof(NewsArticle), typeof(NewsComment), typeof(NewsReaction), typeof(NewsView), typeof(Chat), typeof(ChatMember), typeof(ChatMessage), typeof(ChatAttachment), typeof(ChatReaction), typeof(HiddenChatMessage)],
        static builder =>
        {
            builder.Properties<NewsCategory>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<NewsBodyFormat>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<TicketCategory>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketPriority>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketMessageKind>().HaveConversion<string>().HaveMaxLength(32);
        });

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<NewsDesk>();
        services.AddScoped<INewsImageAccess, NewsImageAccess>();
        services.AddScoped<DiscussionAccess>();
        services.AddScoped<GeneralNews>();
        services.AddScoped<IOrganizationRemoval, NewsRemoval>();
        services.AddScoped<IModuleSeed, NewsSeed>();
        services.AddScoped<ChatRoom>();
        services.AddSingleton<IChatEvents, LiveChatEvents>();
        services.AddScoped<TicketDesk>();
        services.AddScoped<CommunicationFacts>();
        services.AddScoped<ICommunicationFacts>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<ITicketFacts, TicketFactsReader>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapMediaEndpoints();
}
