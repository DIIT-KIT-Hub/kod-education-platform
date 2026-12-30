using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// The kinds of exports and imports the modules register, and the settings of the jobs.
/// </summary>
public sealed class JobKindsTests
{
    [Fact]
    public void An_export_and_an_import_may_have_one_name()
    {
        using var provider = new ServiceCollection()
            .AddReportJob<JobSheetQuery>("people", 3)
            .AddImportJob<ScriptedImport>("people")
            .AddSingleton<JobKinds>()
            .BuildServiceProvider();
        var kinds = provider.GetRequiredService<JobKinds>();

        var report = kinds.FindReport(typeof(JobSheetQuery));
        Assert.NotNull(report);
        Assert.Equal(("people", 3, JobDirection.Export), (report.Name, report.Version, report.Direction));
        Assert.Same(report, kinds.Find(JobDirection.Export, "people"));
        Assert.Equal(typeof(ScriptedImport), kinds.Find(JobDirection.Import, "people")?.Target);
        Assert.Equal(["people"], kinds.NamesOf(JobDirection.Import));
        Assert.Null(kinds.Find(JobDirection.Import, "People"));
        Assert.Null(kinds.FindReport(typeof(ScriptedImport)));
    }

    [Fact]
    public void A_name_or_a_work_registered_twice_is_refused()
    {
        var services = new ServiceCollection()
            .AddReportJob<JobSheetQuery>("people")
            .AddImportJob<ScriptedImport>("people");

        Assert.Throws<InvalidOperationException>(() => services.AddReportJob<JobSheetQuery>("another"));
        Assert.Throws<InvalidOperationException>(() => services.AddImportJob<GuardedImport>("people"));
        Assert.Throws<InvalidOperationException>(() => services.AddImportJob<ScriptedImport>("another"));
    }

    [Fact]
    public void A_name_the_database_does_not_hold_is_refused()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddReportJob<JobSheetQuery>(string.Empty));
        Assert.Throws<ArgumentException>(() => services.AddReportJob<JobSheetQuery>(new string('k', BackgroundJob.KindMaxLength + 1)));
        services.AddReportJob<JobSheetQuery>(new string('k', BackgroundJob.KindMaxLength));
    }

    [Fact]
    public void The_settings_of_a_cabinet_that_changed_none_are_valid() => Assert.Empty(ProblemsOf(new JobOptions()));

    [Fact]
    public void Settings_out_of_their_ranges_are_refused()
    {
        var low = new JobOptions
        {
            Concurrency = 0,
            Period = TimeSpan.FromSeconds(1),
            MaxDuration = TimeSpan.FromSeconds(59),
            NoticeAfter = TimeSpan.FromSeconds(-1),
            ResultHours = 0,
            SourceHours = 0,
            RetentionDays = 0,
            UnfinishedPerPerson = 0,
            UnfinishedPerOrganization = 0,
            MaxResultMegabytes = 0,
        };
        var high = new JobOptions
        {
            Concurrency = 17,
            Period = TimeSpan.FromMinutes(11),
            MaxDuration = TimeSpan.FromHours(25),
            NoticeAfter = TimeSpan.FromHours(2),
            ResultHours = 721,
            SourceHours = 169,
            RetentionDays = 366,
            UnfinishedPerPerson = 51,
            UnfinishedPerOrganization = 1001,
            MaxResultMegabytes = 102_401,
        };
        var all = typeof(JobOptions).GetProperties().Select(static p => p.Name).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(all, ProblemsOf(low));
        Assert.Equal(all, ProblemsOf(high));
    }

    /// <summary>
    /// Validates settings as the start does.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The names of the refused ones, in order.</returns>
    private static List<string> ProblemsOf(JobOptions options)
    {
        List<ValidationResult> problems = [];
        Validator.TryValidateObject(options, new ValidationContext(options), problems, validateAllProperties: true);
        return [.. problems.SelectMany(static p => p.MemberNames).Order(StringComparer.Ordinal)];
    }
}
