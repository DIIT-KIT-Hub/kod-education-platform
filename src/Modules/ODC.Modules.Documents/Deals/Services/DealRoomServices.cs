using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Deals.Options;
using ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;
using ODC.Modules.Documents.PublicApi;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The services of the deal rooms.
/// </summary>
internal static class DealRoomServices
{
    /// <summary>
    /// Registers the services, the options and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDealRooms(this IServiceCollection services)
    {
        services.AddScoped<DealRoomDesk>();
        services.AddScoped<DealRoomPeople>();
        services.AddScoped<DealRoomPapers>();
        services.AddScoped<DealRoomTimeline>();
        services.AddScoped<DealRoomOffers>();
        services.AddScoped<DealRoomOfferExpiry>();
        services.AddBackgroundWork<DealRoomOfferExpiryService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        services.AddReportJob<ExportDealRoomTimelineQuery>("documents.deal-timeline");
        services.AddScoped<IReportOrderCheck<ExportDealRoomTimelineQuery>, ExportDealRoomTimelineCheck>();
        services.AddScoped<IParticipationEvidence, DealRoomParticipation>();
        services.AddScoped<IDealRoomFacts, DealRoomFacts>();
        services.AddSingleton<IMemberTraces, DealRoomTraces>();

        services.AddOptions<DealRoomRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<DealRoomRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(DealRoomRateLimitPolicies.Rooms, context => PersonRateLimits.Within(context, DealRoomRateLimitPolicies.Rooms, limits.DealRooms, TimeSpan.FromHours(1)));
            options.AddPolicy(DealRoomRateLimitPolicies.Members, context => PersonRateLimits.Within(context, DealRoomRateLimitPolicies.Members, limits.DealRoomMembers, TimeSpan.FromHours(1)));
            options.AddPolicy(DealRoomRateLimitPolicies.Documents, context => PersonRateLimits.Within(context, DealRoomRateLimitPolicies.Documents, limits.DealRoomDocuments, TimeSpan.FromHours(1)));
            options.AddPolicy(DealRoomRateLimitPolicies.Offers, context => PersonRateLimits.Within(context, DealRoomRateLimitPolicies.Offers, limits.DealRoomOffers, TimeSpan.FromHours(1)));
        });
    }
}
