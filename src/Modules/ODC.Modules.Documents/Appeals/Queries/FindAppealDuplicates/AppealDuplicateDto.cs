using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;

/// <summary>
/// An earlier appeal of the same applicant about the same.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Index">The registration index.</param>
/// <param name="RegisteredOn">The Kyiv day of the registration.</param>
/// <param name="State">Where the work on it stands.</param>
public sealed record AppealDuplicateDto(Guid Id, string Index, DateOnly RegisteredOn, AppealState State);
