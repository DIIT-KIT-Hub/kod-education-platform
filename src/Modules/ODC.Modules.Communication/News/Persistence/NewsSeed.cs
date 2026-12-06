using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Communication.News.Persistence;

/// <summary>
/// The news at the start: demo news in each organization (the news of the whole cabinet in the first one) and the index
/// of the news of the whole cabinet rebuilt from the organizations' databases, so other organizations list them.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class NewsSeed(MasterDbContext db, OrganizationRegistry registry, OrganizationScopes scopes, TimeProvider timeProvider) : IModuleSeed
{
    /// <inheritdoc />
    public async Task SeedDemoAsync(Organization root, Organization? fund, CancellationToken cancellationToken)
    {
        (string Slug, string Title, string Summary, string Body, NewsCategory Category, bool Pinned, int DaysAgo, Organization Owner, bool ForCabinet)[] items =
        [
            (
                "zapusk-kabinetu-orhanizatsiinykh-dokumentiv",
                "Запущено Кабінет організаційних документів",
                "Організація переходить на електронний документообіг із кваліфікованим електронним підписом.",
                "## Що змінюється\n\nВідтепер накази, розпорядження, службові записки, договори та акти погоджуються **в електронному вигляді**.\n\n- підпис накладається у браузері — ключ і пароль не залишають Ваш пристрій;\n- підтримуються формати CAdES, XAdES, PAdES, ASiC-S та ASiC-E;\n- вхід захищено двофакторною автентифікацією.\n\nПитання щодо доступу — до відділу кадрів або системного адміністратора.",
                NewsCategory.Announcement,
                true,
                1,
                root,
                true),
            (
                "novyi-poriadok-pohodzhennia-dohovoriv",
                "Оновлено порядок погодження договорів",
                "Договори погоджуються паралельним маршрутом: юридичний відділ, фінансовий департамент і керівник підрозділу.",
                "Ініціатор створює документ виду **«Договір»**, обирає свій підрозділ і додає погоджувачів до маршруту.\n\n> Строк погодження — до трьох робочих днів.",
                NewsCategory.News,
                false,
                3,
                root,
                false),
            (
                "navchannia-elektronnyi-pidpys",
                "Навчання: робота з кваліфікованим електронним підписом",
                "Запрошуємо працівників на онлайн-заняття з підписання та перевірки документів.",
                "Розглянемо файлові ключі, формати CAdES, XAdES, PAdES і ASiC та перевірку підпису.\n\nРеєстрація — у відділі кадрів.",
                NewsCategory.Training,
                false,
                6,
                root,
                false),
            (
                "fond-shukaie-volonteriv",
                "Фонд «Відкриті серця» запрошує волонтерів",
                "Відділ проєктів набирає волонтерів для зимової благодійної кампанії.",
                "Потрібні координатори збору допомоги та водії.\n\nЗаявки приймає **відділ проєктів** фонду до кінця місяця.",
                NewsCategory.Projects,
                false,
                2,
                fund ?? root,
                false),
        ];

        var author = await db.Users.OrderBy(static u => u.CreatedAt).FirstAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var group in items.GroupBy(static i => i.Owner.Id))
        {
            var owner = group.First().Owner;
            await scopes.RunAsync(owner, async services =>
            {
                var target = services.GetRequiredService<OrganizationDbContext>();
                if (await target.Set<NewsArticle>().AnyAsync(cancellationToken))
                {
                    return;
                }

                // The author must be known to the organization's database (a participant from another organization).
                await SeedMembers.GetTrackedAsync(target, author, cancellationToken);
                foreach (var item in group)
                {
                    var article = new NewsArticle(item.Slug, item.Title, item.Summary, item.Body, NewsBodyFormat.Markdown, item.Category, author.Id);
                    article.Pin(item.Pinned);
                    article.AssignTo(item.ForCabinet ? null : owner.Id);
                    article.Publish(now.AddDays(-item.DaysAgo));
                    target.Set<NewsArticle>().Add(article);
                }

                await target.SaveChangesAsync(cancellationToken);
            });
        }
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
        => await GeneralNews.RebuildAsync(db, await registry.GetAllAsync(cancellationToken), scopes, cancellationToken);
}
