using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// A type a file may be taken for.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">Its name as it is stored.</param>
/// <param name="Signs">Its signs; without any its name alone tells it.</param>
internal sealed record KnownType(Guid Id, string Name, IReadOnlyList<TypeSign> Signs);
