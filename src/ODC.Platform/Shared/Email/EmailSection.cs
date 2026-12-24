namespace ODC.Platform.Shared.Email;

/// <summary>
/// A list of links under a heading in an e-mail (a digest).
/// </summary>
/// <param name="Title">The heading.</param>
/// <param name="Links">The lines.</param>
public sealed record EmailSection(string Title, IReadOnlyList<EmailLink> Links);
