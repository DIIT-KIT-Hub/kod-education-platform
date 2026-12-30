using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Registers the exports and imports done in the background.
/// </summary>
public static class JobServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds an export: ordered through <see cref="IReportDesk"/>, prepared by a worker.
        /// </summary>
        /// <typeparam name="TQuery">The query: a record whose values are read back as they were written.</typeparam>
        /// <param name="kind">The name of the kind; it never changes.</param>
        /// <param name="version">Raised when a query kept by the version before would mean something else.</param>
        /// <param name="format">The format of a file whose query names none.</param>
        /// <returns>The services.</returns>
        public IServiceCollection AddReportJob<TQuery>(string kind, int version = 1, string format = "Pdf")
            where TQuery : IQuery<Result<DownloadableFile>>
            => services.AddKind(new ReportJobKind<TQuery>(kind, version, format));

        /// <summary>
        /// Adds an import: a file given at <c>/api/v1/imports/{kind}</c>, checked and saved by a worker.
        /// </summary>
        /// <typeparam name="TImport">The import.</typeparam>
        /// <param name="kind">The name of the kind; it never changes.</param>
        /// <param name="version">Raised when the choices kept by the version before would mean something else.</param>
        /// <returns>The services.</returns>
        public IServiceCollection AddImportJob<TImport>(string kind, int version = 1)
            where TImport : class, IImportJob
        {
            services.AddScoped<TImport>();
            return services.AddKind(new ImportJobKind(kind, version, typeof(TImport)));
        }

        /// <summary>
        /// Registers the jobs of the platform: the desks, the runner and the worker's service.
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The services.</returns>
        internal IServiceCollection AddJobs(IConfiguration configuration)
        {
            services.Configure<JobOptions>(configuration.GetSection(JobOptions.SectionName));
            services.AddSingleton<JobKinds>();
            services.AddSingleton<JobSeals>();
            services.AddSingleton<JobSchedule>();
            services.AddSingleton<JobRunner>();
            services.AddSingleton<IStoredFileReferences, JobFileReferences>();
            services.AddSingleton<IMemberTraces, JobTraces>();
            services.AddScoped<WorkConfirmation>();
            services.AddScoped<RightsFingerprint>();
            services.AddScoped<JobStore>();
            services.AddScoped<JobHygiene>();
            services.AddScoped<JobOrders>();
            services.AddScoped<IImportDesk, ImportDesk>();
            services.AddScoped<IJobDesk, JobDesk>();
            services.AddBackgroundWork<BackgroundJobService>(WorkPlace.Worker, DuringMaintenance.Pauses);

            // What waits is in the memory of the process that runs the jobs, so only its readiness tells of it.
            if (services.FindProcessRole().RunsBackgroundWork)
            {
                services.AddHealthChecks().AddCheck<JobHealthCheck>("jobs", tags: [HealthCheckTags.Ready]);
            }

            return services;
        }

        /// <summary>
        /// Adds a kind; the start fails on a name or a target registered twice.
        /// </summary>
        /// <param name="kind">The kind.</param>
        /// <returns>The services.</returns>
        private IServiceCollection AddKind(JobKind kind)
        {
            if (kind.Name.Length is 0 or > BackgroundJob.KindMaxLength)
            {
                throw new ArgumentException($"The name of a kind of jobs has 1 to {BackgroundJob.KindMaxLength} characters.", nameof(kind));
            }

            foreach (var known in services.Select(static s => s.IsKeyedService ? null : s.ImplementationInstance).OfType<JobKind>())
            {
                if ((known.Direction == kind.Direction && string.Equals(known.Name, kind.Name, StringComparison.Ordinal)) || known.Target == kind.Target)
                {
                    throw new InvalidOperationException($"The kind of jobs {kind.Name} ({kind.Target.Name}) is registered already as {known.Name} ({known.Target.Name}).");
                }
            }

            services.AddSingleton(kind);
            return services;
        }
    }
}
