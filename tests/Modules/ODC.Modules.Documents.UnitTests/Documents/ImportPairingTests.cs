using ODC.Modules.Documents.Documents.Import.Services;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The pairs of an import: which signature file belongs to which original, by their names.
/// </summary>
public sealed class ImportPairingTests
{
    [Fact]
    public void A_signature_named_after_a_file_belongs_to_it()
        => Assert.Equal([(1, 0), (2, null)], ImportPairing.Pair(["contract.pdf", "Contract.PDF.p7s", "order.asice"]));

    [Fact]
    public void A_signature_with_the_same_stem_belongs_to_the_only_such_file()
    {
        Assert.Equal([(0, 1)], ImportPairing.Pair(["contract.p7s", "contract.docx"]));

        // Two files of that name: the person chooses, nobody guesses.
        Assert.Equal([(0, null), (1, null), (2, null)], ImportPairing.Pair(["contract.p7s", "contract.docx", "contract.pdf"]));
    }

    [Fact]
    public void An_original_belongs_to_one_signature_only()
        => Assert.Equal([(1, 0), (2, null)], ImportPairing.Pair(["contract.pdf", "contract.pdf.p7s", "contract.p7s"]));
}
