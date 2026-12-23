# ADR 0007. Кінцеві точки у вертикальних слайсах

- **Стан:** прийнято, 2026-12-23; виконано 2026-12-23 ([архітектура](../ARCHITECTURE.md), розділ 6). Замінює
  [ADR 0006](0006-controllers.md); уточнює [ADR 0005](0005-folders-by-feature-and-kind.md) у частині теки `Endpoints/`.
- **Контекст.**
  - ADR 0006 зібрав адреси функцій у 27 контролерів MVC, щоб їх було видно в одному файлі. Ціна виявилася більшою за
    користь: сценарій знову лежав у двох місцях (запит і обробник — у слайсі, його адреса, дозвіл, ліміт і код HTTP — у
    спільному контролері), і зміна одного сценарію чіпала файл, який ділять двадцять інших.
  - Щоб MVC читав запити так, як треба API, платформа мала п'ять власних умовностей (`PlainNamesConvention`,
    `RequestMetadata`, `InvariantFormValues`, `ContractDescriptions`, `FormModelsConvention`), а ядро — атрибути
    `[BindNever]`.
  - Документація ASP.NET Core радить для нових проєктів саме мінімальні API; контролери — коли потрібне щось, що є лише в
    MVC (подання, OData, JsonPatch, власні модулі зв'язування). Нічого з цього кабінет не має.
- **Рішення.**
  - Кожна адреса — клас `<UseCase>Endpoint : IEndpoint` у теці свого сценарію, поруч із запитом і обробником:
    `internal sealed`, `Map` називає метод і решту адреси, дозвіл, ліміт частоти й розміру, а `HandleAsync` лише перекладає
    HTTP у команду чи запит і `Result` — у відповідь. Правил, констант і стану в ньому немає. Одна команда з двома
    адресами має два класи в тій самій теці.
  - Спільне для адрес функції — початок адреси, розділ (тег) і спільний дозвіл — і **явний перелік** її кінцевих точок
    лежать в одному файлі: `<Feature>/Endpoints/<Name>Endpoints.cs` (`MapChats`). Так зникає недолік, через який з'явився
    ADR 0006: усі адреси функції видно в одному місці, а подробиці кожної — у її сценарії.
  - Модуль відображає свої групи сам: `IModule.MapEndpoints`. Пошуку кінцевих точок через рефлексію немає; забутий клас
    знаходить тест.
  - Захист за замовчуванням задає одна група платформи (`ApiEndpoints.MapModules`): лише для тих, хто увійшов, токен від
    CSRF, відмова для U+0000 (`NulCharacters`), анотації контракту (`RequestContracts`). Анонімна адреса каже
    `.AllowAnonymous()` і стоїть у списку `EndpointSecurityTests`.
  - Для клієнта нічого не змінилося: адреси, дозволи, ліміти, теги й типи відповідей ті самі (178 пар «метод, адреса»).
    Два місця, де мінімальні API поводяться інакше, вирівнює платформа: тіло іншого типу отримує 415 `unsupported_media_type`,
    а не 404, і завелике — код `bad_request` (`RequestBodies`); число, що не є значенням переліку, — 400 `bad_request`
    (`RequestContracts`).
- **Наслідки.**
  - Щоб змінити сценарій, відкривають одну теку. Щоб знайти адресу, шукають її розділ у `docs/API.md` →
    `<Name>Endpoints.cs` → клас сценарію (кожен починається з `/// <c>GET /api/v1/…</c>`).
  - Умовності MVC й посилання ядра на MVC прибрано; `AddControllers` хост не викликає.
  - Правила тримають тести: `FolderLayoutTests` (`IEndpoint` у сценарії, `…Endpoints` у `Endpoints`),
    `ModuleArchitectureTests` (`internal sealed`, обробник лише за інтерфейсом), `EndpointConventionsTests` (кожен клас
    відображено рівно один раз, без стану, з розділом), `EndpointSecurityTests`, `RequestBindingTests`.
- **Чому так.**
  - Microsoft: [вибір між мінімальними API й контролерами](https://learn.microsoft.com/aspnet/core/fundamentals/apis),
    [групи маршрутів і методи розширення для них](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/route-handlers),
    [фільтри](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/min-api-filters).
  - Jimmy Bogard, [«Vertical Slice Architecture»](https://www.jimmybogard.com/vertical-slice-architecture/): якнайменше
    зв'язків між слайсами, якнайбільше — всередині слайса.
  - Milan Jovanović, [«Structuring Vertical Slices»](https://www.milanjovanovic.tech/blog/vertical-slice-architecture-structuring-vertical-slices):
    кінцева точка — частина слайса.
- **Альтернативи.** Лишити контролери — сценарій лишався б розділеним. Реєструвати кінцеві точки рефлексією — перелік адрес
  функції зник би з коду, а порядок і повнота стали б неявними. Бібліотека (FastEndpoints, Carter) — ще одна залежність
  заради десяти рядків `IEndpoint` і `MapEndpoint`.
