namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// How the deadline of an appeal is extended.
/// </summary>
/// <param name="DueOn">The new last day.</param>
/// <param name="Reason">Why.</param>
/// <param name="InformedOn">The day the applicant was told in writing.</param>
/// <param name="Ground">The legal ground; a request needs one.</param>
/// <param name="DecidedBy">The head, or their deputy, who decided it; an appeal needs one.</param>
public sealed record AppealExtension(DateOnly DueOn, string Reason, DateOnly InformedOn, RequestExtensionGround? Ground = null, string? DecidedBy = null);
