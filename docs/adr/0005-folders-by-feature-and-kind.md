# ADR 0005. Теки: функція, сценарій, вид

- **Стан:** прийнято, 2026-12-06; виконано 2026-12-06 ([архітектура](../ARCHITECTURE.md), розділ 6).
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
  - Платформа й ядро вже розкладені за технічними областями (`Infrastructure/Tenancy`, `Shared/Access`, …), тож там лише
    `ClientAddress` переїхав до `Security/`. Основні типи ядра (`Entity`, `Result`, `Error`, `Guard`, …) лишилися в
    корені `ODC.SharedKernel`, як у шаблоні Milan Jovanović, бо ними користується кожен файл.
  - Правила тримає `FolderLayoutTests`:
    - простір імен кожного файлу сервера дорівнює назві збірки й тек;
    - у корені модуля немає зайвих файлів;
    - у функції немає вільних файлів, а в теках виду немає вкладених тек;
    - контракти розкладено за видом;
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
