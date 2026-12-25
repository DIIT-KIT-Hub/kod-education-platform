namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// The place a journal gave an item.
/// </summary>
/// <param name="JournalId">The journal.</param>
/// <param name="Flow">Its flow.</param>
/// <param name="Year">The Kyiv year the number counts in.</param>
/// <param name="Number">The number of the counter.</param>
/// <param name="Index">The whole index.</param>
/// <param name="Day">The Kyiv day of the registration.</param>
public sealed record RegistrationStamp(Guid JournalId, DocumentFlow Flow, int Year, long Number, string Index, DateOnly Day);
