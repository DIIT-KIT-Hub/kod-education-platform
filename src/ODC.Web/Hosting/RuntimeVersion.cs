using System.Reflection;

namespace ODC.Web.Hosting;

/// <summary>
/// The .NET runtime the server runs on must carry the fixes of the security bulletin the packages were updated for
/// (review R7-V03): the runtime 11.0.0 and its ASP.NET Core are affected, 11.0.1 is fixed, and a framework-dependent
/// app runs on whatever runtime the server has installed. Outside Development the start and every operator command
/// refuse to run (exit 2, logged) on a runtime — <c>Microsoft.NETCore.App</c> (<see cref="Environment.Version"/>) or
/// <c>Microsoft.AspNetCore.App</c> (the informational version of its assembly) — older than <see cref="Minimum"/>; in
/// Development it is a warning. The setting <c>Runtime:MinimumVersion</c> may raise the minimum (after a later
/// bulletin, before a release of the cabinet raises the constant), never lower it: a lower value is ignored with a
/// warning, one that is no version stops the start. CI checks the build server the same way
/// (<c>.github/dotnet/runtime-gate.mjs</c>).
/// </summary>
internal static partial class RuntimeVersion
{
    /// <summary>
    /// The setting that may raise the minimum.
    /// </summary>
    public const string MinimumSetting = "Runtime:MinimumVersion";

    /// <summary>
    /// The oldest runtime with the fixes this release of the cabinet relies on.
    /// </summary>
    public static readonly Version Minimum = new(11, 0, 1);

    /// <summary>
    /// Checks the runtime of this process (and logs what it found).
    /// </summary>
    /// <param name="services">The application's services (built).</param>
    /// <returns>Why the process must not run, or <see langword="null"/> when it may.</returns>
    public static string? Check(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RuntimeVersion).FullName!);
        var verdict = Judge(
            Environment.Version,
            AspNetCoreVersion(),
            services.GetRequiredService<IConfiguration>()[MinimumSetting],
            services.GetRequiredService<IHostEnvironment>().IsDevelopment());
        if (verdict.Warning is { } warning)
        {
            LogWarning(logger, warning);
        }

        if (verdict.Refusal is { } refusal)
        {
            LogRefused(logger, refusal);
        }

        return verdict.Refusal;
    }

    /// <summary>
    /// Judges the runtime.
    /// </summary>
    /// <param name="runtime">The version of <c>Microsoft.NETCore.App</c>.</param>
    /// <param name="aspNetCore">The version of <c>Microsoft.AspNetCore.App</c>, or <see langword="null"/> when it cannot
    /// be read.</param>
    /// <param name="configured">The value of <see cref="MinimumSetting"/>, if any.</param>
    /// <param name="development">Whether the environment is Development.</param>
    /// <returns>Why the process must not run (<see langword="null"/> when it may) and what to warn of.</returns>
    internal static (string? Refusal, string? Warning) Judge(Version runtime, Version? aspNetCore, string? configured, bool development)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        var minimum = Minimum;
        string? note = null;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Version.TryParse(configured.Trim(), out var raised))
            {
                return ($"{MinimumSetting} is \"{configured}\", which is no version (for example 11.0.2).", null);
            }

            if (Normalize(raised) >= minimum)
            {
                minimum = Normalize(raised);
            }
            else
            {
                note = $"{MinimumSetting} {configured} is below the minimum of this release ({Minimum}) and is ignored: the setting may only raise it.";
            }
        }

        var outdated = new List<string>();
        if (Normalize(runtime) < minimum)
        {
            outdated.Add($"Microsoft.NETCore.App {Normalize(runtime)}");
        }

        if (aspNetCore is not null && Normalize(aspNetCore) < minimum)
        {
            outdated.Add($"Microsoft.AspNetCore.App {Normalize(aspNetCore)}");
        }

        if (outdated.Count == 0)
        {
            return (null, note);
        }

        var problem = $"The .NET runtime is older than {minimum}, the oldest one with the security fixes this release relies on: {string.Join(", ", outdated)}. Install the .NET runtime {minimum} or newer (ASP.NET Core Runtime, docs/DEPLOYMENT.md) and start again.";
        if (!development)
        {
            return (problem, note);
        }

        problem += " (Development: the start goes on.)";
        return (null, note is null ? problem : $"{note} {problem}");
    }

    /// <summary>
    /// Reads a version from an informational version (<c>11.0.1+3f2a…</c>, <c>11.0.0-rc.2.25502.107</c>).
    /// </summary>
    /// <param name="informational">The informational version.</param>
    /// <returns>The version, or <see langword="null"/> when it holds none.</returns>
    internal static Version? FromInformational(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational))
        {
            return null;
        }

        var end = informational.IndexOfAny(['+', '-']);
        return Version.TryParse(end < 0 ? informational : informational[..end], out var version) ? Normalize(version) : null;
    }

    /// <summary>
    /// The version of the ASP.NET Core shared framework this process runs on.
    /// </summary>
    /// <returns>The version, or <see langword="null"/> when it cannot be read.</returns>
    internal static Version? AspNetCoreVersion()
        => FromInformational(typeof(WebApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>
    /// A version of three numbers (a missing build counts as 0, a revision is left out).
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The version of three numbers.</returns>
    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    /// <summary>
    /// Logs a warning about the runtime or its setting.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="warning">The warning.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Warning}")]
    private static partial void LogWarning(ILogger logger, string warning);

    /// <summary>
    /// Logs why the process refuses to run.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="refusal">The reason.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The server does not start: {Refusal}")]
    private static partial void LogRefused(ILogger logger, string refusal);
}
