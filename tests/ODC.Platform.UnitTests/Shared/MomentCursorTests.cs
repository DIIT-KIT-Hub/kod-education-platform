using ODC.Platform.Shared.Paging;

namespace ODC.Platform.UnitTests.Shared;

public sealed class MomentCursorTests
{
    [Fact]
    public void A_place_survives_the_way_to_the_client_and_back()
    {
        var place = new MomentCursor(new DateTimeOffset(2026, 12, 23, 10, 15, 30, 123, 456, TimeSpan.Zero), Guid.NewGuid());

        Assert.True(MomentCursor.TryParse(place.ToString(), out var read));

        Assert.Equal(place, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-00000000000000000000000000000000")]
    [InlineData("12-0000000000000000000000000000000g")]
    [InlineData("-5-00000000000000000000000000000000")]
    [InlineData("9223372036854775807-00000000000000000000000000000000")]
    [InlineData("99999999999999999999-00000000000000000000000000000000")]
    public void Anything_else_is_no_place(string? text) => Assert.False(MomentCursor.TryParse(text, out _));
}
