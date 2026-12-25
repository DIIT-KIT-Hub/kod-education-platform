namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// The organization a document belongs to, whose seal its route asks for.
/// </summary>
/// <param name="Id">The organization (a unit of the structure).</param>
/// <param name="Name">Its name.</param>
/// <param name="Code">Its code (ЄДРПОУ): the certificate of the seal must name the same one.</param>
internal sealed record SealingOrganization(Guid Id, string Name, string Code);
