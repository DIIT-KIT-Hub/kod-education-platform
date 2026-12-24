# Кабінет у контейнері

Тут описано образ кабінету, пробний запуск на одній машині й роботу в контейнері на сервері. Налаштування, ключі, облікові
записи бази й правила експлуатації ті самі, що й без контейнера: [DEPLOYMENT.md](DEPLOYMENT.md),
[CONFIGURATION.md](CONFIGURATION.md), [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md). Файли лежать у
`deploy/container`.

> **Стан.** Образ і обидва файли compose написано, але ще жодного разу не зібрано й не запущено. Перелік
> неперевіреного — [наприкінці](#що-ще-не-перевірено). До першої перевірки не переносьте в контейнер робочий кабінет.

| Файл | Для чого |
| --- | --- |
| `Dockerfile` | образ: сервер, клієнт, модулі ІІТ, `pg_dump` 19; обліковий запис `1654`, файлова система лише для читання |
| `compose.yaml` | **проба**: PostgreSQL 19, кабінет і nginx на одній машині |
| `compose.production.yaml` | **сервер**: лише кабінет; база й nginx — окремо |
| `trial-setup.sh`, `db-accounts.sh`, `proxy-start.sh` | паролі й сертифікати проби, облікові записи бази, запуск nginx |

## Проба за п'ять кроків

Потрібні Docker Engine з Compose 2.24 або новішим (чи Docker Desktop), процесор x86-64, вільні порти 80 і 443 та
інтернет: образ завантажує пакети, а кабінет — список довіри. Команди виконуйте в теці `deploy/container`.

1. **Назвіть сайт.** Додайте у файл hosts (`/etc/hosts`, у Windows — `C:\Windows\System32\drivers\etc\hosts`) рядок:

   ```text
   127.0.0.1 cabinet.example.org
   ```

   `localhost` не підійде: поза Development кабінет приймає лише https і справжнє ім'я.

2. **Зберіть образ.**

   ```bash
   docker compose build
   ```

3. **Створіть паролі й сертифікати** (один раз).

   ```bash
   docker compose run --rm setup
   ```

   Усе лягає в теку `trial`, якої git не бачить. Щоб браузер довіряв сайтові, додайте `trial/proxy/ca.pem` до довірених
   центрів сертифікації. Цей центр може підписати лише ім'я вашої проби, а його ключ знищено одразу після підпису.
   Без цього браузер попереджатиме про сертифікат, а ключі доступу (passkeys) не працюватимуть.

4. **Запустіть.**

   ```bash
   docker compose up --detach --wait
   ```

   Перший запуск триває довше: PostgreSQL створює бази, кабінет виконує міграції. Перебіг показує
   `docker compose logs --follow odc`.

5. **Активуйте першого адміністратора.** Відкрийте `https://cabinet.example.org/account/activate` і введіть
   `admin@example.org`. Проба нікому не надсилає пошти: листи записуються файлами `.eml`. Заберіть їх:

   ```bash
   docker compose cp odc:/var/lib/odc/mail ./mail
   ```

   Відкрийте найновіший файл (назва починається з дати й часу UTC) поштовою програмою. Лист зветься «Код активації
   облікового запису КОД»; шість цифр діють 10 хвилин. Далі задайте пароль, під'єднайте застосунок-автентифікатор і
   додайте фото. Після проби видаліть теку `mail`: у ній коди й адреси.

**Інші значення** задайте у файлі `.env` поруч із `compose.yaml`, до третього кроку:

| Змінна | Типово | Що це |
| --- | --- | --- |
| `ODC_HOST` | `cabinet.example.org` | ім'я сайту, малими літерами, без порту |
| `ODC_ADMIN_EMAIL` | `admin@example.org` | перший адміністратор; діє лише на порожню базу |
| `ODC_BIND` | `127.0.0.1` | адреса, на якій слухає проба; інша відкриває її мережі |
| `ODC_NETWORK` | `172.30.87` | перші три числа підмережі, якщо типову зайнято |

Щоб змінити `ODC_HOST` або поновити сертифікат сайту (він діє 397 днів), видаліть `trial/proxy`, повторіть третій крок і
виконайте `docker compose up --detach --force-recreate`. У Linux файли теки `trial` належать обліковим записам контейнерів,
тож для видалення потрібен `sudo`.

**Зупинити**: `docker compose down`; дані лишаються в томах. **Видалити все без вороття**: `docker compose down --volumes`,
потім видаліть теку `trial`. Окремо одне без другого не видаляйте: нові паролі не відкриють старої бази, а новий
сертифікат — старих даних.

**Не запустилося.** Причину називає `docker compose logs odc`. Код завершення 2 означає, що кабінет відмовився від
налаштувань; після п'яти спроб контейнер лишається зупиненим. У SELinux (Fedora, RHEL) контейнери можуть не прочитати теку:
`chcon -Rt container_file_t deploy/container deploy/nginx`.

## Чим проба відрізняється від робочого кабінету

Жодної перевірки кабінету в пробі не вимкнено: він працює в середовищі Production, з https, перевіркою імен, шифруванням
ключів сертифікатом і окремими ролями бази. Відмінності такі, і всі — лише в `compose.yaml`:

| | Проба | Робочий кабінет |
| --- | --- | --- |
| Пошта | файли в теці (`Email:PickupDirectory`) | ваш SMTP-сервер |
| База | поруч, без мережі, через сокет у спільному томі | окремий сервер, TLS із `SSL Mode=VerifyFull` |
| Сертифікат сайту | власний центр проби | загальновизнаний центр |
| Образ | зібрано на цій машині | з перевіреного архіву випуску |
| Ключ токенів | кабінет створює сам, зберігає зашифрованим | ваш PEM-файл (`Authentication:Jwt:SigningKeyPath`) |
| Копії | том на тій самій машині | окремий диск або мережеве сховище |

Проба не призначена для справжніх документів.

## Робота на сервері

`compose.production.yaml` запускає лише кабінет. Це окремий файл, а не доповнення до проби. База — на своєму сервері; nginx —
на хості з `deploy/nginx/odc.conf` без змін (кабінет слухає `127.0.0.1:5000`).

1. **Образ.** На сервері працює лише архів випуску. Завантажте й **перевірте** його, як описано в
   [DEPLOYMENT.md](DEPLOYMENT.md) («Публікація»), розпакуйте й покладіть в образ — початковий код тоді не збирається. Команду виконуйте з кореня репозиторію на тому самому тезі:

   ```bash
   docker build -f deploy/container/Dockerfile --build-context publish=<тека розпакованого архіву> -t <реєстр>/odc:<версія> .
   ```

   Запишіть образ у власний закритий реєстр і вказуйте його разом із дайджестом (`…@sha256:…`). `ODC_IMAGE` і `ODC_HOST`
   задайте у файлі `.env` поруч із `compose.production.yaml`.

2. **Теки.** Обліковий запис в образі має UID 1654. Кабінет відмовляється працювати з чужими теками, тому власник саме він:

   ```bash
   sudo install -d -o 1654 -g 1654 -m 700 /var/lib/odc /var/log/odc /var/backups/odc /etc/odc/credentials
   ```

   Копії тримайте на іншому диску або сховищі: `ODC_BACKUPS` — тека на хості. Обліковому записові бази вона має бути
   недоступна: там якорі ланцюжка журналу аудиту.

3. **Секрети.** По одному значенню у файлі, назва файла — назва налаштування: `ConnectionStrings__Database`,
   `ConnectionStrings__Administration`, `DataProtection__CertificatePassword`, `Email__Password` у `/etc/odc/credentials`.
   Поруч, у `/etc/odc`: `dataprotection.pfx`, `jwt-signing-key.pem`, `postgres-ca.pem`. Усі належать UID 1654, права `0400`.
   Рядок з'єднання:

   ```text
   Host=db.example.org;Database=odc;Username=odc;Password=…;SSL Mode=VerifyFull;Root Certificate=/etc/odc/postgres-ca.pem;Channel Binding=Require
   ```

   На відміну від облікових даних systemd, секрети compose лежать на диску **незашифрованими**. Шифруйте диск або беріть
   секрети зі сховища вашої платформи.

4. **Решта налаштувань** — в `/etc/odc/appsettings.Production.json` (зразок у DEPLOYMENT.md), який UID 1654 може
   прочитати. Шляхів `Storage:PrivateRoot`, `Organizations:BackupRoot`, `Logs:FilePath`, `Signing:*` у ньому не задавайте:
   їх визначає образ, а змінна середовища сильніша за файл. Щоб зберігати дані деінде, змініть монтування.

5. **Запуск.**

   ```bash
   docker compose -f compose.production.yaml run --rm odc migrate
   docker compose -f compose.production.yaml up --detach --wait
   ```

**Що врахувати:**

- **Обмеження.** Файлова система лише для читання, без жодних повноважень Linux, пам'ять — `ODC_MEMORY` (4 ГБ). Це
  стосується й команд оператора. Великі завантаження чекають у `/tmp` — у пам'яті, до 1 ГБ.
- **Мережевий екран.** Правила Docker обходять ufw, тож порт кабінету публікуйте лише на `127.0.0.1`. Правило вихідних
  з'єднань із DEPLOYMENT.md, що впізнає службу за обліковим записом (`skuid`), на контейнер не діє: обмежуйте підмережу
  `ODC_NETWORK` у ланцюжку `DOCKER-USER`.
- **Перезапуск.** Docker не вміє спинитися на коді 2, тож кабінет із хибними налаштуваннями запускатиметься знову й
  знову. Стежте за станом контейнера.
- **Перевірка стану.** Docker питає `/health/live`. Готовність (`/health/ready`) має читати ваш моніторинг.
- **Кілька серверів** потребують того самого, що й без контейнерів: `Organizations:Servers`, спільні теки, спільний
  ключ токенів.

## Оновлення

Міграції виконує запуск нової версії, і повернутися після них до попередньої можна лише з копій. Тому спершу копії:

```bash
docker compose -f compose.production.yaml run --rm odc backup --all
docker compose -f compose.production.yaml run --rm odc backup platform
docker compose -f compose.production.yaml stop odc
# новий образ із дайджестом у .env (ODC_IMAGE)
docker compose -f compose.production.yaml run --rm odc migrate
docker compose -f compose.production.yaml up --detach --wait
```

Не йдіть далі, якщо команда завершилася не з кодом 0. Пробу оновлюють так само: копії, `docker compose build`,
`docker compose up --detach --wait`. Перехід на нову основну версію PostgreSQL сам не відбувається (`pg_upgrade`).

Базові образи закріплено дайджестами: виправлення безпеки ОС, .NET, nginx і PostgreSQL потрапляють у контейнер лише з новим
дайджестом і новою збіркою.

## Копії й відновлення

Усе після назви служби — команда оператора. Далі — для сервера; для проби приберіть `-f compose.production.yaml`.

```bash
docker compose -f compose.production.yaml run --rm odc backup --all          # усі організації
docker compose -f compose.production.yaml run --rm odc backup platform       # майстер-база й файли платформи
docker compose -f compose.production.yaml run --rm odc audit-verify --all    # цілість журналів
```

Копії з'являються в `/var/backups/odc`: `<код>-<РРРРММДД>-<ггххсс>` і `platform-<РРРРММДД>-<ггххсс>`. Запускайте обидві за
розкладом хоста (cron чи таймер systemd) і зберігайте поза сервером. Сертифікат Data Protection з паролем тримайте
**окремо** від копій: без нього їх не відкрити. Копія тому Docker чи голий `pg_dump` цих копій не замінюють.

Відновлення організації (спершу призупиніть її в адмініструванні):

```bash
docker compose -f compose.production.yaml run --rm odc restore FUND /var/backups/odc/fund-20261222-030000
```

Відновлення платформи приймає лише порожню або відсутню майстер-базу:

```bash
docker compose -f compose.production.yaml stop odc
docker compose -f compose.production.yaml run --rm odc restore platform /var/backups/odc/platform-20261222-030500
docker compose -f compose.production.yaml run --rm odc restore FUND /var/backups/odc/fund-20261222-030000 --without-trail
docker compose -f compose.production.yaml up --detach --wait
```

Порядок і наслідки — в [ORGANIZATION-DATABASES.md](ORGANIZATION-DATABASES.md). Шлях до копії — той, що **в контейнері**.

Забрати копії проби з тому: `docker compose cp odc:/var/backups/odc ./backups`. Збережіть поруч, але окремо, і теку
`trial/odc`, та не додавайте їх до git.

## Що ще не перевірено

Нічого з описаного ще не збирали й не запускали. Під час першої перевірки зверніть увагу на таке:

- образ збирається; `libvips` (фото) і бібліотека ІІТ (підписи ДСТУ) завантажуються в ньому, `/health/ready` це підтверджує;
- `--build-context publish=…` справді замінює збірку початкового коду;
- кабінет працює з файловою системою лише для читання і читає секрети з `/run/secrets`;
- база доступна через сокет у спільному томі, `pg_dump` і `pg_restore` теж ходять ним;
- nginx із обмеженими повноваженнями стартує й знаходить кабінет після його перестворення;
- адреса клієнта: Docker Desktop і деякі налаштування Docker показують замість неї адресу шлюзу, і тоді обмеження частоти
  рахують усіх як одного;
- власники файлів на Docker Desktop, SELinux, rootless Docker і Podman;
- на сервері: з'єднання хостового nginx приходить із адреси шлюзу підмережі; копія й відновлення проходять у межах пам'яті.
