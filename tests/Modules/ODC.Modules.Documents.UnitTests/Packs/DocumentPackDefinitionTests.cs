using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.UnitTests.Packs;

/// <summary>
/// The packs as they are written in the code: every type passes the rules of a type written by hand, beside the built-in
/// ones and the types of the other packs, and every text has an English translation.
/// </summary>
public sealed class DocumentPackDefinitionTests
{
    /// <summary>
    /// A day in the first half of a school year.
    /// </summary>
    private static readonly DateOnly Autumn = new(2026, 10, 21);

    [Theory]
    [InlineData("hr")]
    [InlineData("education")]
    [InlineData("accounting")]
    public void Every_type_keeps_the_rules_of_a_type_written_by_hand(string id)
    {
        var pack = DocumentPacks.Find(id, Autumn)!;
        Assert.InRange(pack.Id.Length, 1, InstalledDocumentPack.PackIdMaxLength);
        Assert.InRange(pack.Types.Count, 2, 20);
        foreach (var definition in pack.Types)
        {
            var type = definition.Create(pack.FirstSortOrder, routeId: null);

            Assert.StartsWith(id + "-", definition.Code, StringComparison.Ordinal);
            Assert.Equal((definition.Code.ToUpperInvariant(), definition.Name, definition.Description), (type.Code, type.Name, type.Description));
            Assert.Equal(definition.Fields.Count, type.Fields.Count);
            Assert.Equal(NumberTemplates.Check(definition.NumberTemplate, type.HasOwnNumbers), type.NumberTemplate);
            Assert.True(NumberTemplates.Fits(type.NumberTemplate, type.Code, string.Empty), type.Code);
        }
    }

    [Fact]
    public void The_cabinet_offers_three_packs() => Assert.Equal(["hr", "education", "accounting"], DocumentPacks.On(Autumn).Select(static p => p.Id));

    [Fact]
    public void Codes_names_and_own_numbers_never_meet()
    {
        var types = DocumentPacks.On(Autumn).SelectMany(static p => p.Types).Select(static t => t.Create(300, routeId: null)).Concat(BuiltInDocumentTypes.All).ToList();

        Assert.Equal(types.Count, types.Select(static t => t.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(types.Count, types.Select(static t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var counting = types.Where(static t => t.HasOwnNumbers).Select(static t => NumberTemplates.Resolve(t.NumberTemplate, t.Code)).ToList();
        Assert.Equal(counting.Count, counting.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(NumberTemplates.Default, counting);
    }

    [Theory]
    [InlineData("hr")]
    [InlineData("education")]
    [InlineData("accounting")]
    public void The_route_names_predefined_positions_and_ends_with_a_signature(string id)
    {
        var route = DocumentPacks.Find(id, Autumn)!.Route;

        Assert.InRange(route.Name.Length, 1, SavedRoute.NameMaxLength);
        Assert.Equal(ParticipantRole.Sign, route.Steps[^1].Role);
        string[] roles = [SystemRoles.Head, SystemRoles.DeputyHead, SystemRoles.HrSpecialist];
        Assert.All(route.Steps, step => Assert.Contains(step.RoleCode, roles));
    }

    [Theory]
    [InlineData("hr")]
    [InlineData("education")]
    [InlineData("accounting")]
    public void Every_text_of_a_preview_is_translated(string id)
    {
        var pack = DocumentPacks.Find(id, Autumn)!;
        var texts = new List<string> { pack.Name, pack.Description, pack.Route.Name };
        texts.AddRange(pack.Route.Steps.Select(static s => s.Position));
        texts.AddRange(pack.Types.SelectMany(static t => t.Fields.Select(static f => f.Label).Append(t.Name).Append(t.Description)));

        Assert.Empty(texts.Where(static t => !Texts.HasTranslation($"{DocumentPackTexts.Context}|{t}", Languages.English)).Distinct(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(2026, 8, 31, "2024/2025", "2025/2026", "2026/2027")]
    [InlineData(2026, 9, 1, "2025/2026", "2026/2027", "2027/2028")]
    public void The_school_years_are_those_around_the_day_of_the_installation(int year, int month, int day, string before, string current, string next)
    {
        var order = DocumentPacks.Find("education", new DateOnly(year, month, day))!.Types.Single(static t => t.Code == "education-order");

        Assert.Equal([before, current, next], order.Fields.Single(static f => f.Key == "school_year").Options);
    }

    [Fact]
    public void An_unknown_pack_is_not_found() => Assert.Null(DocumentPacks.Find("HR", Autumn));
}
