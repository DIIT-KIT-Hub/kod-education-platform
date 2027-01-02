using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Opens the streams of a file encrypted by the standard security handler (ISO 32000-1, 7.6; ISO 32000-2 for AES-256)
/// under the empty user password: a file whose writer only forbade copying or printing, which every viewer opens without
/// asking. Only the search of the texts reads so (<see cref="PdfBudget.Tolerant"/>); a file that needs a password stays
/// closed. The strings of the file's dictionaries are not decrypted: the text reader reads none of them.
/// </summary>
internal sealed class PdfCipher
{
    /// <summary>
    /// The 32 bytes a password is padded with (algorithm 2, step a): the empty password is these bytes.
    /// </summary>
    private static readonly byte[] Padding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    /// <summary>
    /// The key of the file.
    /// </summary>
    private readonly byte[] _key;

    /// <summary>
    /// How its streams are encrypted.
    /// </summary>
    private readonly Method _method;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfCipher"/> class.
    /// </summary>
    /// <param name="key">The key of the file.</param>
    /// <param name="method">How its streams are encrypted.</param>
    private PdfCipher(byte[] key, Method method)
    {
        _key = key;
        _method = method;
    }

    /// <summary>
    /// How the streams of a file are encrypted.
    /// </summary>
    private enum Method
    {
        /// <summary>
        /// Not at all: the crypt filter of the streams is the identity.
        /// </summary>
        None,

        /// <summary>
        /// RC4 with a key per object.
        /// </summary>
        Rc4,

        /// <summary>
        /// AES-128 in CBC mode with a key per object.
        /// </summary>
        Aes128,

        /// <summary>
        /// AES-256 in CBC mode with the key of the file.
        /// </summary>
        Aes256,
    }

    /// <summary>
    /// Opens a file with the empty user password.
    /// </summary>
    /// <param name="encrypt">The encryption dictionary.</param>
    /// <param name="identifier">The first identifier of the file (<c>/ID</c>), empty when it has none.</param>
    /// <returns>The cipher, or <see langword="null"/> when the file needs a password or is encrypted another way.</returns>
    public static PdfCipher? Open(PdfValue encrypt, byte[] identifier)
    {
        ArgumentNullException.ThrowIfNull(encrypt);
        ArgumentNullException.ThrowIfNull(identifier);
        if (encrypt.NameAt("Filter") != "Standard"
            || !Integer(encrypt, "V", 0, out var version)
            || !Integer(encrypt, "R", 0, out var revision)
            || encrypt["O"] is not { Kind: PdfValueKind.String } owner
            || encrypt["U"] is not { Kind: PdfValueKind.String } user)
        {
            return null;
        }

        var method = version switch
        {
            1 or 2 => Method.Rc4,
            4 or 5 => MethodOf(encrypt, version),
            _ => (Method?)null,
        };
        if (method is null)
        {
            return null;
        }

        if (version == 5)
        {
            return revision is 5 or 6 && KeyOf256(encrypt, user.Bytes, revision) is { } long256 ? new PdfCipher(long256, method.Value) : null;
        }

        if (revision is < 2 or > 4 || !Integer(encrypt, "P", 0, out var permissions) || owner.Bytes.Length < 32 || user.Bytes.Length < 32)
        {
            return null;
        }

        var bits = LengthOf(encrypt, version);
        if (bits is < 40 or > 128 || bits % 8 != 0)
        {
            return null;
        }

        var plainMetadata = revision >= 4 && encrypt["EncryptMetadata"] is { Kind: PdfValueKind.Boolean, Boolean: false };
        var key = KeyOf(owner.Bytes, (int)permissions, identifier, revision, revision == 2 ? 5 : (int)bits / 8, plainMetadata);
        return Opens(key, user.Bytes, identifier, revision) ? new PdfCipher(key, method.Value) : null;
    }

    /// <summary>
    /// Decrypts the data of a stream.
    /// </summary>
    /// <param name="data">The bytes holding the stream.</param>
    /// <param name="start">Where its data begins.</param>
    /// <param name="length">How long it is.</param>
    /// <param name="number">The stream's object number.</param>
    /// <param name="generation">Its generation.</param>
    /// <param name="budget">The budget of the reading.</param>
    /// <returns>The plain data.</returns>
    public byte[] Decrypt(byte[] data, int start, int length, int number, int generation, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(budget);
        budget.Bytes(length);
        var span = data.AsSpan(start, length);
        switch (_method)
        {
            case Method.None:
                return span.ToArray();
            case Method.Rc4:
                return Rc4(ObjectKey(number, generation, salted: false), span);
            case Method.Aes128:
                return Aes(ObjectKey(number, generation, salted: true), span);
            default:
                return Aes(_key, span);
        }
    }

    /// <summary>
    /// Reads an integer of the encryption dictionary.
    /// </summary>
    /// <param name="encrypt">The dictionary.</param>
    /// <param name="key">The entry.</param>
    /// <param name="fallback">The value of a missing entry.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the entry is an integer or missing.</returns>
    private static bool Integer(PdfValue encrypt, string key, long fallback, out long value)
    {
        value = fallback;
        return encrypt[key] is not { } entry || entry.TryInteger(out value);
    }

    /// <summary>
    /// The method of the crypt filter the streams name (<c>/StmF</c> in <c>/CF</c>).
    /// </summary>
    /// <param name="encrypt">The encryption dictionary.</param>
    /// <param name="version">Its version, 4 or 5.</param>
    /// <returns>The method, or <see langword="null"/> when the reader does not know it.</returns>
    private static Method? MethodOf(PdfValue encrypt, long version)
    {
        var name = encrypt.NameAt("StmF") ?? "Identity";
        if (name == "Identity")
        {
            return Method.None;
        }

        return (encrypt["CF"]?[name]?.NameAt("CFM"), version) switch
        {
            ("V2", 4) => Method.Rc4,
            ("AESV2", 4) => Method.Aes128,
            ("AESV3", 5) => Method.Aes256,
            _ => null,
        };
    }

    /// <summary>
    /// The length of the file's key in bits: the dictionary's own, else the crypt filter's, which some writers give in bytes.
    /// </summary>
    /// <param name="encrypt">The encryption dictionary.</param>
    /// <param name="version">Its version.</param>
    /// <returns>The length.</returns>
    private static long LengthOf(PdfValue encrypt, long version)
    {
        if (encrypt["Length"] is { } own && own.TryInteger(out var bits))
        {
            return bits;
        }

        if (version == 4 && encrypt["CF"]?[encrypt.NameAt("StmF") ?? string.Empty]?["Length"] is { } filter && filter.TryInteger(out var length))
        {
            return length < 40 ? length * 8 : length;
        }

        return version == 4 ? 128 : 40;
    }

    /// <summary>
    /// Computes the key of a file from the empty user password (algorithm 2).
    /// </summary>
    /// <param name="owner">The entry <c>/O</c>.</param>
    /// <param name="permissions">The entry <c>/P</c>.</param>
    /// <param name="identifier">The first identifier of the file.</param>
    /// <param name="revision">The revision of the handler, 2 to 4.</param>
    /// <param name="length">The length of the key in bytes.</param>
    /// <param name="plainMetadata">Whether the metadata is left plain.</param>
    /// <returns>The key.</returns>
    private static byte[] KeyOf(byte[] owner, int permissions, byte[] identifier, long revision, int length, bool plainMetadata)
    {
        var input = new byte[Padding.Length + 32 + 4 + identifier.Length + (plainMetadata ? 4 : 0)];
        Padding.CopyTo(input, 0);
        owner.AsSpan(0, 32).CopyTo(input.AsSpan(32));
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(64), permissions);
        identifier.CopyTo(input, 68);
        if (plainMetadata)
        {
            input.AsSpan(68 + identifier.Length).Fill(0xFF);
        }

        var hash = Md5(input);
        if (revision >= 3)
        {
            for (var round = 0; round < 50; round++)
            {
                hash = Md5(hash.AsSpan(0, length));
            }
        }

        return hash[..length];
    }

    /// <summary>
    /// Tells whether a key is the one the empty user password gives: it must make the entry <c>/U</c> (algorithms 4 to 6).
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="user">The entry <c>/U</c>.</param>
    /// <param name="identifier">The first identifier of the file.</param>
    /// <param name="revision">The revision of the handler, 2 to 4.</param>
    /// <returns>Whether the file opens without a password.</returns>
    private static bool Opens(byte[] key, byte[] user, byte[] identifier, long revision)
    {
        if (revision == 2)
        {
            return Rc4(key, Padding).AsSpan().SequenceEqual(user.AsSpan(0, 32));
        }

        var value = Md5([.. Padding, .. identifier]);
        var round = new byte[key.Length];
        for (var i = 0; i < 20; i++)
        {
            for (var k = 0; k < key.Length; k++)
            {
                round[k] = (byte)(key[k] ^ i);
            }

            value = Rc4(round, value);
        }

        return value.AsSpan().SequenceEqual(user.AsSpan(0, 16));
    }

    /// <summary>
    /// Computes the key of a file encrypted with AES-256 from the empty user password (ISO 32000-2, algorithms 2.A, 2.B and 11).
    /// </summary>
    /// <param name="encrypt">The encryption dictionary.</param>
    /// <param name="user">The entry <c>/U</c>: the hash, the validation salt and the key salt.</param>
    /// <param name="revision">The revision of the handler, 5 or 6.</param>
    /// <returns>The key, or <see langword="null"/> when the file needs a password.</returns>
    private static byte[]? KeyOf256(PdfValue encrypt, byte[] user, long revision)
    {
        if (user.Length < 48 || encrypt["UE"] is not { Kind: PdfValueKind.String, Bytes.Length: 32 } wrapped)
        {
            return null;
        }

        if (!Hash(user.AsSpan(32, 8), revision).AsSpan().SequenceEqual(user.AsSpan(0, 32)))
        {
            return null;
        }

        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = Hash(user.AsSpan(40, 8), revision);
        return aes.DecryptCbc(wrapped.Bytes, new byte[16], PaddingMode.None);
    }

    /// <summary>
    /// The hash of the empty password with a salt: SHA-256 for revision 5, the hardened hash of revision 6.
    /// </summary>
    /// <param name="salt">The salt.</param>
    /// <param name="revision">The revision of the handler.</param>
    /// <returns>The 32 bytes of the hash.</returns>
    private static byte[] Hash(ReadOnlySpan<byte> salt, long revision)
    {
        var key = SHA256.HashData(salt);
        if (revision == 5)
        {
            return key;
        }

        using var aes = System.Security.Cryptography.Aes.Create();
        for (var round = 0; ; round++)
        {
            // The password is empty: the block is the key alone, 64 times.
            var block = new byte[key.Length * 64];
            for (var i = 0; i < 64; i++)
            {
                key.CopyTo(block, i * key.Length);
            }

            aes.Key = key[..16];
            var encrypted = aes.EncryptCbc(block, key.AsSpan(16, 16), PaddingMode.None);
            var sum = 0;
            for (var i = 0; i < 16; i++)
            {
                sum += encrypted[i];
            }

            key = (sum % 3) switch
            {
                0 => SHA256.HashData(encrypted),
                1 => SHA384.HashData(encrypted),
                _ => SHA512.HashData(encrypted),
            };
            if (round >= 63 && encrypted[^1] <= round - 31)
            {
                return key[..32];
            }
        }
    }

    /// <summary>
    /// The MD5 digest the format's own key derivation uses.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <returns>The digest.</returns>
#pragma warning disable CA5351, S4790 // the key derivation of the PDF format itself: nothing is protected by it here, a file is only read
    private static byte[] Md5(ReadOnlySpan<byte> data) => MD5.HashData(data);
#pragma warning restore CA5351, S4790

    /// <summary>
    /// Applies RC4, the cipher of the format's older revisions.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="data">The data.</param>
    /// <returns>The data encrypted or decrypted.</returns>
    private static byte[] Rc4(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        Span<byte> state = stackalloc byte[256];
        for (var i = 0; i < 256; i++)
        {
            state[i] = (byte)i;
        }

        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + state[i] + key[i % key.Length]) & 0xFF;
            (state[i], state[j]) = (state[j], state[i]);
        }

        var result = new byte[data.Length];
        for (int at = 0, i = 0, j = 0; at < data.Length; at++)
        {
            i = (i + 1) & 0xFF;
            j = (j + state[i]) & 0xFF;
            (state[i], state[j]) = (state[j], state[i]);
            result[at] = (byte)(data[at] ^ state[(state[i] + state[j]) & 0xFF]);
        }

        return result;
    }

    /// <summary>
    /// Decrypts AES in CBC mode: the first block is the initialization vector, the last one holds the padding. A stream
    /// whose length or padding its writer got wrong is read as far as it goes, as viewers read it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="data">The data.</param>
    /// <returns>The plain data.</returns>
    private static byte[] Aes(byte[] key, ReadOnlySpan<byte> data)
    {
        var whole = data.Length - (data.Length % 16);
        if (whole < 32)
        {
            return [];
        }

        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        var plain = aes.DecryptCbc(data[16..whole], data[..16], PaddingMode.None);
        var padding = plain[^1];
        return padding is >= 1 and <= 16 && plain.AsSpan(plain.Length - padding).IndexOfAnyExcept(padding) < 0 ? plain[..^padding] : plain;
    }

    /// <summary>
    /// The key of one object (algorithm 1): the file's key, the object's number and generation and, for AES, a salt.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="generation">The generation.</param>
    /// <param name="salted">Whether the cipher is AES.</param>
    /// <returns>The key.</returns>
    private byte[] ObjectKey(int number, int generation, bool salted)
    {
        var input = new byte[_key.Length + 5 + (salted ? 4 : 0)];
        _key.CopyTo(input, 0);
        input[_key.Length] = (byte)number;
        input[_key.Length + 1] = (byte)(number >> 8);
        input[_key.Length + 2] = (byte)(number >> 16);
        input[_key.Length + 3] = (byte)generation;
        input[_key.Length + 4] = (byte)(generation >> 8);
        if (salted)
        {
            "sAlT"u8.CopyTo(input.AsSpan(_key.Length + 5));
        }

        return Md5(input)[..Math.Min(_key.Length + 5, 16)];
    }
}
