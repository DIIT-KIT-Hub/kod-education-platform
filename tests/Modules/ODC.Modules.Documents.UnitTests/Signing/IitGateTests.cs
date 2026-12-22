using System.Collections.Concurrent;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The gate of the IIT library: one caller at a time, the signatures of documents before the file signing tool, and
/// every caller giving up after its wait (review R3-T03, R3-N03).
/// </summary>
public sealed class IitGateTests
{
    [Fact]
    public async Task A_signature_of_a_document_goes_before_the_tool_that_waited_longer()
    {
        var gate = new IitGate();
        var order = new ConcurrentQueue<string>();
        Assert.True(await gate.TryEnterAsync(NationalSignaturePriority.Low, TimeSpan.Zero, TestContext.Current.CancellationToken));

        var tool = TakeAsync(gate, NationalSignaturePriority.Low, "tool", order);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        var document = TakeAsync(gate, NationalSignaturePriority.High, "document", order);
        await Eventually.UntilAsync(() => gate.WaitingHigh == 1, TimeSpan.FromSeconds(10), "the document waits");

        gate.Exit();
        Assert.True(await document);
        Assert.True(await tool);
        Assert.Equal(["document", "tool"], order);
    }

    [Fact]
    public async Task The_tool_does_not_enter_while_a_document_waits_even_when_the_library_is_free_for_a_moment()
    {
        var gate = new IitGate();
        Assert.True(await gate.TryEnterAsync(NationalSignaturePriority.High, TimeSpan.Zero, TestContext.Current.CancellationToken));
        var document = gate.TryEnterAsync(NationalSignaturePriority.High, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Eventually.UntilAsync(() => gate.WaitingHigh == 1, TimeSpan.FromSeconds(10), "the document waits");

        Assert.False(await gate.TryEnterAsync(NationalSignaturePriority.Low, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken));

        gate.Exit();
        Assert.True(await document);
        Assert.False(await gate.TryEnterAsync(NationalSignaturePriority.Low, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken));
        Assert.False(await gate.TryEnterAsync(NationalSignaturePriority.High, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken));
        Assert.Equal(0, gate.WaitingHigh);

        gate.Exit();
        Assert.True(await gate.TryEnterAsync(NationalSignaturePriority.Low, TimeSpan.Zero, TestContext.Current.CancellationToken));
        gate.Exit();
    }

    [Fact]
    public async Task A_caller_that_gives_up_waiting_blocks_nobody()
    {
        var gate = new IitGate();
        Assert.True(await gate.TryEnterAsync(NationalSignaturePriority.High, TimeSpan.Zero, TestContext.Current.CancellationToken));
        using var gone = new CancellationTokenSource();
        var cancelled = gate.TryEnterAsync(NationalSignaturePriority.High, TimeSpan.FromMinutes(1), gone.Token);
        var next = gate.TryEnterAsync(NationalSignaturePriority.Low, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.Equal(0, gate.WaitingHigh);

        gate.Exit();
        Assert.True(await next);
        gate.Exit();
    }

    /// <summary>
    /// Takes the gate, notes who got it, holds it a moment and gives it back.
    /// </summary>
    /// <param name="gate">The gate.</param>
    /// <param name="priority">The caller's priority.</param>
    /// <param name="who">Who the caller is.</param>
    /// <param name="order">The order in which the callers got the gate.</param>
    /// <returns>Whether the gate was taken.</returns>
    private static async Task<bool> TakeAsync(IitGate gate, NationalSignaturePriority priority, string who, ConcurrentQueue<string> order)
    {
        if (!await gate.TryEnterAsync(priority, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))
        {
            return false;
        }

        order.Enqueue(who);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        gate.Exit();
        return true;
    }
}
