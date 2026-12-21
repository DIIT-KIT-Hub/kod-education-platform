using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Communication.UnitTests.News;

/// <summary>
/// The rules of an article without a database.
/// </summary>
public sealed class NewsArticleDomainTests
{
    [Fact]
    public void An_article_keeps_its_title_when_the_new_text_is_refused()
    {
        var article = new NewsArticle("first", "Перша", "Анонс", "<p>Текст</p>", NewsBodyFormat.Html, NewsCategory.Feature, Guid.CreateVersion7());

        Assert.Throws<DomainException>(() => article.Update("Друга", "Інший анонс", " ", NewsCategory.Feature, isPinned: true, allowComments: false));

        Assert.Equal(("Перша", "Анонс", false), (article.Title, article.Summary, article.IsPinned));
    }
}
