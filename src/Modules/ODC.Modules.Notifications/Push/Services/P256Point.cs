using System.Globalization;
using System.Numerics;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// Checks a public key a browser sends: an uncompressed point that lies on P-256. A point of another curve would let its
/// sender learn of the key it is combined with, and the cryptographic libraries do not all refuse one the same way.
/// </summary>
internal static class P256Point
{
    /// <summary>
    /// The prime of the field.
    /// </summary>
    private static readonly BigInteger Prime = Parse("00FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF");

    /// <summary>
    /// The coefficient <c>b</c> of the curve <c>y² = x³ − 3x + b</c>.
    /// </summary>
    private static readonly BigInteger B = Parse("005AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B");

    /// <summary>
    /// Whether bytes are an uncompressed point of the curve.
    /// </summary>
    /// <param name="point">The bytes.</param>
    /// <returns>The result.</returns>
    public static bool IsValid(ReadOnlySpan<byte> point)
    {
        if (point.Length != PushEncryption.PointLength || point[0] != 4)
        {
            return false;
        }

        var x = new BigInteger(point[1..33], isUnsigned: true, isBigEndian: true);
        var y = new BigInteger(point[33..], isUnsigned: true, isBigEndian: true);
        if (x >= Prime || y >= Prime)
        {
            return false;
        }

        var difference = ((y * y) - (x * x * x) + (3 * x) - B) % Prime;
        return difference.IsZero;
    }

    /// <summary>
    /// Reads a constant of the curve.
    /// </summary>
    /// <param name="hex">The digits, with a leading zero that keeps the number positive.</param>
    /// <returns>The number.</returns>
    private static BigInteger Parse(string hex) => BigInteger.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
}
