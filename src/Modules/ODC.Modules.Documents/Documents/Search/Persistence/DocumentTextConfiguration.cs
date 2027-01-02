using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Search.Domain;

namespace ODC.Modules.Documents.Documents.Search.Persistence;

/// <summary>
/// Maps the texts of the documents. PostgreSQL keeps the searched form of a text itself: a generated column
/// (<see cref="ContentProperty"/>) with an index, of the configuration <c>simple</c>, which only lowers the case: PostgreSQL
/// has no dictionary of Ukrainian, so the forms of a word are added to the query instead (<see cref="Services.SearchTerms"/>).
/// </summary>
internal sealed class DocumentTextConfiguration : IEntityTypeConfiguration<DocumentText>
{
    /// <summary>
    /// The shadow property of the generated column (the domain knows nothing of the types of PostgreSQL).
    /// </summary>
    public const string ContentProperty = "Content";

    /// <summary>
    /// The text search configuration.
    /// </summary>
    public const string Language = "simple";

    /// <summary>
    /// What parts words besides white space. PostgreSQL's parser would take <c>15/2024</c> for the name of a file and
    /// <c>odc.test</c> for a host, one word each; the search cuts what a person types at the same characters
    /// (<see cref="Services.SearchTerms"/>), so both sides agree.
    /// </summary>
    public const string Separators = "._-–—/\\@:;,+*~&?!=%#<>|^$\"'’‘ʼ`«»“”„()[]{}";

    /// <summary>
    /// Gets the expression of the generated column.
    /// </summary>
    /// <remarks>
    /// The letters the search takes for one another are folded here as in what a person types
    /// (<see cref="Services.SearchFolding"/>): the text is lowered first, so both cases fold alike.
    /// </remarks>
    public static string ContentSql
        => $"to_tsvector('{Language}'::regconfig, translate(lower(coalesce(text, '')), '{Separators.Replace("'", "''", StringComparison.Ordinal)}{Services.SearchFolding.From}Ґ', '{new string(' ', Separators.Length)}{Services.SearchFolding.To}г'))";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentText> builder)
    {
        builder.ToTable("document_texts");
        builder.HasKey(static t => new { t.DocumentId, t.FileSha256 });
        builder.Property(static t => t.FileSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(static t => t.FailureCode).HasMaxLength(DocumentText.FailureCodeMaxLength);

        builder.Property(static t => t.Source).HasDefaultValue(DocumentTextSource.Extracted);
        builder.Property(static t => t.RecognitionAttempts).HasDefaultValue(0);
        builder.Property(static t => t.RecognizedPages).HasDefaultValue(0);
        builder.HasIndex(static t => t.RecognizeAt).HasFilter("recognize_at IS NOT NULL");
        builder.HasIndex(static t => t.RecognizedAt).HasFilter("recognized_at IS NOT NULL");

        builder.Property<NpgsqlTsVector>(ContentProperty).HasColumnName("content").HasColumnType("tsvector").HasComputedColumnSql(ContentSql, stored: true);
        builder.HasIndex([ContentProperty], "ix_document_texts_content").HasDatabaseName("ix_document_texts_content").HasMethod("gin");

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static t => t.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
