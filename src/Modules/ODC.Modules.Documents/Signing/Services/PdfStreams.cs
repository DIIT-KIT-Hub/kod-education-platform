using System.IO.Compression;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Decodes the data of object and cross-reference streams: no filter or Flate, with the PNG predictors cross-reference
/// streams use. Inflation stops at <see cref="PdfLimits.MaxStreamBytes"/> per stream and counts against the check's
/// <see cref="PdfLimits.MaxDecodedBytes"/> (review R3-T02: a small stream must not inflate into the server's memory).
/// <para>
/// A dictionary two viewers decode differently is refused (review R6-Z01): the keys <c>/F</c> and <c>/DP</c> (and
/// <c>/BPC</c> of the parameters), which pdf.js takes before <c>/Filter</c>, <c>/DecodeParms</c> and
/// <c>/BitsPerComponent</c> — and <c>/F</c> names the data of another file for the others —, and parameters in an array
/// for a filter that is a name or the other way round, which pdf.js ignores.
/// </para>
/// </summary>
internal static class PdfStreams
{
    /// <summary>
    /// The size of the chunks inflated at a time.
    /// </summary>
    private const int Chunk = 64 * 1024;

    /// <summary>
    /// Decodes a stream's data.
    /// </summary>
    /// <param name="data">The file (or the data holding the stream).</param>
    /// <param name="start">The start of the stream's data.</param>
    /// <param name="length">The length of the stream's data.</param>
    /// <param name="dictionary">The stream's dictionary.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The decoded bytes.</returns>
    public static byte[] Decode(byte[] data, int start, int length, PdfValue dictionary, PdfBudget budget)
    {
        if (dictionary["F"] is not null || dictionary["DP"] is not null)
        {
            throw PdfStructureException.Malformed("A stream names its data or parameters in a way viewers read differently.");
        }

        var filter = dictionary["Filter"] switch
        {
            null => null,
            { Kind: PdfValueKind.Name } name => name.Name,
            { Kind: PdfValueKind.Array, Items: [{ Kind: PdfValueKind.Name } only] } => only.Name,
            { Kind: PdfValueKind.Array, Items: [] } => null,
            _ => throw PdfStructureException.Malformed("A stream has filters the check does not read."),
        };
        var parameters = dictionary["DecodeParms"] switch
        {
            null or { Kind: PdfValueKind.Null } => null,
            { IsDictionary: true } single => single,
            { Kind: PdfValueKind.Array, Items: [] } => null,
            { Kind: PdfValueKind.Array, Items: [var first] } when first.IsDictionary || first.Kind == PdfValueKind.Null => first.IsDictionary ? first : null,
            _ => throw PdfStructureException.Malformed("A stream has decoding parameters the check does not read."),
        };

        if (parameters is not null && (parameters["BPC"] is not null || dictionary["Filter"] is { IsArray: true } != dictionary["DecodeParms"] is { IsArray: true }))
        {
            throw PdfStructureException.Malformed("A stream has decoding parameters viewers read differently.");
        }

        byte[] decoded;
        if (filter is null)
        {
            budget.Decoded(length);
            budget.Bytes(length);
            decoded = data.AsSpan(start, length).ToArray();
        }
        else if (filter == "FlateDecode")
        {
            decoded = Inflate(data, start, length, budget);
        }
        else
        {
            throw PdfStructureException.Malformed("A stream has a filter the check does not read.");
        }

        return parameters is null ? decoded : Unpredict(decoded, parameters, budget);
    }

    /// <summary>
    /// Inflates zlib data within the limits.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <param name="start">The start of the compressed bytes.</param>
    /// <param name="length">Their length.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The inflated bytes.</returns>
    private static byte[] Inflate(byte[] data, int start, int length, PdfBudget budget)
    {
        try
        {
            using var input = new ZLibStream(new MemoryStream(data, start, length, writable: false), CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[Chunk];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                budget.Bytes(read);
                if (output.Length + read > budget.Limits.MaxStreamBytes)
                {
                    throw PdfStructureException.Limit("A stream inflates beyond its limit.");
                }

                budget.Decoded(read);
                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
        catch (InvalidDataException exception)
        {
            throw new PdfStructureException("A stream's compressed data is broken.", exception);
        }
    }

    /// <summary>
    /// Reverses a PNG predictor of one byte per sample (ISO 32000-2 §7.4.4.4); no predictor leaves the data as it is.
    /// </summary>
    /// <param name="data">The predicted rows, each with its filter byte.</param>
    /// <param name="parameters">The decoding parameters.</param>
    /// <param name="budget">The budget of the check (each row counts towards the deadline).</param>
    /// <returns>The plain rows.</returns>
    private static byte[] Unpredict(byte[] data, PdfValue parameters, PdfBudget budget)
    {
        var predictor = Integer(parameters["Predictor"], 1);
        if (predictor == 1)
        {
            return data;
        }

        var columns = Integer(parameters["Columns"], 1);
        if (predictor is < 10 or > 15 || Integer(parameters["Colors"], 1) != 1 || Integer(parameters["BitsPerComponent"], 8) != 8
            || columns is <= 0 or > 1024 || data.Length % (columns + 1) != 0)
        {
            throw PdfStructureException.Malformed("A stream has a predictor the check does not read.");
        }

        var rows = data.Length / (columns + 1);
        var plain = new byte[rows * columns];
        for (var r = 0; r < rows; r++)
        {
            budget.Bytes(columns + 1);
            var filter = data[r * (columns + 1)];
            if (filter > 4)
            {
                throw PdfStructureException.Malformed("A stream has a broken predictor row.");
            }

            for (var c = 0; c < columns; c++)
            {
                int raw = data[(r * (columns + 1)) + 1 + c];
                int left = c > 0 ? plain[(r * columns) + c - 1] : 0;
                int up = r > 0 ? plain[((r - 1) * columns) + c] : 0;
                int corner = r > 0 && c > 0 ? plain[((r - 1) * columns) + c - 1] : 0;
                var predicted = filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => 0,
                };
                plain[(r * columns) + c] = (byte)(raw + predicted);
            }
        }

        return plain;
    }

    /// <summary>
    /// Reads an integer parameter.
    /// </summary>
    /// <param name="value">The value, or null.</param>
    /// <param name="fallback">The value when absent.</param>
    /// <returns>The integer.</returns>
    private static int Integer(PdfValue? value, int fallback) => value switch
    {
        null => fallback,
        _ when value.TryInteger(out var number) && number is >= int.MinValue and <= int.MaxValue => (int)number,
        _ => throw PdfStructureException.Malformed("A decoding parameter is no integer."),
    };

    /// <summary>
    /// The Paeth predictor of PNG.
    /// </summary>
    /// <param name="left">The byte on the left.</param>
    /// <param name="up">The byte above.</param>
    /// <param name="corner">The byte above on the left.</param>
    /// <returns>The prediction.</returns>
    private static int Paeth(int left, int up, int corner)
    {
        var p = left + up - corner;
        var (pa, pb, pc) = (Math.Abs(p - left), Math.Abs(p - up), Math.Abs(p - corner));
        if (pa <= pb && pa <= pc)
        {
            return left;
        }

        return pb <= pc ? up : corner;
    }
}
