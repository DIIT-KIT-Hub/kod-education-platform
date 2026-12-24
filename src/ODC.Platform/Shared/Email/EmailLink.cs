namespace ODC.Platform.Shared.Email;

/// <summary>
/// A link in the text of an e-mail.
/// </summary>
/// <param name="Text">What the link says.</param>
/// <param name="Url">The address it opens.</param>
/// <param name="Note">A short remark under it (a moment), or <see langword="null"/>.</param>
public sealed record EmailLink(string Text, string Url, string? Note = null);
