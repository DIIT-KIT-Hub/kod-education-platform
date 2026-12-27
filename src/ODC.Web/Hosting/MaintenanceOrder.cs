using System.Globalization;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Text;

namespace ODC.Web.Hosting;

/// <summary>
/// What the operator's command <c>maintenance</c> was asked to do, read from its arguments. Its times are Kyiv time.
/// </summary>
/// <param name="Verb">What to do: <see cref="Status"/>, <see cref="On"/>, <see cref="Until"/> or <see cref="Off"/>.</param>
/// <param name="Plan">The plan of <see cref="On"/>.</param>
/// <param name="EndsAt">The new planned end of <see cref="Until"/>.</param>
internal sealed record MaintenanceOrder(string Verb, MaintenancePlan? Plan = null, DateTimeOffset? EndsAt = null)
{
    /// <summary>
    /// The name of the command.
    /// </summary>
    public const string Name = "maintenance";

    /// <summary>
    /// Shows the open window.
    /// </summary>
    public const string Status = "status";

    /// <summary>
    /// Begins or plans a maintenance.
    /// </summary>
    public const string On = "on";

    /// <summary>
    /// Moves the planned end.
    /// </summary>
    public const string Until = "until";

    /// <summary>
    /// Ends or cancels the maintenance.
    /// </summary>
    public const string Off = "off";

    /// <summary>
    /// How the command writes and reads a moment.
    /// </summary>
    public const string MomentFormat = "yyyy-MM-dd HH:mm";

    /// <summary>
    /// The option that begins at a moment.
    /// </summary>
    private const string FromOption = "--from";

    /// <summary>
    /// The option that names the planned end.
    /// </summary>
    private const string UntilOption = "--until";

    /// <summary>
    /// The option that names the planned length.
    /// </summary>
    private const string ForOption = "--for";

    /// <summary>
    /// The option that names the moment of the announcement.
    /// </summary>
    private const string AnnounceOption = "--announce-from";

    /// <summary>
    /// The option that ends the maintenance by itself; it takes no value.
    /// </summary>
    private const string AutoEndOption = "--auto-end";

    /// <summary>
    /// The option with the Ukrainian message.
    /// </summary>
    private const string MessageUkOption = "--message-uk";

    /// <summary>
    /// The option with the English message.
    /// </summary>
    private const string MessageEnOption = "--message-en";

    /// <summary>
    /// The planned length when none is given, in minutes.
    /// </summary>
    private const int DefaultMinutes = 60;

    /// <summary>
    /// The largest length read, in minutes: a year. The settings allow far less; this only keeps the sum a moment.
    /// </summary>
    private const int LargestMinutes = 366 * 24 * 60;

    /// <summary>
    /// The options followed by a value.
    /// </summary>
    private static readonly HashSet<string> Valued = new(StringComparer.Ordinal) { FromOption, UntilOption, ForOption, AnnounceOption, MessageUkOption, MessageEnOption };

    /// <summary>
    /// Counts the arguments that are the command's own; the settings of the host follow them. The value of an option is the
    /// command's whatever it begins with.
    /// </summary>
    /// <param name="args">The command line, the command first.</param>
    /// <returns>How many belong to the command.</returns>
    public static int CountArguments(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var count = 1;
        while (count < args.Length)
        {
            if (Valued.Contains(args[count]))
            {
                count = Math.Min(count + 2, args.Length);
            }
            else if (args[count] == AutoEndOption || !args[count].StartsWith("--", StringComparison.Ordinal))
            {
                count++;
            }
            else
            {
                break;
            }
        }

        return count;
    }

    /// <summary>
    /// Reads the arguments.
    /// </summary>
    /// <param name="command">The command and its arguments.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The order, or nothing when the arguments are wrong.</returns>
    public static MaintenanceOrder? Read(string[] command, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Length < 2)
        {
            return null;
        }

        return command[1].ToLowerInvariant() switch
        {
            Status when command.Length == 2 => new MaintenanceOrder(Status),
            Off when command.Length == 2 => new MaintenanceOrder(Off),
            Until when command.Length == 3 && ReadMoment(command[2]) is { } end => new MaintenanceOrder(Until, EndsAt: end),
            On when command.Length > 2 && ReadMode(command[2]) is { } mode && ReadOptions(command[3..]) is { } given && ReadPlan(mode, given, now) is { } plan => new MaintenanceOrder(On, plan),
            _ => null,
        };
    }

    /// <summary>
    /// Writes a moment in Kyiv time.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    public static string Write(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString(MomentFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Names a mode as the command takes it.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    public static string Write(MaintenanceMode mode) => mode == MaintenanceMode.Full ? "full" : "read-only";

    /// <summary>
    /// Reads a mode.
    /// </summary>
    /// <param name="text">The argument.</param>
    /// <returns>The mode, or nothing.</returns>
    private static MaintenanceMode? ReadMode(string text) => text.ToLowerInvariant() switch
    {
        "read-only" => MaintenanceMode.ReadOnly,
        "full" => MaintenanceMode.Full,
        _ => null,
    };

    /// <summary>
    /// Reads a moment of Kyiv time; one the change to summer time skips does not exist.
    /// </summary>
    /// <param name="text">The argument.</param>
    /// <returns>The moment in UTC, or nothing.</returns>
    private static DateTimeOffset? ReadMoment(string text)
        => DateTime.TryParseExact(text, MomentFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) && !KyivTime.Zone.IsInvalidTime(local)
            ? new DateTimeOffset(local, KyivTime.Zone.GetUtcOffset(local)).ToUniversalTime()
            : null;

    /// <summary>
    /// Splits the options of <see cref="On"/> into names and values.
    /// </summary>
    /// <param name="arguments">The arguments after the mode.</param>
    /// <returns>The options, or nothing when one is unknown, repeated or has no value.</returns>
    private static Dictionary<string, string>? ReadOptions(string[] arguments)
    {
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        var rest = new Queue<string>(arguments);
        while (rest.TryDequeue(out var option))
        {
            var value = string.Empty;
            var known = Valued.Contains(option) ? rest.TryDequeue(out value) : option == AutoEndOption;
            if (!known || !given.TryAdd(option, value ?? string.Empty))
            {
                return null;
            }
        }

        return given;
    }

    /// <summary>
    /// Makes the plan of the options.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="given">The options.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The plan, or nothing when a value is wrong or the end is given twice.</returns>
    private static MaintenancePlan? ReadPlan(MaintenanceMode mode, Dictionary<string, string> given, DateTimeOffset now)
    {
        if (!TryReadMoment(given, FromOption, out var from) || !TryReadMoment(given, UntilOption, out var until) || !TryReadMoment(given, AnnounceOption, out var announced))
        {
            return null;
        }

        var minutes = DefaultMinutes;
        if (given.TryGetValue(ForOption, out var length)
            && (until is not null || !int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out minutes) || minutes is < 1 or > LargestMinutes))
        {
            return null;
        }

        return new MaintenancePlan(
            mode,
            from,
            until ?? (from ?? now).AddMinutes(minutes),
            announced,
            given.ContainsKey(AutoEndOption),
            given.GetValueOrDefault(MessageUkOption),
            given.GetValueOrDefault(MessageEnOption));
    }

    /// <summary>
    /// Reads the moment of an option.
    /// </summary>
    /// <param name="given">The options.</param>
    /// <param name="option">The option.</param>
    /// <param name="moment">The moment; nothing when the option was not given.</param>
    /// <returns><see langword="false"/> when its value is no moment.</returns>
    private static bool TryReadMoment(Dictionary<string, string> given, string option, out DateTimeOffset? moment)
    {
        moment = null;
        if (!given.TryGetValue(option, out var text))
        {
            return true;
        }

        moment = ReadMoment(text);
        return moment is not null;
    }
}
