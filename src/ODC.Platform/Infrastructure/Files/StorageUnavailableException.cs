namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The object storage did not do what it was asked: no answer in time, a refusal, an object that changed while it was
/// read. A failure of input and output like the disk's, so whoever bears with the one bears with the other; a request
/// answers 503 <c>storage_unavailable</c>. A missing object is a <see cref="FileNotFoundException"/> instead.
/// </summary>
/// <param name="message">What failed (no secret and no address).</param>
/// <param name="innerException">The cause.</param>
public sealed class StorageUnavailableException(string message, Exception? innerException = null) : IOException(message, innerException);
