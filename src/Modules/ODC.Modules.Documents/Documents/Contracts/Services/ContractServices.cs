using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;
using ODC.Modules.Documents.PublicApi;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// The services of the contracts: their cards, the register, the reminders and the limit of changes.
/// </summary>
internal static class ContractServices
{
    /// <summary>
    /// Registers the services, the options and the rate limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddContracts(this IServiceCollection services)
    {
        services.AddOptions<ContractOptions>().BindConfiguration(ContractOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<ContractDesk>();
        services.AddScoped<ContractClosing>();
        services.AddScoped<ContractProtocols>();
        services.AddScoped<ContractRegister>();
        services.AddScoped<ContractReminders>();
        services.AddScoped<IContractFacts, ContractFacts>();
        services.AddReportJob<ExportContractsQuery>("documents.contracts");

        services.AddOptions<ContractRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<ContractRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.ContractChanges;
            options.AddPolicy(ContractRateLimitPolicies.ContractChanges, context => PersonRateLimits.Within(context, ContractRateLimitPolicies.ContractChanges, limit, TimeSpan.FromHours(1)));
        });
    }
}
