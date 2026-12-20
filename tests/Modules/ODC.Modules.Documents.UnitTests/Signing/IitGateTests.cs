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
        Assert.True(gate.TryEnter(NationalSignaturePriority.Low, TimeSpan.Zero));

        var tool = Task.Run(() => Take(gate, NationalSignaturePriority.Low, "tool", order), TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        var document = Task.Run(() => Take(gate, NationalSignaturePriority.High, "document", order), TestContext.Current.CancellationToken);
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
        Assert.True(gate.TryEnter(NationalSignaturePriority.High, TimeSpan.Zero));
        var document = Task.Run(() => gate.TryEnter(NationalSignaturePriority.High, TimeSpan.FromSeconds(10)), TestContext.Current.CancellationToken);
        await Eventually.UntilAsync(() => gate.WaitingHigh == 1, TimeSpan.FromSeconds(10), "the document waits");

        Assert.False(gate.TryEnter(NationalSignaturePriority.Low, TimeSpan.FromMilliseconds(50)));

        gate.Exit();
        Assert.True(await document);
        Assert.False(gate.TryEnter(NationalSignaturePriority.Low, TimeSpan.FromMilliseconds(50)));
        Assert.False(gate.TryEnter(NationalSignaturePriority.High, TimeSpan.FromMilliseconds(50)));
        Assert.Equal(0, gate.WaitingHigh);

        gate.Exit();
        Assert.True(gate.TryEnter(NationalSignaturePriority.Low, TimeSpan.Zero));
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
    private static bool Take(IitGate gate, NationalSignaturePriority priority, string who, ConcurrentQueue<string> order)
    {
        if (!gate.TryEnter(priority, TimeSpan.FromSeconds(10)))
        {
            return false;
        }

        order.Enqueue(who);
        Thread.Sleep(50);
        gate.Exit();
        return true;
    }
}
