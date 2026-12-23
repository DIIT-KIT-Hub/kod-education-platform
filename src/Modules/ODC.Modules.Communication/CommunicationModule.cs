using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Endpoints;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Communication.Media.Endpoints;
using ODC.Modules.Communication.Media.Services;
using ODC.Modules.Communication.News.Discussion.Endpoints;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Endpoints;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Modules.Communication.PublicApi;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Endpoints;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;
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
        })
    {
        PlatformFileCategories = [TicketService.StorageCategory],
    };

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<ImageReader>();
        services.AddScoped<NewsService>();
        services.AddScoped<INewsImageAccess, NewsImageAccess>();
        services.AddScoped<DiscussionAccess>();
        services.AddScoped<DiscussionReader>();
        services.AddScoped<IPlatformFileReferences, TicketFileReferences>();
        services.AddScoped<IParticipationEvidence, ChatParticipation>();
        services.AddScoped<IModuleSeed, NewsSeed>();
        services.AddScoped<ChatService>();
        services.AddScoped<ChatAudience>();
        services.AddSingleton<IChatEvents, LiveChatEvents>();
        services.AddScoped<TicketService>();
        services.AddScoped<CommunicationFacts>();
        services.AddScoped<ICommunicationFacts>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<CommunicationFacts>());
        services.AddScoped<ITicketFacts, TicketFactsReader>();
        services.AddScoped<INewsFacts, NewsFactsReader>();

        // What a person writes for others to read (and be notified or e-mailed of): limits per person (audit RATE-05).
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            var minute = TimeSpan.FromMinutes(1);
            var day = TimeSpan.FromDays(1);
            options.AddPolicy(RateLimitPolicies.NewsComments, context =>
                PersonRateLimits.Within(context, RateLimitPolicies.NewsComments, (limits.NewsComments, minute), (limits.NewsCommentsPerDay, day)));
            options.AddPolicy(RateLimitPolicies.NewsReactions, context =>
                PersonRateLimits.Within(context, RateLimitPolicies.NewsReactions, limits.NewsReactions, minute));
            options.AddPolicy(RateLimitPolicies.Tickets, context =>
                PersonRateLimits.Within(context, RateLimitPolicies.Tickets, (limits.Tickets, TimeSpan.FromHours(1)), (limits.TicketsPerDay, day)));
            options.AddPolicy(RateLimitPolicies.TicketMessages, context =>
                PersonRateLimits.Within(context, RateLimitPolicies.TicketMessages, limits.TicketMessages, minute));
            options.AddPolicy(RateLimitPolicies.ChatMessages, context =>
                PersonRateLimits.Within(context, RateLimitPolicies.ChatMessages, limits.ChatMessages, minute));
        });
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapChats();
        endpoints.MapMedia();
        endpoints.MapNewsCategories();
        endpoints.MapNews();
        endpoints.MapNewsDiscussion();
        endpoints.MapTickets();
    }
}
