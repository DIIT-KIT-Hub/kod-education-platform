using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Scanning;

namespace ODC.Platform.UnitTests.Infrastructure.Scanning;

/// <summary>
/// The conversation with clamd: only a whole file answered «OK» is clean, malware is named, and whatever goes wrong — an
/// error, a limit, silence, an unknown or endless answer, nobody listening — means the file was not scanned.
/// </summary>
public sealed class ClamAvScannerTests
{
    /// <summary>
    /// The harmless test string of the antivirus industry, in two pieces so no scanner takes this source for it.
    /// </summary>
    private static readonly string TestVirus = string.Concat(@"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-", "ANTIVIRUS-TEST-FILE!$H+H*");

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(ClamAvScanner.ChunkLength)]
    [InlineData((3 * ClamAvScanner.ChunkLength) + 17)]
    public async Task A_clean_file_arrives_whole_in_bounded_chunks(int size)
    {
        await using var clamd = new FakeClamd();
        using var scanner = Scanner(clamd.Port);
        var file = RandomNumberGenerator.GetBytes(size);

        Assert.Equal(ScanResult.Clean, await ScanAsync(scanner, file));

        Assert.Equal(file, Assert.Single(clamd.Received));
        Assert.All(clamd.Chunks, static length => Assert.InRange(length, 1, ClamAvScanner.ChunkLength));
    }

    [Fact]
    public async Task The_version_tells_when_the_signatures_were_built_and_silence_tells_nothing()
    {
        await using var clamd = new FakeClamd();
        using var scanner = Scanner(clamd.Port);

        Assert.Equal(new DateTimeOffset(2026, 12, 24, 9, 26, 38, TimeSpan.Zero), (await scanner.FindVersionAsync(Token))?.SignaturesBuiltAt);

        clamd.Version = "COMMAND\r\nUNAVAILABLE\0"u8.ToArray();
        Assert.Equal(new ScannerVersion("COMMAND??UNAVAILABLE", null), await scanner.FindVersionAsync(Token));
        clamd.Version = "cut off"u8.ToArray();
        Assert.Null(await scanner.FindVersionAsync(Token));
        clamd.Version = null;
        Assert.Null(await scanner.FindVersionAsync(Token));
    }

    [Fact]
    public async Task Malware_is_named()
    {
        await using var clamd = new FakeClamd
        {
            Answer = static file => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(file).Contains(TestVirus, StringComparison.Ordinal) ? "stream: Eicar-Signature FOUND\0" : "stream: OK\0"),
        };
        using var scanner = Scanner(clamd.Port);

        Assert.Equal(ScanResult.Infected("Eicar-Signature"), await ScanAsync(scanner, Encoding.ASCII.GetBytes(TestVirus)));
        Assert.Equal(ScanResult.Clean, await ScanAsync(scanner, "text"u8.ToArray()));
    }

    [Fact]
    public async Task A_file_beyond_the_limits_of_clamd_is_neither_clean_nor_malware_r8_e04()
    {
        await using var clamd = new FakeClamd { Answer = static _ => "stream: Heuristics.Limits.Exceeded.MaxFiles FOUND\0"u8.ToArray() };
        using var scanner = Scanner(clamd.Port);

        Assert.Equal(ScanResult.TooComplex("Heuristics.Limits.Exceeded.MaxFiles"), await ScanAsync(scanner, [1]));
    }

    [Fact]
    public async Task The_name_of_malware_is_a_short_printable_line()
    {
        await using var clamd = new FakeClamd { Answer = static _ => Encoding.Latin1.GetBytes($"stream: A\r\n{new string('b', 300)} FOUND\0") };
        using var scanner = Scanner(clamd.Port);

        var result = await ScanAsync(scanner, [1]);

        Assert.Equal(ScanOutcome.Infected, result.Outcome);
        Assert.StartsWith("A??b", result.Detail, StringComparison.Ordinal);
        Assert.Equal(128, result.Detail!.Length);
    }

    [Theory]
    [InlineData("stream: Can't allocate memory ERROR\0")]
    [InlineData("stream: OK")]
    [InlineData("stream: OK \0")]
    [InlineData("OK\0")]
    [InlineData("stream: FOUND\0")]
    [InlineData("HTTP/1.1 400 Bad Request\r\n\r\n\0")]
    [InlineData("\0")]
    [InlineData("")]
    public async Task An_error_and_an_answer_that_is_not_exactly_ok_make_no_file_clean(string answer)
    {
        await using var clamd = new FakeClamd { Answer = _ => Encoding.ASCII.GetBytes(answer) };
        using var scanner = Scanner(clamd.Port);

        Assert.Equal(ScanOutcome.Unavailable, (await ScanAsync(scanner, [1, 2, 3])).Outcome);
    }

    [Fact]
    public async Task An_answer_longer_than_the_limit_is_not_read_on()
    {
        await using var clamd = new FakeClamd { Answer = static _ => [.. Enumerable.Repeat((byte)'a', ClamAvScanner.MaxReplyLength), 0] };
        using var scanner = Scanner(clamd.Port);

        Assert.Equal(ScanOutcome.Unavailable, (await ScanAsync(scanner, [1])).Outcome);
    }

    [Fact]
    public async Task A_file_above_the_limit_of_the_daemon_was_not_scanned()
    {
        await using var clamd = new FakeClamd { StreamLimit = ClamAvScanner.ChunkLength };
        using var scanner = Scanner(clamd.Port);

        // Whether the answer or the broken connection arrives first is the system's choice: neither is a clean file.
        Assert.Equal(ScanOutcome.Unavailable, (await ScanAsync(scanner, new byte[8 * ClamAvScanner.ChunkLength])).Outcome);
    }

    [Fact]
    public async Task A_file_above_the_cabinets_limit_is_not_sent_whatever_length_it_declares()
    {
        await using var clamd = new FakeClamd();
        using var scanner = Scanner(clamd.Port, static options => options.MaxScanMegabytes = 1);
        var file = new byte[(1024 * 1024) + 1];

        Assert.Equal(ScanOutcome.Unavailable, (await ScanAsync(scanner, file)).Outcome);
        Assert.Empty(clamd.Chunks);

        using var content = new MemoryStream(file);
        Assert.Equal(ScanOutcome.Unavailable, (await scanner.ScanAsync(content, 1, "test", Token)).Outcome);
        Assert.Empty(clamd.Received);
    }

    [Fact]
    public async Task A_daemon_that_stays_silent_is_given_up_in_time()
    {
        await using var clamd = new FakeClamd { Answer = static _ => null };
        using var scanner = Scanner(clamd.Port, static options => options.TimeoutSeconds = 1);

        Assert.Equal(ScanResult.Unavailable("clamd did not answer in time"), await ScanAsync(scanner, [1]));
    }

    [Fact]
    public async Task A_client_that_goes_away_ends_the_scan()
    {
        await using var clamd = new FakeClamd { Answer = static _ => null };
        using var scanner = Scanner(clamd.Port);
        using var client = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var content = new MemoryStream([1]);

        var scan = scanner.ScanAsync(content, 1, "test", client.Token);
        await client.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
    }

    [Fact]
    public async Task Nobody_listening_is_an_answer_and_no_exception()
    {
        using var scanner = Scanner(FreePort());

        Assert.Equal(ScanOutcome.Unavailable, (await ScanAsync(scanner, [1])).Outcome);
        Assert.False(await scanner.IsAvailableAsync(Token));
    }

    [Fact]
    public async Task A_file_that_gets_no_turn_was_not_scanned_and_the_turn_comes_back()
    {
        await using var clamd = new FakeClamd { Answer = static _ => null };
        using var scanner = Scanner(clamd.Port, static options => options.MaxConcurrentScans = 1);
        scanner.LaneWait = TimeSpan.FromMilliseconds(50);
        using var client = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var content = new MemoryStream([1]);
        var first = scanner.ScanAsync(content, 1, "test", client.Token);

        Assert.Equal(ScanResult.Unavailable("every scan of this server is busy"), await ScanAsync(scanner, [2]));

        await client.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        clamd.Answer = static _ => "stream: OK\0"u8.ToArray();
        Assert.Equal(ScanResult.Clean, await ScanAsync(scanner, [3]));
    }

    [Fact]
    public async Task A_ping_is_answered_by_clamd_alone()
    {
        await using var clamd = new FakeClamd();
        using var scanner = Scanner(clamd.Port);

        Assert.True(await scanner.IsAvailableAsync(Token));
        clamd.Pong = "220 mail.example.com\0"u8.ToArray();
        Assert.False(await scanner.IsAvailableAsync(Token));
    }

    /// <summary>
    /// A scanner of the daemon on a port of this machine.
    /// </summary>
    /// <param name="port">The port.</param>
    /// <param name="configure">Changes the settings.</param>
    /// <returns>The scanner.</returns>
    private static ClamAvScanner Scanner(int port, Action<AntivirusOptions>? configure = null)
    {
        var options = new AntivirusOptions { Host = "127.0.0.1", Port = port };
        configure?.Invoke(options);
        return new ClamAvScanner(Options.Create(options), TimeProvider.System);
    }

    /// <summary>
    /// Scans bytes.
    /// </summary>
    /// <param name="scanner">The scanner.</param>
    /// <param name="file">The bytes.</param>
    /// <returns>The result.</returns>
    private static async Task<ScanResult> ScanAsync(ClamAvScanner scanner, byte[] file)
    {
        using var content = new MemoryStream(file);
        return await scanner.ScanAsync(content, file.Length, "test", Token);
    }

    /// <summary>
    /// A port nobody listens on.
    /// </summary>
    /// <returns>The port.</returns>
    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
