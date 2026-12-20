using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The layout of <c>EU_SIGN_INFO</c> the server's binding of the IIT library reads (review R3-N02): the field order of
/// the vendor's description (<c>EUSignCP.h</c>, appendix A.4.8 of "EUSignMSWCPPAppendixA"), packed like the vendor's
/// C# binding reads it (<c>EUSignCP.cs</c> of EUSignCP-CS 20260824: a BOOL of 4 bytes, then the pointers without
/// padding; <c>EU_SIGN_INFO_SIZE</c> = 164). A wrong offset would read the issuer or the serial from the wrong field
/// and refuse every national signature (or, worse, write past the structure).
/// </summary>
public sealed class IitSignInfoLayoutTests
{
    /// <summary>
    /// The fields in the order of the header: a BOOL, 17 strings, two BOOLs and a SYSTEMTIME.
    /// </summary>
    private static readonly string[] HeaderOrder =
    [
        nameof(IitSignInfo.Filled),
        nameof(IitSignInfo.Issuer),
        nameof(IitSignInfo.IssuerCommonName),
        nameof(IitSignInfo.Serial),
        nameof(IitSignInfo.Subject),
        nameof(IitSignInfo.SubjectCommonName),
        nameof(IitSignInfo.SubjectOrganization),
        nameof(IitSignInfo.SubjectOrganizationUnit),
        nameof(IitSignInfo.SubjectTitle),
        nameof(IitSignInfo.SubjectState),
        nameof(IitSignInfo.SubjectLocality),
        nameof(IitSignInfo.SubjectFullName),
        nameof(IitSignInfo.SubjectAddress),
        nameof(IitSignInfo.SubjectPhone),
        nameof(IitSignInfo.SubjectEmail),
        nameof(IitSignInfo.SubjectDns),
        nameof(IitSignInfo.SubjectEdrpouCode),
        nameof(IitSignInfo.SubjectDrfoCode),
        nameof(IitSignInfo.TimeAvailable),
        nameof(IitSignInfo.TimeStamp),
        nameof(IitSignInfo.Time),
    ];

    /// <summary>
    /// In a 64-bit process the structure takes exactly the 164 bytes the vendor allocates.
    /// </summary>
    [Fact]
    public void The_structure_has_the_size_the_vendor_allocates()
    {
        Assert.True(Environment.Is64BitProcess, "The binding is for 64-bit processes only.");
        Assert.Equal(IitSignInfo.VendorSize, Unsafe.SizeOf<IitSignInfo>());
        Assert.Equal(IitSignInfo.VendorSize, Marshal.SizeOf<IitSignInfo>());
        Assert.Equal(16, Unsafe.SizeOf<IitSystemTime>());
    }

    /// <summary>
    /// Every field lies where the vendor's binding reads it: the BOOL at 0, the strings from 4 on, 8 bytes apart, the
    /// two BOOLs after the last string, the time last.
    /// </summary>
    [Fact]
    public void Every_field_lies_at_the_offset_of_the_header()
    {
        var expected = new List<(string Field, int Offset)>();
        var at = 0;
        foreach (var field in HeaderOrder)
        {
            expected.Add((field, at));
            at += field switch
            {
                nameof(IitSignInfo.Filled) or nameof(IitSignInfo.TimeAvailable) or nameof(IitSignInfo.TimeStamp) => 4,
                nameof(IitSignInfo.Time) => 16,
                _ => nint.Size,
            };
        }

        var actual = HeaderOrder.Select(static f => (f, (int)Marshal.OffsetOf<IitSignInfo>(f))).ToList();

        Assert.Equal(expected, actual);
        Assert.Equal(IitSignInfo.VendorSize, at);
        Assert.Equal(4, (int)Marshal.OffsetOf<IitSignInfo>(nameof(IitSignInfo.Issuer)));
        Assert.Equal(20, (int)Marshal.OffsetOf<IitSignInfo>(nameof(IitSignInfo.Serial)));
        Assert.Equal(148, (int)Marshal.OffsetOf<IitSignInfo>(nameof(IitSignInfo.Time)));
    }

    /// <summary>
    /// The structure declares the fields of the header and nothing else, in its order.
    /// </summary>
    [Fact]
    public void The_structure_declares_the_fields_of_the_header_in_order()
    {
        var declared = typeof(IitSignInfo).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .OrderBy(static f => Marshal.OffsetOf<IitSignInfo>(f.Name).ToInt64())
            .Select(static f => f.Name);

        Assert.Equal(HeaderOrder, declared);
    }

    /// <summary>
    /// SYSTEMTIME is eight words in the order of Windows.
    /// </summary>
    [Fact]
    public void The_time_is_eight_words_in_the_order_of_windows()
    {
        string[] order =
        [
            nameof(IitSystemTime.Year),
            nameof(IitSystemTime.Month),
            nameof(IitSystemTime.DayOfWeek),
            nameof(IitSystemTime.Day),
            nameof(IitSystemTime.Hour),
            nameof(IitSystemTime.Minute),
            nameof(IitSystemTime.Second),
            nameof(IitSystemTime.Milliseconds),
        ];

        Assert.Equal(order.Select(static (_, i) => i * 2), order.Select(static f => (int)Marshal.OffsetOf<IitSystemTime>(f)));
    }
}
