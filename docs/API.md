# REST API КОД

Правила REST API та всі адреси сервера. Як побудовано обробку запитів — [ARCHITECTURE.md](ARCHITECTURE.md).

Базовий шлях `/api/v1`, JSON, enum як рядки, помилки у форматі RFC 9457 (`application/problem+json`). Автентифікація — JWT у cookie, які видає вхід (запит із простроченим access-токеном отримує нову пару автоматично; без входу — `401`). Для змінюючих запитів потрібен заголовок `X-CSRF-TOKEN`. У Development документація доступна на `/scalar` (OpenAPI — `/openapi/v1.json`).

Запит до іншої організації — з префіксом її коду: `/o/{code}/api/v1/…` (наприклад, `/o/fund/api/v1/documents`); без префікса — перша організація користувача. Ідентифікатор з іншої організації відповідає `404`.

Таблицю нижче генерує тест `ApiReferenceTests` з кінцевих точок застосунку, тож вона не розходиться з кодом; після зміни API перепишіть її: `ODC_UPDATE_DOCS=1 dotnet test tests/ODC.ArchitectureTests -c Lead --no-build -- --filter-class ODC.ArchitectureTests.Api.ApiReferenceTests`. Позначка «без входу» — метод доступний і без входу.

<!-- api-table:start -->

## Вхід і сеанс

| Адреса | Методи |
| --- | --- |
| `/auth/context` | `GET` (без входу) |
| `/auth/language` | `POST` (без входу), `PUT` |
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
| `/auth/sso/saml/acs` | `POST` (без входу) |
| `/auth/sso/saml/metadata` | `GET` (без входу) |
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
| `/sign-in-providers/directory-check` | `POST` |
| `/sign-in-providers/saml-metadata` | `POST` |
| `/sign-in-providers/{id}` | `PUT`, `DELETE` |

## Головна

| Адреса | Методи |
| --- | --- |
| `/dashboard` | `GET` |

## Документи

| Адреса | Методи |
| --- | --- |
| `/document-exports` | `POST` |
| `/document-imports` | `POST` |
| `/documents` | `GET`, `POST` |
| `/documents/author-units` | `GET` |
| `/documents/filter-people` | `GET` |
| `/documents/filter-units` | `GET` |
| `/documents/overview` | `GET` |
| `/documents/readings` | `POST` |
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
| `/documents/{id}/annulment` | `POST` |
| `/documents/{id}/approval` | `POST` |
| `/documents/{id}/approval-refusal` | `POST` |
| `/documents/{id}/capture` | `GET` |
| `/documents/{id}/checks` | `GET` |
| `/documents/{id}/comments` | `GET`, `POST` |
| `/documents/{id}/comments/{commentId}` | `PUT`, `DELETE` |
| `/documents/{id}/composition` | `POST` |
| `/documents/{id}/deadline` | `PUT` |
| `/documents/{id}/deal-rooms` | `GET` |
| `/documents/{id}/edit` | `GET` |
| `/documents/{id}/external-invitations/{invitationId}` | `DELETE` |
| `/documents/{id}/external-invitations/{invitationId}/letters` | `POST` |
| `/documents/{id}/file` | `GET` |
| `/documents/{id}/history` | `GET` |
| `/documents/{id}/import` | `GET` |
| `/documents/{id}/import/checks` | `POST` |
| `/documents/{id}/import/file` | `GET` |
| `/documents/{id}/links` | `GET`, `POST` |
| `/documents/{id}/links/{linkId}` | `DELETE` |
| `/documents/{id}/protocol.pdf` | `GET`, `POST` |
| `/documents/{id}/registration` | `GET`, `POST`, `PUT` |
| `/documents/{id}/rejections` | `POST` |
| `/documents/{id}/restore` | `POST` |
| `/documents/{id}/sheet.pdf` | `GET`, `POST` |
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

## Готові набори видів документів

| Адреса | Методи |
| --- | --- |
| `/document-packs` | `GET` |
| `/document-packs/{id}` | `GET` |
| `/document-packs/{id}/installation` | `POST` |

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

## Бланки

| Адреса | Методи |
| --- | --- |
| `/letterheads` | `GET`, `POST` |
| `/letterheads/preview` | `POST` |
| `/letterheads/{id}` | `PUT`, `DELETE` |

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
| `/counterparties/exports` | `POST` |
| `/counterparties/import/template` | `GET` |
| `/counterparties/options` | `GET` |
| `/counterparties/{id}` | `GET`, `PUT`, `DELETE` |
| `/counterparties/{id}/documents` | `GET` |
| `/counterparties/{id}/status` | `PUT` |

## Договори

| Адреса | Методи |
| --- | --- |
| `/contracts` | `GET` |
| `/contracts/exports` | `POST` |
| `/contracts/people` | `GET` |
| `/contracts/totals` | `GET` |
| `/contracts/units` | `GET` |
| `/documents/{id}/contract` | `GET`, `PUT` |
| `/documents/{id}/contract/completion` | `POST` |
| `/documents/{id}/contract/disagreement-note` | `PUT` |
| `/documents/{id}/contract/termination` | `POST` |

## Печатка організації

| Адреса | Методи |
| --- | --- |
| `/documents/seal-uses` | `GET` |
| `/documents/seal-uses/exports` | `POST` |
| `/documents/seal-uses/people` | `GET` |

## Ознайомлення з документами

| Адреса | Методи |
| --- | --- |
| `/acquaintance-recipients` | `GET` |
| `/documents/{id}/acquaintance` | `GET`, `POST` |
| `/documents/{id}/acquaintance/recipient-counts` | `POST` |
| `/documents/{id}/acquaintance/rounds` | `POST` |
| `/documents/{id}/acquaintance/rounds/{roundId}` | `GET` |
| `/documents/{id}/acquaintance/rounds/{roundId}/closure` | `POST` |
| `/documents/{id}/acquaintance/rounds/{roundId}/entries` | `GET` |
| `/documents/{id}/acquaintance/rounds/{roundId}/entries/{entryId}/signature` | `GET` |
| `/documents/{id}/acquaintance/rounds/{roundId}/exports` | `POST` |
| `/documents/{id}/acquaintance/rounds/{roundId}/recipients` | `POST` |
| `/documents/{id}/acquaintance/rounds/{roundId}/reminders` | `POST` |
| `/documents/{id}/acquaintance/rounds/{roundId}/sheet.pdf` | `GET`, `POST` |
| `/documents/{id}/acquaintance/signature` | `POST` |
| `/documents/{id}/acquaintance/statement` | `POST` |

## Доручення

| Адреса | Методи |
| --- | --- |
| `/documents/{id}/resolutions` | `GET`, `POST` |
| `/resolutions` | `GET` |
| `/resolutions/control` | `GET` |
| `/resolutions/control/removals` | `GET` |
| `/resolutions/due-day` | `GET` |
| `/resolutions/exports` | `POST` |
| `/resolutions/people` | `GET` |
| `/resolutions/{id}/assignees` | `PUT` |
| `/resolutions/{id}/cancellation` | `POST` |
| `/resolutions/{id}/control` | `PUT` |
| `/resolutions/{id}/delegations` | `POST` |
| `/resolutions/{id}/due` | `PUT` |
| `/resolutions/{id}/reports` | `POST` |
| `/resolutions/{id}/reports/{userId}/acceptance` | `POST` |
| `/resolutions/{id}/reports/{userId}/return` | `POST` |
| `/resolutions/{id}/signature` | `POST` |
| `/resolutions/{id}/signatures/{signatureId}` | `GET` |
| `/resolutions/{id}/signatures/{signatureId}/file` | `GET` |
| `/resolutions/{id}/statement` | `POST` |

## Журнали реєстрації

| Адреса | Методи |
| --- | --- |
| `/registration-journals` | `GET`, `POST` |
| `/registration-journals/awaiting` | `GET` |
| `/registration-journals/units` | `GET` |
| `/registration-journals/{id}` | `PUT`, `DELETE` |
| `/registration-journals/{id}/entries` | `GET` |
| `/registration-journals/{id}/exports` | `POST` |

## Вхідні документи

| Адреса | Методи |
| --- | --- |
| `/incoming-documents` | `POST` |
| `/incoming-documents/duplicate-checks` | `POST` |
| `/incoming-documents/options` | `GET` |
| `/incoming-documents/readings` | `POST` |

## Справи та номенклатура

| Адреса | Методи |
| --- | --- |
| `/case-files` | `GET`, `POST` |
| `/case-files/roll-over` | `POST` |
| `/case-files/units` | `GET` |
| `/case-files/years` | `GET` |
| `/case-files/{id}` | `GET`, `PUT` |
| `/case-files/{id}/archive` | `POST` |
| `/case-files/{id}/closure` | `POST` |
| `/case-files/{id}/evidence` | `GET` |
| `/case-files/{id}/evidence/verification` | `POST` |
| `/case-files/{id}/holds` | `POST` |
| `/case-files/{id}/inventory` | `GET` |
| `/case-files/{id}/transfer` | `POST` |
| `/destruction-acts` | `GET`, `POST` |
| `/destruction-acts/{id}` | `GET` |
| `/destruction-acts/{id}/approvals` | `POST` |
| `/destruction-acts/{id}/cancellation` | `POST` |
| `/destruction-acts/{id}/execution` | `POST` |
| `/destruction-acts/{id}/refusal` | `POST` |
| `/document-integrity` | `GET` |
| `/document-integrity/{id}/acknowledgement` | `POST` |
| `/documents/{id}/case-file` | `GET`, `PUT` |
| `/documents/{id}/legal-holds` | `POST` |
| `/documents/{id}/long-term-copies` | `GET` |
| `/documents/{id}/signatures/{signatureId}/long-term-copy` | `GET` |
| `/legal-holds/{id}` | `DELETE` |

## Звернення громадян

| Адреса | Методи |
| --- | --- |
| `/appeal-topics` | `GET`, `POST` |
| `/appeal-topics/{id}` | `PUT`, `DELETE` |
| `/appeals` | `POST` |
| `/appeals/deadline` | `GET` |
| `/appeals/duplicate-searches` | `POST` |
| `/appeals/options` | `GET` |
| `/appeals/people` | `GET` |
| `/appeals/report` | `GET` |
| `/appeals/report-exports` | `POST` |
| `/appeals/searches` | `POST` |
| `/appeals/{id}` | `GET` |
| `/appeals/{id}/answer` | `PUT`, `DELETE` |
| `/appeals/{id}/assignment` | `PUT` |
| `/appeals/{id}/closing` | `POST` |
| `/appeals/{id}/erasure` | `POST` |
| `/appeals/{id}/extension` | `POST` |
| `/appeals/{id}/files` | `POST` |
| `/appeals/{id}/files/{documentId}` | `DELETE` |
| `/appeals/{id}/redirection` | `POST` |
| `/appeals/{id}/reopening` | `POST` |
| `/appeals/{id}/return` | `POST` |
| `/appeals/{id}/return-plan` | `PUT` |
| `/appeals/{id}/set-aside` | `POST` |
| `/appeals/{id}/shortening` | `POST` |
| `/non-working-days` | `GET`, `POST` |
| `/non-working-days/{id}` | `PUT`, `DELETE` |

## Угоди

| Адреса | Методи |
| --- | --- |
| `/deal-room-exports` | `POST` |
| `/deal-rooms` | `GET`, `POST` |
| `/deal-rooms/everywhere` | `GET` |
| `/deal-rooms/units` | `GET` |
| `/deal-rooms/{id}` | `GET`, `PUT` |
| `/deal-rooms/{id}/document-candidates` | `GET` |
| `/deal-rooms/{id}/documents` | `GET`, `POST` |
| `/deal-rooms/{id}/documents/{documentId}` | `PUT`, `DELETE` |
| `/deal-rooms/{id}/member-candidates` | `GET` |
| `/deal-rooms/{id}/members` | `GET`, `POST` |
| `/deal-rooms/{id}/members/{userId}` | `PUT`, `DELETE` |
| `/deal-rooms/{id}/offers` | `GET`, `POST` |
| `/deal-rooms/{id}/offers/{offerId}/acceptance` | `POST` |
| `/deal-rooms/{id}/offers/{offerId}/file` | `GET` |
| `/deal-rooms/{id}/offers/{offerId}/refusal` | `POST` |
| `/deal-rooms/{id}/state` | `PUT` |
| `/deal-rooms/{id}/timeline` | `GET` |

## Підписання запрошеною особою

| Адреса | Методи |
| --- | --- |
| `/external-signing/challenge` | `POST` |
| `/external-signing/code` | `POST` (без входу) |
| `/external-signing/document` | `GET` |
| `/external-signing/document/file` | `GET` |
| `/external-signing/document/refusal` | `POST` |
| `/external-signing/document/signatures` | `POST` |
| `/external-signing/document/signed-file` | `GET` |
| `/external-signing/document/signing-session` | `POST`, `DELETE` |
| `/external-signing/eusign/certificates` | `GET` |
| `/external-signing/eusign/providers` | `GET` |
| `/external-signing/eusign/proxy` | `GET`, `POST` |
| `/external-signing/identification` | `POST` |
| `/external-signing/info` | `GET` (без входу) |
| `/external-signing/session` | `GET` (без входу), `DELETE` (без входу) |

## Підпис

| Адреса | Методи |
| --- | --- |
| `/eusign/certificates` | `GET` |
| `/eusign/providers` | `GET` |
| `/eusign/proxy` | `GET`, `POST` |
| `/public-signing/eusign/certificates` | `GET` (без входу) |
| `/public-signing/eusign/providers` | `GET` (без входу) |
| `/public-signing/eusign/proxy` | `GET` (без входу), `POST` (без входу) |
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

## Обслуговування

| Адреса | Методи |
| --- | --- |
| `/maintenance` | `GET` (без входу) |
| `/maintenance/bypass` | `PUT`, `DELETE` |
| `/maintenance/limits` | `GET` |
| `/maintenance/windows` | `GET`, `POST` |
| `/maintenance/windows/{id}` | `PUT` |
| `/maintenance/windows/{id}/end` | `POST` |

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
| `/user-imports/roles` | `GET` |
| `/user-imports/template` | `GET` |

## Експорт користувачів

| Адреса | Методи |
| --- | --- |
| `/user-exports` | `POST` |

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
| `/audit-entries/{trail}/{id}` | `GET` |

## Ключі доступу до API

| Адреса | Методи |
| --- | --- |
| `/integrations/api-keys` | `GET`, `POST` |
| `/integrations/api-keys/all` | `GET` |
| `/integrations/api-keys/all/{id}` | `DELETE` |
| `/integrations/api-keys/options` | `GET` |
| `/integrations/api-keys/{id}` | `DELETE` |

## Файли та імпорт

| Адреса | Методи |
| --- | --- |
| `/imports/{kind}` | `POST` |
| `/jobs` | `GET` |
| `/jobs/seen` | `POST` |
| `/jobs/unseen` | `GET` |
| `/jobs/{id}` | `GET`, `DELETE` |
| `/jobs/{id}/confirmation` | `POST` |
| `/jobs/{id}/file` | `GET` |
| `/jobs/{id}/problems.xlsx` | `GET` |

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

## З'єднання SCIM

| Адреса | Методи |
| --- | --- |
| `/integrations/scim-connections` | `GET`, `POST` |
| `/integrations/scim-connections/options` | `GET` |
| `/integrations/scim-connections/{id}` | `DELETE` |
| `/integrations/scim-connections/{id}/token` | `POST` |

## Протокол SCIM 2.0

| Адреса | Методи |
| --- | --- |
| `/scim/v2/ResourceTypes` | `GET` |
| `/scim/v2/ResourceTypes/{name}` | `GET` |
| `/scim/v2/Schemas` | `GET` |
| `/scim/v2/Schemas/{name}` | `GET` |
| `/scim/v2/ServiceProviderConfig` | `GET` |
| `/scim/v2/Users` | `GET`, `POST` |
| `/scim/v2/Users/{id}` | `GET`, `PUT`, `PATCH`, `DELETE` |

<!-- api-table:end -->

Поза таблицею:

- `/api/v1/live` — SignalR-хаб: повідомлення чатів (`ChatMessageAdded`, `ChatMessageChanged`, `ChatChanged`, `ChatRemoved`, `ChatRead`, `ChatTyping`) і сповіщення (`NotificationReceived`, `NotificationsChanged`); змінюється все лише через REST, з хаба — тільки `Typing`.
- `/media/{id}`, `/media/{id}/thumb` — зображення (AVIF) для тих, хто увійшов: фото й зображення опублікованих новин кешуються на рік, а зображення ще не опублікованої новини бачать лише той, хто його завантажив, і ті, хто пише новини, і доступ перевіряється за кожного показу.
- `POST /csp-reports` — сюди браузер сам повідомляє про порушення Content-Security-Policy (без входу й токена, до 64 КБ; `application/csp-report` або список Reporting API `application/reports+json`); клієнтам API ця адреса не потрібна.
- `/health/live`, `/health/ready` — стан застосунку для балансувальника й моніторингу (без входу, лише слово стану; `/health/ready` обчислюється раз на 5 с).
