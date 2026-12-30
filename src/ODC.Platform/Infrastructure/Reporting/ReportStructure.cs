using System.Globalization;
using System.Text;
using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The structure of a PDF: what is a heading, a row and a cell, in the order it is read. Screen readers and programs that
/// take the text out use it. It is no claim of PDF/UA, which asks for a check nobody made here.
/// </summary>
internal sealed class ReportStructure
{
    /// <summary>
    /// The most cells of a file with a structure: every cell takes an object of the file and memory until its end, and nobody
    /// listens to a register longer than that.
    /// </summary>
    public const int MaxCells = 20_000;

    /// <summary>
    /// The element of every part, by the pages.
    /// </summary>
    private readonly List<List<ReportNode>> _parts = [];

    /// <summary>
    /// Gets the whole file.
    /// </summary>
    public ReportNode Root { get; } = new("Document", string.Empty);

    /// <summary>
    /// Takes a number for a part of an element on a page.
    /// </summary>
    /// <param name="node">The element.</param>
    /// <param name="page">The index of the page.</param>
    /// <returns>The number.</returns>
    public int Take(ReportNode node, int page)
    {
        ArgumentNullException.ThrowIfNull(node);
        while (_parts.Count <= page)
        {
            _parts.Add([]);
        }

        var number = _parts[page].Count;
        _parts[page].Add(node);
        node.Parts.Add((page, number));
        return number;
    }

    /// <summary>
    /// Writes the structure.
    /// </summary>
    /// <param name="pdf">The objects of the file.</param>
    /// <param name="pages">The numbers of the objects of the pages.</param>
    /// <returns>The number of its object.</returns>
    public int Write(IPdfObjects pdf, IReadOnlyList<int> pages)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(pages);
        var tree = pdf.Reserve();
        Reserve(pdf, Root);
        Write(pdf, Root, tree, pages);

        var parents = new StringBuilder();
        for (var page = 0; page < pages.Count; page++)
        {
            var owners = page < _parts.Count ? _parts[page] : [];
            var list = pdf.Add($"[{string.Join(' ', owners.Select(static n => Reference(n.Object)))}]");
            _ = parents.Append(CultureInfo.InvariantCulture, $"{page} {Reference(list)} ");
        }

        var numbers = pdf.Add($"<< /Nums [{parents}] >>");
        pdf.Set(tree, string.Create(CultureInfo.InvariantCulture, $"<< /Type /StructTreeRoot /K [{Reference(Root.Object)}] /ParentTree {Reference(numbers)} /ParentTreeNextKey {pages.Count} >>"));
        return tree;
    }

    /// <summary>
    /// Takes numbers for an element and everything inside it.
    /// </summary>
    /// <param name="pdf">The objects of the file.</param>
    /// <param name="node">The element.</param>
    private static void Reserve(IPdfObjects pdf, ReportNode node)
    {
        node.Object = pdf.Reserve();
        foreach (var child in node.Children)
        {
            Reserve(pdf, child);
        }
    }

    /// <summary>
    /// Writes an element and everything inside it.
    /// </summary>
    /// <param name="pdf">The objects of the file.</param>
    /// <param name="node">The element.</param>
    /// <param name="parent">The number of what it stands in.</param>
    /// <param name="pages">The numbers of the pages.</param>
    private static void Write(IPdfObjects pdf, ReportNode node, int parent, IReadOnlyList<int> pages)
    {
        var value = new StringBuilder();
        _ = value.Append(CultureInfo.InvariantCulture, $"<< /Type /StructElem /S /{node.Tag} /P {Reference(parent)}");
        if (node.Entries.Length > 0)
        {
            _ = value.Append(' ').Append(node.Entries);
        }

        if (node.Parts.Count > 0)
        {
            // The parts on the page of the first one are named by their numbers alone.
            var first = node.Parts[0].Page;
            _ = value.Append(CultureInfo.InvariantCulture, $" /Pg {Reference(pages[first])} /K [");
            _ = value.AppendJoin(' ', node.Parts.Select(part => part.Page == first
                ? part.Number.ToString(CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"<< /Type /MCR /Pg {Reference(pages[part.Page])} /MCID {part.Number} >>")));
            _ = value.Append(']');
        }
        else if (node.Children.Count > 0)
        {
            _ = value.Append(" /K [").AppendJoin(' ', node.Children.Select(static child => Reference(child.Object))).Append(']');
        }

        pdf.Set(node.Object, value.Append(" >>").ToString());
        foreach (var child in node.Children)
        {
            Write(pdf, child, node.Object, pages);
        }
    }

    /// <summary>
    /// Refers to an object.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <returns>The reference.</returns>
    private static string Reference(int number) => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R");
}
