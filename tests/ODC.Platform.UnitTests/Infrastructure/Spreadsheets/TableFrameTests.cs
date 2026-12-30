using System.Buffers.Binary;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Workbooks;

namespace ODC.Platform.UnitTests.Infrastructure.Spreadsheets;

/// <summary>
/// The answer with the rows of a table: read back as it was written, and nothing else is taken for one.
/// </summary>
public sealed class TableFrameTests
{
    /// <summary>
    /// A small table.
    /// </summary>
    private static readonly TableRows Table = new(3, [["Email", "Ім'я"], ["a@example.com", string.Empty], ["😀"]]);

    [Fact]
    public void A_table_reads_back_as_it_was_written()
    {
        var frame = TableFrame.Write(Table);
        var read = TableFrame.Read(frame, 3, 2);

        Assert.NotNull(read);
        Assert.Equal(3, read.FirstRow);
        Assert.Equal(Table.Rows, read.Rows);
        Assert.True(frame.Length <= TableFrame.MaxLength(3, 2));
        Assert.Empty(TableFrame.Read(TableFrame.Write(TableRows.None), 1, 1)!.Rows);
    }

    [Fact]
    public void An_answer_that_is_not_exactly_a_table_of_the_asked_size_is_none()
    {
        var right = TableFrame.Write(Table);

        Assert.Null(TableFrame.Read(right, 2, 2));
        Assert.Null(TableFrame.Read(right, 3, 1));
        Assert.Null(TableFrame.Read([.. right, 0], 3, 2));
        Assert.Null(TableFrame.Read(right.AsSpan(0, right.Length - 1), 3, 2));
        Assert.Null(TableFrame.Read([], 3, 2));
        Assert.Null(TableFrame.Read("<html></html>, long enough for a header"u8, 3, 2));
        Assert.Null(Changed(4, 2));
        Assert.Null(Changed(12, -1));
        Assert.Null(Changed(12, int.MaxValue));

        // The number of cells of the first row, then the length of its first cell.
        Assert.Null(Changed(TableFrame.HeaderLength, -1));
        Assert.Null(Changed(TableFrame.HeaderLength + 4, int.MaxValue));

        // A text that is no UTF-8.
        var broken = right.ToArray();
        broken[TableFrame.HeaderLength + 8] = 0xFF;
        Assert.Null(TableFrame.Read(broken, 3, 2));

        TableRows? Changed(int place, int number)
        {
            var frame = right.ToArray();
            BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(place), number);
            return TableFrame.Read(frame, 3, 2);
        }
    }

    [Fact]
    public void The_cabinet_takes_no_more_than_it_asked_for_and_nothing_a_reader_would_not_give()
    {
        Assert.True(TableCheck.Passes(Table, 3, 2));
        Assert.False(TableCheck.Passes(Table, 2, 2));
        Assert.False(TableCheck.Passes(Table, 3, 1));
        Assert.False(TableCheck.Passes(Table with { FirstRow = 0 }, 3, 2));
        Assert.False(TableCheck.Passes(new TableRows(1, [["a\0b"]]), 3, 2));
        var longText = new string('a', 1_000_000);
        Assert.False(TableCheck.Passes(new TableRows(1, [.. Enumerable.Repeat<IReadOnlyList<string>>([longText], 9)]), 10, 1));
    }

    [Theory]
    [InlineData("A1", true)]
    [InlineData("XFD1048576", true)]
    [InlineData("a1", false)]
    [InlineData("A", false)]
    [InlineData("1", false)]
    [InlineData("ABCD1", false)]
    [InlineData("A1<b>", false)]
    [InlineData("A12345678", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_address_of_a_cell_is_shown_to_the_person(string? address, bool isCell) => Assert.Equal(isCell, TableCheck.IsCell(address));

    [Fact]
    public void Every_refusal_has_a_name_both_sides_read_alike()
    {
        foreach (var verdict in Enum.GetValues<TableVerdict>().Where(static verdict => verdict != TableVerdict.Read))
        {
            Assert.Equal(verdict, TableRequest.RefusalOf(TableRequest.NameOf(verdict)));
        }

        Assert.Null(TableRequest.RefusalOf(ProcessingOutcomes.NotAnImage));
        Assert.Null(TableRequest.RefusalOf(null));
        Assert.Equal((TableKind.Csv, TableKind.Xlsx, null), (TableRequest.KindOf("csv"), TableRequest.KindOf("xlsx"), TableRequest.KindOf("ods")));
    }

    [Theory]
    [InlineData("10001,100", true)]
    [InlineData("1,1", true)]
    [InlineData("0,1", false)]
    [InlineData("10002,1", false)]
    [InlineData("1,101", false)]
    [InlineData("-1,1", false)]
    [InlineData("1", false)]
    [InlineData("1,1,1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_size_a_request_asks_for_has_its_limits(string? text, bool isTaken) => Assert.Equal(isTaken, TableRequest.TryParse(text, out _, out _));
}
