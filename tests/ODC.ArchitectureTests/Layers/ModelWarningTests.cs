using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The one warning about the models that the start does not repeat
/// (<see cref="FailureLogging.WithoutScalarCollectionWarning"/>) hides nothing but what it is left out for.
/// </summary>
public sealed class ModelWarningTests
{
    [Fact]
    public void Only_the_searched_form_of_a_text_is_a_collection_mapped_as_one_value()
    {
        var warning = Assert.Single(Warnings(isLeftOut: false));

        Assert.Contains("DocumentText.Content", warning, StringComparison.Ordinal);
        Assert.Empty(Warnings(isLeftOut: true));
    }

    /// <summary>
    /// Builds the model of the organizations' databases anew and collects the warnings about scalar collections.
    /// </summary>
    /// <param name="isLeftOut">Whether the context leaves them out, as the cabinet's does.</param>
    /// <returns>The warnings.</returns>
    private static List<string> Warnings(bool isLeftOut)
    {
        var warnings = new List<string>();
        var options = new DbContextOptionsBuilder<OrganizationDbContext>();
        options.UseNpgsql("Host=localhost;Database=odc_never_opened")
            .UseSnakeCaseNamingConvention()
            .EnableServiceProviderCaching(false)
            .LogTo(warnings.Add, [CoreEventId.AccidentalScalarCollection]);
        if (isLeftOut)
        {
            _ = options.WithoutScalarCollectionWarning();
        }

        using var context = new OrganizationDbContext(options.Options);
        Assert.NotEmpty(context.Model.GetEntityTypes());
        return warnings;
    }
}
