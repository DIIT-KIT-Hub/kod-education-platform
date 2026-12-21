using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Modules.Communication.PublicApi;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Media;

namespace ODC.Modules.Communication;

/// <summary>
/// How people talk in the cabinet: the chats of an organization, the cabinet's own news with their discussion and
/// images, requests to the platform support.
/// </summary>
public sealed class CommunicationModule : IModule
{
    /// <inheritdoc />
    public string Name => "Communication";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [typeof(Ticket), typeof(TicketMessage), typeof(TicketAttachment), typeof(NewsCategory), typeof(NewsArticle), typeof(NewsComment), typeof(NewsReaction), typeof(NewsView)],
        [typeof(Chat), typeof(ChatMember), typeof(ChatMessage), typeof(ChatAttachment), typeof(ChatReaction), typeof(HiddenChatMessage)],
        static builder =>
        {
            builder.Properties<NewsBodyFormat>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<TicketCategory>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketPriority>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketStatus>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<TicketMessageKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ChatKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ChatMemberRole>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ChatMessageKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<ChatEvent>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<ChatAttachmentKind>().HaveConversion<string>().HaveMaxLength(16);
        });

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<NewsService>();
        services.AddScoped<INewsImageAccess, NewsImageAccess>();
        services.AddScoped<DiscussionAccess>();
        services.AddScoped<IPlatformFileReferences, TicketFileReferences>();
        services.AddScoped<IParticipationEvidence, ChatParticipation>();
        services.AddScoped<IModuleSeed, NewsSeed>();
        services.AddScoped<ChatService>();
        services.AddSingleton<IChatEvents, LiveChatEvents>();
        services.AddScoped<TicketService>();
        services.AddScoped<CommunicationFacts>();
        services.AddScoped<ICommunicationFacts>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<ITicketFacts, TicketFactsReader>();
        services.AddScoped<INewsFacts, NewsFactsReader>();
    }
}
