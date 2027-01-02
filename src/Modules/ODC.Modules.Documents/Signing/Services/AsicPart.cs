namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An entry of an ASiC container as the file keeps it.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Content">The unpacked content.</param>
/// <param name="Header">What the directory and the entry's own header say alike, from the version that reads the entry to its
/// unpacked size: the flags, the method, the time, the checksum and the sizes.</param>
/// <param name="EncodedName">The bytes of the name.</param>
/// <param name="Data">The data as it is packed.</param>
internal sealed record AsicPart(string Name, byte[] Content, byte[] Header, byte[] EncodedName, byte[] Data)
{
    /// <summary>
    /// Whether another entry is this one byte for byte.
    /// </summary>
    /// <param name="other">The other entry.</param>
    /// <returns>Whether it is.</returns>
    public bool IsSameAs(AsicPart other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return EncodedName.AsSpan().SequenceEqual(other.EncodedName) && Header.AsSpan().SequenceEqual(other.Header) && Data.AsSpan().SequenceEqual(other.Data);
    }
}
