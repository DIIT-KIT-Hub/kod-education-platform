namespace ODC.Processing.Core.Images;

/// <summary>
/// What an image is encoded for: it decides the sizes and the budget (<see cref="ImagePreset"/>).
/// </summary>
public enum ImageKind
{
    /// <summary>
    /// A square profile photo.
    /// </summary>
    Avatar,

    /// <summary>
    /// An image of an article.
    /// </summary>
    News,

    /// <summary>
    /// A photo of a conversation.
    /// </summary>
    Chat,
}
