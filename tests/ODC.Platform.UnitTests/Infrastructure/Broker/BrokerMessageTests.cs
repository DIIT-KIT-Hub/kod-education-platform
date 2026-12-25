using System.Text;
using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// The form of the broker's messages: identifiers only, and anything else is refused.
/// </summary>
public sealed class BrokerMessageTests
{
    /// <summary>
    /// An identifier of the examples.
    /// </summary>
    private const string Id = "0195f3a0-0000-7000-8000-000000000001";

    /// <summary>
    /// Another identifier of the examples.
    /// </summary>
    private const string Batch = "0195f3a0-0000-7000-8000-000000000002";

    [Fact]
    public void A_pointer_names_the_database_the_batch_and_the_messages_and_nothing_else()
    {
        var master = new OutboxPointer(null, Guid.Parse(Batch), [Guid.Parse(Id)]).ToBody();
        var organization = new OutboxPointer(Guid.Parse(Id), Guid.Parse(Batch), [Guid.Parse(Id)]).ToBody();

        Assert.Equal($$"""{"v":1,"database":"master","batch":"{{Batch}}","messages":["{{Id}}"]}""", Encoding.UTF8.GetString(master));
        Assert.Equal($$"""{"v":1,"database":"{{Id}}","batch":"{{Batch}}","messages":["{{Id}}"]}""", Encoding.UTF8.GetString(organization));
        Assert.Null(OutboxPointer.Read(master)!.Database);
        Assert.Equal(Guid.Parse(Id), OutboxPointer.Read(organization)!.Database);
    }

    [Fact]
    public void The_largest_pointer_and_signal_are_read()
    {
        var pointer = new OutboxPointer(Guid.NewGuid(), Guid.NewGuid(), Ids(OutboxPointer.MaxMessages));
        var signal = new SignalMessage(SignalNames.OutboxDue, Ids(SignalMessage.MaxIds));

        Assert.Equal(pointer.Messages, OutboxPointer.Read(pointer.ToBody())!.Messages);
        Assert.Equal(signal.Ids, SignalMessage.Read(signal.ToBody())!.Ids);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("""{"database":"master","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":2,"database":"master","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":"1","database":"master","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":1,"batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":1,"database":"postgres","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":1,"database":"00000000-0000-0000-0000-000000000000","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":1,"database":"master","batch":7,"messages":["ID"]}""")]
    [InlineData("""{"v":1,"database":"master","batch":"BATCH","messages":[]}""")]
    [InlineData("""{"v":1,"database":"master","batch":"BATCH","messages":"ID"}""")]
    [InlineData("""{"v":1,"database":"master","batch":"BATCH","messages":["ID",1]}""")]
    [InlineData("""{"v":1,"database":"master","batch":"BATCH","messages":["ID' OR 1=1"]}""")]
    [InlineData("""{"v":1,"database":"master","database":"ID","batch":"BATCH","messages":["ID"]}""")]
    [InlineData("""{"v":1,"database":"master","batch":"BATCH","messages":[[[[["ID"]]]]]}""")]
    public void What_is_no_pointer_is_refused(string body)
        => Assert.Null(OutboxPointer.Read(Encoding.UTF8.GetBytes(body.Replace("BATCH", Batch, StringComparison.Ordinal).Replace("ID", Id, StringComparison.Ordinal))));

    [Fact]
    public void A_pointer_over_its_limits_is_refused()
    {
        var many = new OutboxPointer(null, Guid.NewGuid(), Ids(OutboxPointer.MaxMessages + 1)).ToBody();
        var padded = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(new OutboxPointer(null, Guid.NewGuid(), Ids(1)).ToBody()) + new string(' ', OutboxPointer.MaxBytes));

        Assert.Null(OutboxPointer.Read(many));
        Assert.Null(OutboxPointer.Read(padded));
    }

    [Theory]
    [InlineData("""{"v":1,"name":"drop.tables","ids":[]}""")]
    [InlineData("""{"v":1,"name":"email.queued"}""")]
    [InlineData("""{"v":1,"name":"email.queued","ids":["x"]}""")]
    [InlineData("""{"v":3,"name":"email.queued","ids":[]}""")]
    public void What_is_no_signal_is_refused(string body) => Assert.Null(SignalMessage.Read(Encoding.UTF8.GetBytes(body)));

    /// <summary>
    /// Makes identifiers.
    /// </summary>
    /// <param name="count">How many.</param>
    /// <returns>The identifiers.</returns>
    private static List<Guid> Ids(int count) => [.. Enumerable.Range(0, count).Select(static _ => Guid.NewGuid())];
}
