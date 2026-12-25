# REST API КОД

Правила REST API та всі адреси сервера. Як побудовано обробку запитів — [ARCHITECTURE.md](ARCHITECTURE.md).

Базовий шлях `/api/v1`, JSON, enum як рядки, помилки у форматі RFC 9457 (`application/problem+json`). Автентифікація — JWT у cookie, які видає вхід (запит із простроченим access-токеном отримує нову пару автоматично; без входу — `401`). Для змінюючих запитів потрібен заголовок `X-CSRF-TOKEN`. У Development документація доступна на `/scalar` (OpenAPI — `/openapi/v1.json`).

Запит до іншої організації — з префіксом її коду: `/o/{code}/api/v1/…` (наприклад, `/o/fund/api/v1/documents`); без префікса — перша організація користувача. Ідентифікатор з іншої організації відповідає `404`.

Таблицю нижче генерує тест `ApiReferenceTests` з кінцевих точок застосунку, тож вона не розходиться з кодом; після зміни API перепишіть її: `ODC_UPDATE_DOCS=1 dotnet test tests/ODC.ArchitectureTests -c Lead --no-build -- --filter-class ODC.ArchitectureTests.Api.ApiReferenceTests`. Позначка «без входу» — метод доступний і без входу.

<!-- api-table:start -->

## Вхід і сесія

| Адреса | Методи |
| --- | --- |
| `/auth/context` | `GET` (без входу) |
| `/auth/language` | `PUT` (без входу) |
| `/auth/login` | `POST` (без входу) |
| `/auth/login/authenticator` | `GET` (без входу), `POST` (без входу) |
| `/auth/login/authenticator/email-code` | `POST` (без входу) |
| `/auth/login/authenticator/email-code/confirmation` | `POST` (без входу) |
| `/auth/login/passkey` | `POST` (без входу) |
| `/auth/login/passkey/options` | `POST` (без входу) |
| `/auth/login/pending` | `GET` (без входу) |
| `/auth/login/recovery` | `POST` (без входу) |
| `/auth/login/two-factor` | `POST` (без входу) |
| `/auth/logout` | `POST` (без входу) |
| `/auth/password` | `POST` |
| `/auth/session` | `GET` |
| `/auth/session/activity` | `PUT` |
| `/auth/session/binding` | `POST` |
| `/auth/session/renewal` | `POST` (без входу) |
| `/auth/sso/callback` | `GET` (без входу) |
| `/auth/sso/providers` | `GET` (без входу) |
| `/auth/sso/{id}/start` | `POST` (без входу) |
| `/auth/step-up` | `POST` |
| `/auth/step-up/passkey` | `POST` |
| `/auth/step-up/passkey/options` | `POST` |

## Активація облікового запису

| Адреса | Методи |
| --- | --- |
| `/auth/activation` | `GET` (без входу), `POST` (без входу), `DELETE` (без входу) |
| `/auth/activation/code` | `POST` (без входу) |
| `/auth/activation/password` | `POST` (без входу) |

## Постачальники входу

| Адреса | Методи |
| --- | --- |
| `/sign-in-providers` | `GET`, `POST` |
| `/sign-in-providers/{id}` | `PUT`, `DELETE` |

## Головна

| Адреса | Методи |
| --- | --- |
| `/dashboard` | `GET` |

## Документи

| Адреса | Методи |
| --- | --- |
| `/document-exports` | `POST` |
| `/documents` | `GET`, `POST` |
| `/documents/author-units` | `GET` |
| `/documents/filter-people` | `GET` |
| `/documents/filter-units` | `GET` |
| `/documents/overview` | `GET` |
| `/documents/search-index` | `GET` |
| `/documents/search-index/rebuild` | `POST` |
| `/documents/signers` | `GET` |
| `/documents/tags` | `GET` |
| `/documents/{id}` | `GET`, `PUT`, `DELETE` |
| `/documents/{id}/acknowledgement` | `POST` |
| `/documents/{id}/annexes` | `GET`, `POST` |
| `/documents/{id}/annexes/order` | `PUT` |
| `/documents/{id}/annexes/{annexId}` | `PUT`, `DELETE` |
| `/documents/{id}/annulled-signatures/{signatureId}/document` | `GET` |
| `/documents/{id}/annulled-signatures/{signatureId}/file` | `GET` |
| `/documents/{id}/approval` | `POST` |
| `/documents/{id}/approval-refusal` | `POST` |
| `/documents/{id}/comments` | `GET`, `POST` |
| `/documents/{id}/comments/{commentId}` | `PUT`, `DELETE` |
| `/documents/{id}/composition` | `POST` |
| `/documents/{id}/deadline` | `PUT` |
| `/documents/{id}/edit` | `GET` |
| `/documents/{id}/file` | `GET` |
| `/documents/{id}/history` | `GET` |
| `/documents/{id}/links` | `GET`, `POST` |
| `/documents/{id}/links/{linkId}` | `DELETE` |
| `/documents/{id}/rejections` | `POST` |
| `/documents/{id}/restore` | `POST` |
| `/documents/{id}/signatures` | `GET`, `POST` |
| `/documents/{id}/signatures/{signatureId}/file` | `GET` |
| `/documents/{id}/signing-session` | `POST`, `DELETE` |
| `/documents/{id}/status` | `PUT` |
| `/documents/{id}/verification` | `GET` |
| `/documents/{id}/verification-code` | `GET`, `POST`, `DELETE` |
| `/documents/{id}/verification-code/qr` | `GET` |
| `/documents/{id}/views` | `GET`, `POST` |
| `/verification/{code}` | `GET` (без входу) |

## Види документів

| Адреса | Методи |
| --- | --- |
| `/document-types` | `GET`, `POST` |
| `/document-types/all` | `GET` |
| `/document-types/{id}` | `PUT`, `DELETE` |

## Збережені маршрути

| Адреса | Методи |
| --- | --- |
| `/saved-routes` | `GET`, `POST` |
| `/saved-routes/{id}` | `PUT`, `DELETE` |

## Шаблони документів

| Адреса | Методи |
| --- | --- |
| `/document-templates` | `GET`, `POST` |
| `/document-templates/all` | `GET` |
| `/document-templates/fields` | `GET` |
| `/document-templates/{id}` | `PUT`, `DELETE` |
| `/document-templates/{id}/file` | `GET` |

## Групи підписантів

| Адреса | Методи |
| --- | --- |
| `/route-addressees` | `GET` |
| `/signer-groups` | `GET`, `POST` |
| `/signer-groups/people` | `GET` |
| `/signer-groups/{id}` | `PUT`, `DELETE` |

## Відсутності та заміщення

| Адреса | Методи |
| --- | --- |
| `/members/{memberId}/absences` | `GET`, `POST` |
| `/members/{memberId}/absences/substitutes` | `GET` |
| `/members/{memberId}/absences/{id}` | `DELETE` |

## Передавання документів

| Адреса | Методи |
| --- | --- |
| `/document-reassignments` | `POST` |
| `/document-reassignments/people` | `GET` |
| `/document-reassignments/preview` | `GET` |

## Контрагенти

| Адреса | Методи |
| --- | --- |
| `/counterparties` | `GET`, `POST` |
| `/counterparties/contacts` | `GET` |
| `/counterparties/export` | `GET` |
| `/counterparties/import` | `POST` |
| `/counterparties/import/template` | `GET` |
| `/counterparties/options` | `GET` |
| `/counterparties/{id}` | `GET`, `PUT`, `DELETE` |
| `/counterparties/{id}/documents` | `GET` |
| `/counterparties/{id}/status` | `PUT` |

## Підпис

| Адреса | Методи |
| --- | --- |
| `/eusign/certificates` | `GET` |
| `/eusign/providers` | `GET` |
| `/eusign/proxy` | `GET`, `POST` |
| `/signing/files` | `GET`, `POST` |
| `/signing/files/limits` | `GET` |
| `/signing/files/{id}` | `DELETE` |
| `/signing/files/{id}/originals/{originalId}` | `GET` |
| `/signing/files/{id}/signature` | `GET` |
| `/signing/tax-number-evidence/{userId}` | `GET` |
| `/signing/tax-number-evidence/{userId}/{id}/signature` | `GET` |
| `/signing/tax-number/challenge` | `POST` |
| `/signing/tax-number/confirmation` | `POST` |

## Новини

| Адреса | Методи |
| --- | --- |
| `/news` | `GET`, `POST` |
| `/news-categories` | `GET` |
| `/news/{id}` | `GET`, `PUT`, `DELETE` |
| `/news/{id}/cover` | `PUT` |
| `/news/{id}/views` | `POST` |
| `/news/{slug}` | `GET` |

## Обговорення новин

| Адреса | Методи |
| --- | --- |
| `/news/{articleId}/comments` | `POST` |
| `/news/{articleId}/comments/{commentId}` | `PUT`, `DELETE` |
| `/news/{articleId}/comments/{commentId}/reactions/{kind}` | `POST` |
| `/news/{articleId}/comments/{commentId}/replies` | `GET` |
| `/news/{articleId}/discussion` | `GET` |
| `/news/{articleId}/reactions/{kind}` | `POST` |

## Зображення

| Адреса | Методи |
| --- | --- |
| `/media` | `POST` |

## Чати

| Адреса | Методи |
| --- | --- |
| `/chats` | `GET`, `POST` |
| `/chats/direct` | `POST` |
| `/chats/people` | `GET` |
| `/chats/{id}` | `GET`, `DELETE` |
| `/chats/{id}/attachments/{attachmentId}` | `GET` |
| `/chats/{id}/attachments/{attachmentId}/thumb` | `GET` |
| `/chats/{id}/clear` | `POST` |
| `/chats/{id}/forward` | `POST` |
| `/chats/{id}/members` | `POST` |
| `/chats/{id}/members/{userId}` | `DELETE` |
| `/chats/{id}/messages` | `GET`, `POST` |
| `/chats/{id}/messages/{messageId}` | `PUT`, `DELETE` |
| `/chats/{id}/messages/{messageId}/hide` | `POST` |
| `/chats/{id}/messages/{messageId}/reactions/{kind}` | `POST` |
| `/chats/{id}/read` | `PUT` |
| `/chats/{id}/title` | `PUT` |

## Звернення

| Адреса | Методи |
| --- | --- |
| `/tickets` | `GET`, `POST` |
| `/tickets/handlers` | `GET` |
| `/tickets/mine` | `GET` |
| `/tickets/{id}` | `GET` |
| `/tickets/{id}/assignee` | `PUT` |
| `/tickets/{id}/attachments/{attachmentId}` | `GET` |
| `/tickets/{id}/attachments/{attachmentId}/thumb` | `GET` |
| `/tickets/{id}/classification` | `PUT` |
| `/tickets/{id}/messages` | `GET`, `POST` |
| `/tickets/{id}/status` | `PUT` |

## Сповіщення

| Адреса | Методи |
| --- | --- |
| `/notifications` | `GET` |
| `/notifications/push` | `GET`, `POST` |
| `/notifications/push/removals` | `POST` |
| `/notifications/push/test` | `POST` |
| `/notifications/push/{id}` | `DELETE` |
| `/notifications/read` | `PUT`, `DELETE` |
| `/notifications/settings` | `GET`, `PUT` |
| `/notifications/telegram` | `GET` |
| `/notifications/telegram/link` | `POST`, `DELETE` |
| `/notifications/unread-count` | `GET` |
| `/notifications/unsubscribe` | `GET` (без входу), `POST` (без входу) |
| `/notifications/{id}` | `GET`, `DELETE` |
| `/notifications/{id}/read` | `PUT` |

## Структура

| Адреса | Методи |
| --- | --- |
| `/organization-units` | `GET`, `POST` |
| `/organization-units/list` | `GET` |
| `/organization-units/options` | `GET` |
| `/organization-units/{id}` | `GET`, `PUT` |
| `/organization-units/{id}/staff` | `GET` |

## Типи підрозділів

| Адреса | Методи |
| --- | --- |
| `/unit-types` | `GET`, `POST` |
| `/unit-types/{id}` | `GET`, `PUT`, `DELETE` |

## Організації

| Адреса | Методи |
| --- | --- |
| `/organizations` | `GET` |
| `/organizations/{code}` | `GET` |
| `/organizations/{id}` | `DELETE` |
| `/organizations/{id}/cancel-deletion` | `POST` |
| `/organizations/{id}/resume` | `POST` |
| `/organizations/{id}/rotate-passwords` | `POST` |
| `/organizations/{id}/suspend` | `POST` |

## Резервні копії

| Адреса | Методи |
| --- | --- |
| `/backups` | `GET`, `POST` |
| `/backups/status` | `GET` |

## Користувачі

| Адреса | Методи |
| --- | --- |
| `/users` | `GET`, `POST` |
| `/users/roles` | `GET` |
| `/users/searches` | `POST` |
| `/users/units` | `GET` |
| `/users/{id}` | `GET`, `PUT` |
| `/users/{id}/authenticator` | `DELETE` |
| `/users/{id}/invitations` | `POST` |
| `/users/{id}/lockout` | `DELETE` |
| `/users/{id}/password-resets` | `POST` |
| `/users/{id}/sessions` | `DELETE` |
| `/users/{id}/sign-in-links` | `GET` |
| `/users/{id}/sign-in-links/{provider}` | `DELETE` |
| `/users/{id}/status` | `PUT` |

## Імпорт користувачів

| Адреса | Методи |
| --- | --- |
| `/user-imports` | `POST` |
| `/user-imports/roles` | `GET` |
| `/user-imports/template` | `GET` |

## Експорт користувачів

| Адреса | Методи |
| --- | --- |
| `/user-exports` | `GET`, `POST` |

## Ролі

| Адреса | Методи |
| --- | --- |
| `/roles` | `GET`, `POST` |
| `/roles/{id}` | `GET`, `PUT`, `DELETE` |

## Дозволи

| Адреса | Методи |
| --- | --- |
| `/permissions` | `GET` |
| `/permissions/system-roles` | `GET` |

## Профіль

| Адреса | Методи |
| --- | --- |
| `/profile` | `GET`, `PATCH` |
| `/profile/authenticator` | `POST`, `PUT` |
| `/profile/colors` | `PUT` |
| `/profile/email/code` | `POST` |
| `/profile/email/confirmation` | `POST` |
| `/profile/passkeys` | `GET`, `POST` |
| `/profile/passkeys/options` | `POST` |
| `/profile/passkeys/{id}` | `DELETE` |
| `/profile/photo` | `PUT` |
| `/profile/recovery-codes` | `POST` |
| `/profile/sessions` | `GET` |
| `/profile/sessions/{id}` | `DELETE` |
| `/profile/sign-in-links` | `GET` |
| `/profile/sign-in-links/{provider}` | `DELETE` |
| `/profile/sign-out-everywhere` | `POST` |
| `/profile/tax-number` | `PUT` |

## Журнал аудиту

| Адреса | Методи |
| --- | --- |
| `/audit-entries` | `GET` |

## Ключі доступу до API

| Адреса | Методи |
| --- | --- |
| `/integrations/api-keys` | `GET`, `POST` |
| `/integrations/api-keys/all` | `GET` |
| `/integrations/api-keys/all/{id}` | `DELETE` |
| `/integrations/api-keys/options` | `GET` |
| `/integrations/api-keys/{id}` | `DELETE` |

## Вебхуки

| Адреса | Методи |
| --- | --- |
| `/integrations/webhooks` | `GET`, `POST` |
| `/integrations/webhooks/{id}` | `PUT`, `DELETE` |
| `/integrations/webhooks/{id}/deliveries` | `GET` |
| `/integrations/webhooks/{id}/deliveries/{deliveryId}/retry` | `POST` |
| `/integrations/webhooks/{id}/secret` | `POST` |
| `/integrations/webhooks/{id}/test` | `POST` |

## Сервер MCP

| Адреса | Методи |
| --- | --- |
| `/mcp` | `GET`, `POST`, `DELETE` |

<!-- api-table:end -->

Поза таблицею:

- `/api/v1/live` — SignalR-хаб: повідомлення чатів (`ChatMessageAdded`, `ChatMessageChanged`, `ChatChanged`, `ChatRemoved`, `ChatRead`, `ChatTyping`) і сповіщення (`NotificationReceived`, `NotificationsChanged`); змінюється все лише через REST, з хаба — тільки `Typing`.
- `/media/{id}`, `/media/{id}/thumb` — зображення (AVIF) для тих, хто увійшов: фото й зображення опублікованих новин кешуються на рік, а зображення ще не опублікованої новини бачать лише той, хто його завантажив, і ті, хто пише новини, і доступ перевіряється за кожного показу.
- `POST /csp-reports` — сюди браузер сам повідомляє про порушення Content-Security-Policy (без входу й токена, до 64 КБ; `application/csp-report` або список Reporting API `application/reports+json`); клієнтам API ця адреса не потрібна.
- `/health/live`, `/health/ready` — стан застосунку для балансувальника й моніторингу (без входу, лише слово стану; `/health/ready` обчислюється раз на 5 с).
