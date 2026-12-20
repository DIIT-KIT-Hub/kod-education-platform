# ADR 0005. Теки: функція, сценарій, вид

- **Стан:** прийнято, 2026-12-06; виконано 2026-12-06 ([архітектура](../ARCHITECTURE.md), розділ 6). Теку `Endpoints/` замінила `Controllers/`: [ADR 0006](0006-controllers.md).
- **Контекст.**
  - Сценарії вже лежали в `Commands/<UseCase>/` і `Queries/<UseCase>/` (ADR 0003), але решта файлів модуля мала
    різні місця:
    - у корені функції лежали сервіси, сутність активації та її конфігурація, параметри, обробники подій, кінцеві
      точки поза слайсами;
    - у корені модуля лежали реалізації контрактів (`DocumentFacts`, `CommunicationFacts`) і цілі функції
      (Documents, Notifications, Organizations) поруч із підфункціями;
    - контракти були пласкими;
    - DTO одного сценарію лежали в спільній `Dtos/` функції.
  - Простори імен ішли за теками, тож безлад у теках був і безладом у `using`.
- **Рішення.**
  - Корінь модуля містить лише `<Module>Module.cs`, теки функцій і `PublicApi/`: реалізації інтерфейсів
    контрактів, які викликають інші модулі (`DocumentFacts`, `CommunicationFacts`, `TicketFactsReader`).
  - Головна функція модуля має власну теку, як підфункції: `Documents/Documents`, `Notifications/Notifications`,
    `Organizations/Organizations`. Так само зроблено в modular-monolith-with-ddd Kamil Grzybek (`Meetings/Meetings`).
  - Тека функції містить лише такі теки:
    - `Commands/<UseCase>/`, `Queries/<UseCase>/`: сценарій разом із типами, які потрібні лише йому. Запити й відповіді
      одного сценарію лежать у його теці (`GetDocument/DocumentDetailsDto.cs`).
    - `Dtos/`: типи, спільні для кількох сценаріїв чи сервісу (зокрема переліки-фільтри й вхідні моделі сервісу).
    - `Domain/`: сутності, їхні значення й доменні події.
    - `Persistence/`: конфігурації EF Core, множини контекстів (`*Data`), засів.
    - `Services/`: логіка кількох обробників, інтерфейси й фонові служби.
    - `EventHandlers/`: реакції на події (`IDomainEventHandler<T>`; колишня `Reactions/`, `TicketMail`,
      `ChatOffboarding`).
    - `Endpoints/`: кінцеві точки поза слайсами та спільні групи маршрутів (`AuthApi`, `ActivationApi`,
      `NotificationsApi`, `MediaEndpoints`, ретранслятор підпису, список довірених).
    - `Options/`: параметри конфігурації.
    - Підфункції з тим самим устроєм.
  - Слайс без обробника (`GetAuthContext`, `ListNewsOrganizations`) — така сама тека з `<UseCase>Endpoint`.
  - Проєкт контрактів групує типи за видом: `Dtos/` (разом із переліками й константами контракту), `Events/`,
    `Queries/`, `Services/` (інтерфейси фактів).
  - Ядро, платформа й хост розкладені за технічними областями, а не за функціями. Правило для них: тека містить або
    файли, або теки, але не те й інше (крім `Program.cs` і `DependencyInjection.cs` шару). Тому:
    - ядро: `Domain/` (`Entity`, `Guard`, …), `Results/` (`Result`, `Error`, …), `Events/`, `Dtos/` (колишня
      `Models/` разом із `PermissionDto`);
    - платформа: `Infrastructure/Tenancy` (36 файлів) поділено на `Routing/`, `Authorization/`, `Registry/`,
      `Databases/`, `Lifecycle/`, `Members/`, `Across/`; `Identity` — на `SignIn/`, `Accounts/`, `Passwords/`,
      `TwoFactor/` (поруч із `Tokens/` і `Authentication/`); `Persistence` — на `Contexts/` і `Interceptors/` (поруч
      із `Configurations/` і `Seeding/`); `Shared/Kernel` став `Shared/Errors`; `ClientAddress` переїхав до
      `Security/`;
    - хост: `Logging/`, `Spa/`, `Migrations/Master|Organization` (замість `Infrastructure/Persistence/Migrations`).
  - Клієнт (React) розкладено за [bulletproof-react](https://github.com/alan2207/bulletproof-react):
    - функція містить лише теки одного виду: `api/` (`<feature>Api.ts`), `components/`, `pages/`, `hooks/`, `lib/`,
      `testing/` і для довідки `content/`, `images/`;
    - `app/` поділено на `router/` (маршрути й охоронці), `layout/`, `pages/`, `providers/`;
    - тест лежить поруч із тим, що перевіряє;
    - тека містить код або теки з кодом, не те й інше;
    - це перевіряє `src/test/architecture.test.ts`.
  - Тестові проєкти повторюють теки того, що перевіряють, і тримаються тих самих двох правил:
    - простір імен дорівнює назві збірки й тек;
    - тека містить файли або теки, не те й інше, а в корені проєкту коду немає (`TestCulture` лежить у `Support/`
      модульних тестів і в `Hosting/` інтеграційних, `DocumentWorld` і `DocumentTestBase` — у `Support/`);
    - `Platform/` модульних тестів поділено, як саму платформу: `Messaging/`, `Endpoints/`, `Security/`, `Shared/`,
      `Infrastructure/<область>/` (`Auditing`, `Email`, `Files`, `Identity`, `Media`, `Outbox`, `Tenancy`, `Text`).
  - 2026-12-20 модульні тести поділено на проєкти за проєктами сервера (`ODC.Platform.UnitTests`, `ODC.Web.UnitTests`,
    `tests/Modules/ODC.Modules.<Модуль>.UnitTests`, правила всього сервера — `ODC.ArchitectureTests`, спільне —
    `ODC.Testing`); теки всередині й обидва правила лишилися ті самі (`tests/CLAUDE.md`).
  - Правила тримає `FolderLayoutTests`:
    - простір імен кожного файлу сервера дорівнює назві збірки й тек;
    - у корені модуля немає зайвих файлів;
    - у функції немає вільних файлів, а в теках виду немає вкладених тек;
    - контракти розкладено за видом;
    - тека ядра, платформи чи хоста містить файли або теки, не те й інше;
    - те саме для тестових проєктів (і простір імен за теками);
    - сутність лежить у `Domain`, конфігурація — у `Persistence`, реакція — в `EventHandlers`, `IEndpoint` — у сценарії,
      `…Options` — в `Options`, `…Dto` — у `Dtos` чи сценарії.
  - Переміщення зроблено інструментом на Roslyn:
    - він переносить файли (`git mv`), міняє простори імен;
    - додає `using` кожному файлу, що бачив переміщений тип, і прибирає ті, що стали зайвими;
    - DTO одного сценарію знайдено за посиланнями (`SymbolFinder`).
- **Чому так.**
  - Milan Jovanović ([«Vertical Slice Architecture Folder Structure»](https://milanjovanovic.tech/blog/vertical-slice-project-structure-dotnet),
    [«Feature Folders»](https://milanjovanovic.tech/blog/feature-folders-dotnet)): теки за функціями, слайс тримає
    свої запит і відповідь, спільне лежить у теці функції, сутності — у `Domain`, EF — окремо, простори імен ідуть за
    теками.
  - Anton Martyniuk ([«Modular Monolith with Vertical Slice Architecture»](https://antondevtips.com/blog/building-a-modular-monolith-with-vertical-slice-architecture-in-dotnet)): модуль відкриває інше через публічний API, а
    реалізацію тримає в окремій теці.
  - Однакові назви тек дають змогу знайти файл за видом без пошуку і перевірити розкладку тестом.
- **Наслідки.**
  - Більше `using`. Простори імен `….Documents.Documents.*` і `….Notifications.Notifications.*` довші, але однакові для
    всіх модулів.
  - Повні назви сутностей у знімках міграцій змінено разом із ними; моделі не змінилися (таблиці ті самі).
  - Ключ обробника у `inbox_messages` — повна назва типу: повідомлення, яке ще не доставили, після оновлення
    вважатиметься не обробленим новими назвами реакцій і буде доставлене їм ще раз. Обробники й так мусять витримувати
    повторну доставку.
