# Package `logs`: the logs of the split cabinet in OpenSearch

Source for `docs/OBSERVABILITY.md`, `docs/CONFIGURATION.md`, `docs/DEPLOYMENT.md`, the future `docs/STACK.md` and the
pitfalls of `CLAUDE.md`. **Nothing here was built or run**: the files were written from the documentation and the sources
of Fluent Bit 5.2.2 and OpenSearch 3.10.

## The way of an event

`web`, `worker` and `processing` write JSON files, each into its own volume → Fluent Bit reads them read-only, maps and
masks → OpenSearch over TLS as `odc_ingest` → Dashboards on `127.0.0.1:5601`. The cabinet has neither a network path to
OpenSearch nor its password, and does not notice when it is down: **the file is the buffer**. `proxy`, `rabbitmq`,
`valkey` and `clamd` have no such files: Docker's `fluentd` log driver sends their consoles to the same agent.

| Index | Holds | Kept |
| --- | --- | --- |
| `odc-logs-app-YYYY.MM.DD` | web, worker, processing | 31 days (like `Logs:RetainedDays`) |
| `odc-logs-infra-YYYY.MM.DD` | proxy (access log), rabbitmq, valkey, clamd | 14 days |

Fields: `@timestamp`, `service`, `level`, `message`, `message_template`, `exception`, `trace_id`, `span_id`, the request's
line (`RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`, `Handler`, `ErrorCode`, `DbCommands`, `DbMilliseconds`,
`Route`, `Organization`, `UserId`, `ClientIp`), and everything else in `properties` (`flat_object`: searched as
`properties.SourceContext`, always compared as text). `service` is the folder the file came from, not what the event says.

## Finding a request

1. Tunnel to the server (`ssh -L 5601:127.0.0.1:5601 …`), open `http://127.0.0.1:5601`, sign in as `odc_reader`
   (`state/secrets/OpenSearch__ReaderPassword`).
2. Once: Dashboards Management → Index patterns → `odc-logs-*`, time field `@timestamp`.
3. Discover: `trace_id : "4bf92f3577b34da6a3ce929d0e0e4736"` — the code a person sees after an error («Код запиту для
   підтримки»), the `traceId` of any problem answer, the identifier of an audit entry. Web and worker events of one change
   share it. Widen the time range first: the default is the last 15 minutes.

Other searches: `level : "Error" and service : "worker"`, `StatusCode >= 500`, `ErrorCode : "database_busy"`.
`docker compose logs` and the files themselves stay the way when OpenSearch is down.

**One process without the stack** (systemd, `deploy/container`) keeps the table: `Logs:DatabaseTable` stays `logs` and
the search is the SQL of `docs/OBSERVABILITY.md`.

## What never goes there

| What | Why | What stops it |
| --- | --- | --- |
| The audit trail | its worth is the chain, the trigger and the anchors; a copy proves nothing and tells who did what | nothing exports it |
| PostgreSQL's logs | statements with data, `ALTER ROLE … PASSWORD` | `db` keeps Docker's own driver; its tag would be dropped |
| nginx's error log | whole request lines with parameters | `odc.lua` drops the error stream of `proxy` |
| Codes of printed copies | a secret of the paper | `SecretPaths`, `$odc_logged_uri` of nginx, then the mask of `odc.lua` |
| E-mail addresses | the cabinet's rule | the rule, then the mask of `odc.lua` in every text field |

The masks are a second line: a new log statement must still hold no text typed by a person. An address without a dot in
its domain (`rabbit@rabbitmq`) or with a quoted mailbox is not masked. `ClientIp`, `UserId` and user agents **are** there and
are personal data: only named people get `odc_reader`'s password, and Dashboards is never published.

## What to watch

The cabinet's readiness knows nothing of this path (`LogSinkHealth` watches the file, not OpenSearch).

- `http://fluent-bit:2020/api/v1/health` (network `logs` only): `ok` or `error`. **It does not show an OpenSearch that is
  down**, since retries are unlimited and none is a failure.
- `/api/v2/metrics/prometheus`: growing `fluentbit_output_retries_total`, a still `fluentbit_output_proc_records_total`;
  `fluentbit_output_dropped_records_total` above zero is an event refused for good.
- `/api/v1/storage`: chunks in memory and on disk. Twelve in memory pause the reading of the files; it goes on by itself.
- In Discover: the newest `@timestamp` of every `service` should be minutes old.

An event is lost only when OpenSearch or Fluent Bit is down longer than the files live (31 days), or, for the other
containers, when their backlog passes 256 MB. `drop_unrecoverable_records` is on: a document OpenSearch refuses by itself
(a 4xx per item but 408, 409, 429) is dropped and counted, else one bad event would be sent for ever. **This includes a
403 per item**: after a change of the role `odc_ingest` look at the dropped records. A 401 or 403 of the whole request is
retried.

## Settings (for `docs/CONFIGURATION.md`)

- `Logs:FileFormat=Json`: CLEF with the template (`@mt`) **and** the rendered text (`@m`, at most 16 384 characters).
- Every event carries `Service`: `all`, `web` or `worker` by `Hosting:Role`.
- `Logs:DatabaseTable=""`: no table, no connection to its database, and the connection budget of the start leaves it out.

## For the package `stack`

Images: `fluent/fluent-bit:5.2.2`, `opensearchproject/opensearch:3.10.1`, `opensearchproject/opensearch-dashboards:3.10.0`
(there was no 3.10.1 of Dashboards on Docker Hub on 2026-12-26).

**Certificates** beside those of the contract: `tls/opensearch-admin.crt|.key`, client authentication, subject exactly
`CN=opensearch-admin`. The node's subject is exactly `CN=opensearch`, SAN `opensearch`, server **and** client
authentication. Both keys PKCS#8 (`openssl genpkey` writes it, `openssl ecparam` does not).

**Secrets** (`state/secrets/`, `openssl rand -hex 32` each; bcrypt reads 72 bytes at most):
`OpenSearch__IngestPassword`, `OpenSearch__ReaderPassword`, `OpenSearch__DashboardsPassword`,
`OpenSearch__DashboardsCookiePassword`. No hashes are to be made: `init.sh` has `securityadmin -rev` hash them, so
`state/opensearch/` is not needed. There is deliberately no administrator with a password.

| Container | User | Mounts (`:ro` unless said) | Environment, command |
| --- | --- | --- | --- |
| `fluent-bit` | 1654:1654 | `fluent-bit/` → `/fluent-bit/etc/odc`; the three log volumes → `/var/log/odc/{web,worker,processing}`; `ca.crt` → `/run/tls/ca.crt`; the ingest secret → `/run/secrets/`; a volume of 1654 → `/var/lib/fluent-bit` (writable) | `/fluent-bit/bin/fluent-bit --config=/fluent-bit/etc/odc/fluent-bit.yaml` |
| `opensearch` | 1000:1000 | `opensearch/opensearch.yml` → `/usr/share/opensearch/config/opensearch.yml`; `ca.crt`, `node.crt`, `node.key` → `…/config/tls/`; a volume → `…/data` (writable) | `DISABLE_INSTALL_DEMO_CONFIG=true`, `DISABLE_PERFORMANCE_ANALYZER_AGENT_CLI=true`, `OPENSEARCH_JAVA_OPTS=-Xms512m -Xmx512m` |
| `opensearch-init` (new, runs once) | 1000:1000 | `opensearch/` → `/odc`; `ca.crt`, `admin.crt`, `admin.key` → `/run/tls/`; the three account secrets | the image of OpenSearch, entrypoint `sh /odc/init.sh`, tmpfs `/tmp` |
| `dashboards` | 1000:1000 | `dashboards/opensearch_dashboards.yml` → `/usr/share/opensearch-dashboards/config/`; `dashboards/start.sh` → `/odc/start.sh`; `ca.crt` → `/run/tls/ca.crt`; its two secrets | entrypoint `bash /odc/start.sh` |

- Health of `opensearch`: `curl --cacert … https://opensearch:9200/_plugins/_security/health?mode=lenient`. Without
  `mode=lenient` it waits for the accounts, which wait for it. `opensearch-init` needs `service_healthy`; `fluent-bit` and
  `dashboards` need `opensearch-init` with `service_completed_successfully`.
- `fluent-bit` has no shell, so no health check of its own.
- `opensearch` writes `config/opensearch.keystore` at its first start when the image brings none; `read_only: true` may
  stop it. # verify:
- `web`, `worker`, `processing`: `Logs__FileFormat=Json`, `Logs__FilePath=/var/log/odc/<service>/odc-.log`,
  `Logs__DatabaseTable=`, a volume each.
- nginx: mount `nginx/log-format.conf` at `/etc/nginx/odc/`, `include` it in `http`, `access_log /dev/stdout odc_json;`.
- The log drivers: `driver: fluentd`, `tag:` exactly `proxy`, `rabbitmq`, `valkey` or `clamd` (any other is dropped),
  `fluentd-async: "true"` (else a container does not start without Fluent Bit). **The Docker daemon connects, not the
  container**: `fluentd-address` must be one the host reaches. A fixed address of `fluent-bit` on the bridge `logs` works
  on Linux; with Docker Desktop it is unverified, and publishing `127.0.0.1:24224` would be a third published port. # verify:

Sizes (estimates, never measured):

| | 8 GB | 16 GB | 32 GB |
| --- | --- | --- | --- |
| OpenSearch heap / limit | 512 MB / 1.2 GB | 1 GB / 2 GB | 2 GB / 4 GB |
| Fluent Bit limit | 64 MB | 128 MB | 128 MB |
| Dashboards limit | off, or 512 MB while needed | 768 MB | 1 GB |

At 8 GB leave Dashboards stopped except while searching. Below 5 GB of free disk OpenSearch takes no new shards, below
2 GB it makes the indexes read-only; the files go on.

## Pitfalls

- `$` in `internal_users.yml` belongs to `securityadmin -rev`; in the YAML of Fluent Bit and Dashboards `${NAME}` is a
  variable too.
- A changed policy applies to new indexes; an existing one keeps its version (`POST _plugins/_ism/change_policy/…`).
- Mappings are `dynamic: false`: a new named field goes into the table `NAMED` of `odc.lua` **and** the template.
- Ten wrong passwords in five minutes lock that account for five minutes, `odc_ingest` too; the files wait.
- A new password: replace the secret, run `opensearch-init` again, restart `fluent-bit` or `dashboards`.
- `docs/DEPLOYMENT.md` masks codes with a case-sensitive map (`~^`); the routes ignore case, so `/Verify/CODE` is logged
  whole there. The stack's map uses `~*`; the guide and `deploy/nginx` should follow.
- `odc_ingest` cannot read or delete, but could overwrite an event whose identifier it knows: OpenSearch has one
  permission for adding and replacing.

## First run: what to check

Fluent Bit starts with the YAML and the Lua script (neither was parsed by it); `opensearch-init` ends with exit 0 twice in
a row; as `odc_ingest` a search and a delete answer 403; an event reaches Discover with its `trace_id`; an address and a
`/verify/…` path written into a test log line arrive as `***`; OpenSearch stopped for ten minutes loses nothing;
`_plugins/_ism/explain/odc-logs-*` shows a policy on every index.
