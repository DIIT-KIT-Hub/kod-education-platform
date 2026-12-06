using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Organization;
using ODC.SharedKernel.Domain;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// An update an aggregate refuses changes nothing: every value is checked before any is set (a code that passed must
/// not stay when the name after it fails).
/// </summary>
public sealed class RefusedUpdateTests
{
    [Fact]
    public void A_unit_keeps_its_code_when_the_new_name_is_refused()
    {
        var unit = new OrganizationUnit("HR", "Кадри", Guid.CreateVersion7(), null);

        Assert.Throws<DomainException>(() => unit.Update("FIN", " ", null, unit.TypeId, 1));

        Assert.Equal(("HR", "Кадри"), (unit.Code, unit.Name));
    }

    [Fact]
    public void A_unit_type_keeps_its_code_when_the_new_name_is_refused()
    {
        var type = new UnitType("DEPT", "Відділ", isOrganization: false);

        Assert.Throws<DomainException>(() => type.Update("SECTOR", " ", null, null, isOrganization: true, 1));

        Assert.Equal(("DEPT", "Відділ", false), (type.Code, type.Name, type.IsOrganization));
    }

    [Fact]
    public void A_role_keeps_its_name_when_the_new_description_is_refused()
    {
        var role = new Role("CLERK", "Діловод", null, isSystem: false);

        Assert.Throws<DomainException>(() => role.Update("Секретар", new string('а', Role.DescriptionMaxLength + 1), isLeadership: true));

        Assert.Equal(("Діловод", Role.NormalizeName("Діловод"), false), (role.Name, role.NormalizedName, role.IsLeadership));
    }

    [Fact]
    public void An_article_keeps_its_title_when_the_new_text_is_refused()
    {
        var article = new NewsArticle("first", "Перша", "Анонс", "<p>Текст</p>", NewsBodyFormat.Html, NewsCategory.News, Guid.CreateVersion7());

        Assert.Throws<DomainException>(() => article.Update("Друга", "Інший анонс", " ", NewsCategory.News, isPinned: true, allowComments: false));

        Assert.Equal(("Перша", "Анонс", false), (article.Title, article.Summary, article.IsPinned));
    }
}
