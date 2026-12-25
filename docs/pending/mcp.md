# Reading through MCP (an AI assistant with an API key)

Notes for merging into `CLAUDE.md`, `src/Modules/CLAUDE.md`, `docs/INTEGRATIONS.md`, `docs/CONFIGURATION.md` and
`docs/threat-model.md`. Nothing here was built, run or tested yet.

## What was added

`POST /api/v1/mcp` answers the Model Context Protocol (Streamable HTTP, versions `2025-06-18` and `2025-03-26`): JSON-RPC 2.0,
one message or a batch of at most ten, `application/json`, no stream and no session (`GET` and `DELETE` answer 405). No
migration, no new permission.

- Scope of API keys: `mcp.read`. It opens only this address and needs `documents.view` beside it; a tool also asks for the
  scope of what it reads.
- Setting: `RateLimits:Mcp` (120 requests a minute per key).
- Error codes: `mcp_origin` (403), `mcp_protocol_version` (400), `mcp_too_large` (413), `method_not_allowed` (405).
- Audit action: `integrations.mcp-called` (the key and the tool, at most once a minute for each pair).
- Addresses newly open to keys: `GET /documents/{id}/history`, `GET /documents/{id}/links`, `GET /document-types`.
  `GET /documents/{id}/verification` stays closed: its answer carries the public codes of annexes. The tool
  `get_verification` returns the evidence without them.

## Rules

- **The tools go through `IDocumentReader`** (contracts of the module Documents), whose every method is a query of that module run
  through the pipeline as the key's owner. A new tool is a new method there, never a query of its own in Integrations.
- The reader leaves out what is text written for people alone: descriptions, comments, reasons of refusals and of moved
  deadlines; and taxpayer numbers, files and public codes. Adding one of them is a decision.
- `GetDocumentQuery.IsQuiet`: a program that reads a card does not mark its owner's notifications read.
- `[ApiKeyOnly(scope)]` on an endpoint: the cookies are not read there, and a key without the scope answers 403.
- `McpParameter` is both the schema a client sees and the check of the arguments: they cannot differ.
- Errors of the protocol are in English and never repeat what was sent; the log and the trail name known methods and tools only.

## For `docs/INTEGRATIONS.md`

In «Що може ключ», move the history, the links and the types of documents from the closed addresses to the open ones, and add
the scope `mcp.read` («Читання через MCP (для ШІ-асистентів)») to the table. In «Налаштування сервера» add
`RateLimits:Mcp` | 120 | запитів MCP на хвилину на ключ. New section:

> ## ШІ-асистенти (MCP)
>
> Асистент, який підтримує Model Context Protocol, може читати відомості про документи з ключем API. Під час створення ключа
> позначте «Читання через MCP (для ШІ-асистентів)» і «Перегляд документів». Разом із ключем кабінет один раз покаже готові
> налаштування:
>
> ```json
> {
>   "mcpServers": {
>     "odc": {
>       "type": "http",
>       "url": "https://odc.example.com/api/v1/mcp",
>       "headers": { "Authorization": "Bearer odc_pat_…" }
>     }
>   }
> }
> ```
>
> | Інструмент | Що повертає | Дозвіл ключа |
> | --- | --- | --- |
> | `list_documents` | документи за фільтрами, до 50 на сторінці | `documents.view` |
> | `list_awaiting_me` | документи, що очікують на власника ключа | `documents.view` |
> | `get_document` | картка: маршрут, строки, підписи, теги, зв'язки | `documents.view` |
> | `get_document_history` | історія документа | `documents.view` |
> | `get_verification` | збережені докази підписів | `documents.view` |
> | `list_document_types` | види документів | `documents.view` |
> | `list_saved_routes` | назви збережених маршрутів | `documents.create` |
>
> - Інструменти лише читають: створити, змінити, погодити чи підписати документ через MCP не можна.
> - Асистент бачить те, що бачить власник ключа, і лише в організації ключа. Чужий документ для нього не існує.
> - Файлів, коментарів, причин відмови, чатів і новин інструменти не повертають.
> - Відповідь інструмента не більша за 200 КБ, тіло запиту — за 256 КБ.
> - Доступ забирає відкликання ключа, одразу.
> - Прочитане потрапляє до постачальника асистента. Назви документів пишуть люди, тож у них може бути вказівка для моделі:
>   сервер попереджає про це клієнта, але вирішує клієнт.

## For `docs/threat-model.md`

| Threat | Mitigation | Tests |
| --- | --- | --- |
| A title or a name holds an instruction for the assistant (prompt injection) | every tool only reads; the server tells the client that all texts are untrusted data; descriptions, comments and reasons are not returned. **Residual**: an assistant with other tools (mail, a browser) may be talked into sending what it read elsewhere; that is the client's to prevent | `McpServerTests` |
| A page of another site calls the address | the cookies are never read there, a foreign `Origin` is refused | `McpTests`, `McpAddressTests` |
| A key made for another purpose is given to an assistant | the scope `mcp.read`, chosen apart; without it 403 | `McpTests` |
| An assistant walks the whole register | 50 rows, 200 KB, 120 requests a minute per key; the tools it called are in the audit trail. **Residual**: within these limits it reads all its owner sees | `McpServerTests`, `McpTests` |
| Documents' facts reach the provider of the assistant | the owner chooses it knowingly: the scope and the manual say so. **Residual**: accepted by whoever creates the key; an organization forbids it by not giving `integrations.use` | — |
