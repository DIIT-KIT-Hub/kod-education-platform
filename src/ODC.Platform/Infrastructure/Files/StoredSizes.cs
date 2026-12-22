namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// How the module of an area adds up the files it keeps (each stored file once, however many rows name it).
/// </summary>
/// <param name="Area">The area.</param>
/// <param name="OfPerson">The bytes one person keeps.</param>
/// <param name="OfEveryone">The bytes everybody keeps together.</param>
public sealed record StoredSizes(StorageArea Area, Func<Guid, CancellationToken, Task<long>> OfPerson, Func<CancellationToken, Task<long>> OfEveryone);
