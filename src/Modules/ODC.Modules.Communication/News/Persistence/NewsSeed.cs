using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Modules;

namespace ODC.Modules.Communication.News.Persistence;

/// <summary>
/// The demo news: announcements of the cabinet itself, seeded once into the master database.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class NewsSeed(MasterDbContext db, TimeProvider timeProvider) : IModuleSeed
{
    /// <summary>
    /// The demo articles.
    /// </summary>
    private static readonly (string Slug, string Title, string Summary, string Body, NewsCategory Category, bool Pinned, int DaysAgo)[] Items =
    [
        (
            "zapusk-kabinetu-orhanizatsiinykh-dokumentiv",
            "Запущено Кабінет організаційних документів",
            "Документи організацій погоджуються і підписуються онлайн кваліфікованим електронним підписом.",
            "## Що вже працює\n\nНакази, розпорядження, службові записки, договори та акти погоджуються **в електронному вигляді**.\n\n- підпис накладається у браузері — ключ і пароль не залишають Ваш пристрій;\n- підтримуються формати CAdES, XAdES, PAdES, ASiC-S та ASiC-E;\n- вхід захищено двофакторною автентифікацією.\n\nПитання щодо роботи кабінету надсилайте через розділ **«Звернення»**.",
            NewsCategory.Announcement,
            true,
            6),
        (
            "yak-pidpysaty-dokument",
            "Як підписати документ: коротка інструкція",
            "Чотири кроки від сповіщення до підписаного документа.",
            "1. Відкрийте документ зі сповіщення або з розділу **«Документи»**.\n2. Перегляньте файл просто в кабінеті та натисніть **«Підписати»**.\n3. Оберіть файл особистого ключа і введіть пароль — вони не залишають Ваш браузер.\n4. Перевірте дані сертифіката та підтвердьте підписання.\n\n> Перед першим підписанням підтвердьте свій РНОКПП: кабінет запропонує це сам.",
            NewsCategory.Training,
            false,
            4),
        (
            "zberezheni-marshruty-pidpysannia",
            "Нове: збережені маршрути підписання",
            "Маршрут, яким Ви користуєтеся часто, тепер можна зберегти й обрати в новому документі.",
            "Збережіть підписантів, їхній порядок і параметри підпису під власною назвою — наступного разу досить обрати маршрут зі списку.\n\nОрганізація може мати й **базові маршрути**: їх бачать усі, хто створює в ній документи.",
            NewsCategory.News,
            false,
            2),
        (
            "planovi-tekhnichni-roboty",
            "Планові технічні роботи в неділю",
            "У неділю з 02:00 до 04:00 кабінет може бути недоступним.",
            "Ми оновлюємо сервер кабінету. Під час робіт вхід і підписання документів можуть бути тимчасово недоступними.\n\nЗбережіть чернетки заздалегідь. Документи та підписи залишаться без змін.",
            NewsCategory.Announcement,
            false,
            1),
    ];

    /// <inheritdoc />
    public async Task SeedDemoAsync(CancellationToken cancellationToken)
    {
        if (await db.NewsArticles.AnyAsync(cancellationToken))
        {
            return;
        }

        var author = await db.Users.OrderBy(static u => u.CreatedAt).Select(static u => u.Id).FirstAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var item in Items)
        {
            var article = new NewsArticle(item.Slug, item.Title, item.Summary, item.Body, NewsBodyFormat.Markdown, item.Category, author);
            article.Pin(item.Pinned);
            article.Publish(now.AddDays(-item.DaysAgo));
            db.NewsArticles.Add(article);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
