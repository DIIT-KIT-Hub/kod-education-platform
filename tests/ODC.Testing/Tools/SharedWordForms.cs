using ODC.Platform.Infrastructure.Morphology;
using ODC.Platform.Shared.Text;

namespace ODC.Testing.Tools;

/// <summary>
/// The real Ukrainian dictionary, read once for all tests of a process: every world builds containers of its own, and each
/// would otherwise read the dictionary again.
/// </summary>
internal static class SharedWordForms
{
    /// <summary>
    /// Gets the forms of Ukrainian words.
    /// </summary>
    public static IWordForms Instance { get; } = new WordForms();
}
