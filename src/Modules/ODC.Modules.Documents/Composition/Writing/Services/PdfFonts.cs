namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// The fonts of a PDF.
/// </summary>
/// <param name="Regular">The font of plain text.</param>
/// <param name="Bold">The font of bold text.</param>
internal sealed record PdfFonts(IPdfFont Regular, IPdfFont Bold)
{
    /// <summary>
    /// The fonts built into the assembly, read once.
    /// </summary>
    private static readonly Lazy<PdfFonts> Loaded = new(static () => new PdfFonts(Load("Manrope-Regular", isBold: false), Load("Manrope-Bold", isBold: true)));

    /// <summary>
    /// Gets Manrope (SIL Open Font License 1.1), the font of the cabinet.
    /// </summary>
    public static PdfFonts Embedded => Loaded.Value;

    /// <summary>
    /// Reads a font built into the assembly.
    /// </summary>
    /// <param name="name">The name of the font.</param>
    /// <param name="isBold">Whether it is a bold one.</param>
    /// <returns>The font.</returns>
    private static TrueTypeFont Load(string name, bool isBold)
    {
        var resource = $"ODC.Modules.Documents.Fonts.{name}.ttf";
        using var stream = typeof(PdfFonts).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"The resource {resource} is missing.");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return new TrueTypeFont(name, isBold, data);
    }
}
