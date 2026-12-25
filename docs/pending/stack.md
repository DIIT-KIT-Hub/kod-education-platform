# The split stack (package `stack`)

`deploy/stack` runs the cabinet as three processes — `web` answers requests, `worker` does the background work, `processing`
opens strangers' images and documents — with every server they need, in Docker Compose. **Nothing of it has been built or
run**: the first run is the test. What is open is listed below and marked `# verify:` in the files.

One process that does everything stays supported and is the simpler choice: `deploy/odc.service` or `deploy/container`. The
stack uses the same program, settings, databases and backups. Going from one to the other is a restore (`backup --all` and
`backup platform`, then `restore`), not a change of a setting, since the keys differ; or carry the old keys over into `state/`.

| File | What for |
| --- | --- |
| `compose.yaml` | every container, with the limits of a server of 16 GB |
| `compose.scan.yaml` + profile `scan` | the malware scan |
| `compose.logs.yaml` + profile `logs` (and `dashboards`) | logs in OpenSearch |
| `compose.small.yaml` | the limits of a machine of 8 GB, always the last file |
| `compose.companions.yaml` | an S3 store, Keycloak, OpenLDAP: tests only, never people's data |
| `stack-setup.sh`, `stack-reset.sh` | make the keys; delete them |
| `env.example` | the choices of one machine, copied to `.env` |

## Start

Needed: Docker Engine 28 and Compose 2.33 or newer (`gw_priority`), x86-64, port 443, the internet for the build.

1. In WSL2 take the repository and `ODC_STATE` on WSL's own file system: on a Windows drive every file shows the mode 0777, and
   the cabinet refuses a signing key others may read.
2. `cp env.example .env`; name the site, the first administrator, the mail server, the files and profiles.
3. `docker compose build`, then `docker compose run --rm setup`.
4. Write the password of the mail server into `state/secrets/worker/Email__Password` (and the bot's token beside it).
   The files belong to 1654: as root. An empty file means none.
5. Let the browser trust `state/ca/site-ca.crt`, or put a real certificate in `state/tls/site.crt` and `site.key`.
6. `docker compose up --detach --wait`. The definitions of ClamAV may take ten minutes at the first start.
7. Activate the administrator at `/account/activate`. Without a mail server set `ODC_MAIL_FOLDER=/var/lib/odc/mail` for a trial.

For everything on the machine of 8 GB:

```text
COMPOSE_FILE=compose.yaml:compose.scan.yaml:compose.logs.yaml:compose.small.yaml
COMPOSE_PROFILES=scan,logs,dashboards
```

**Keep a copy of `state/` apart from the backups.** Without it neither the database nor a backup opens.

## Who holds and reaches what

| Container | Networks | Holds |
| --- | --- | --- |
| `proxy` | `edge` (published: 443) | the site's key |
| `web` | `edge`, `bus`, `live`, `proc`, `scan`, `egress-web`, the database's socket | the databases' accounts, the key ring's certificate, the key of the access tokens, a client certificate for `processing` |
| `worker` | `bus`, `live`, `egress-worker`, the socket | the databases' accounts, the key ring's certificate, the mail password, the bot's token |
| `migrate` | none, the socket | the databases' accounts, the key ring's certificate |
| `processing` | `proc` | its TLS key |
| `db` | none | the data |
| `rabbitmq` / `valkey` | `bus` / `live` | hashes of passwords, a TLS key |
| `clamd` / `freshclam` | `scan` / `egress-av` | the definitions, which only `freshclam` writes |
| `opensearch`, `opensearch-init`, `fluent-bit` | `logs` (the last also 127.0.0.1:24224) | the logs; the administrator's certificate only in `opensearch-init` |
| `dashboards` | `logs` (published: 127.0.0.1:5601) | its own account |

Every container has a read-only root, no capabilities (the proxy four, `setup` three), `no-new-privileges` and limits. Networks
but `edge` and `egress-*` are internal. `edge`, `egress-dashboards` and `egress-forward` have no address translation: they
only let a port be published.

**What the split does not give.** `web` and `worker` hold the same database accounts and key ring, so whoever takes one over
has the data. The split keeps the token key from the worker, the mail password from the web process, and strangers' files
from both.

RabbitMQ's rights are those of `docs/pending/broker.md`, wider than the batch contract: each process may touch the other's
queues of signals, which are hints and carry no data. The web process cannot read or delete pointers.

## Egress

Docker limits no destination. On a server add rules to `DOCKER-USER` by the subnets of `docker network inspect`:

- `egress-web`: 443 and the ports of the trust service providers (`Signing:*`), the identity providers;
- `egress-worker`: the mail server's port, 443, 8443 for webhooks;
- `egress-av`: 443 to ClamAV's mirrors;
- all three: never private ranges, nor 169.254.169.254, but the mail server when it is private.

## Work with it

- **Commands of the operator:** `docker compose run --rm migrate backup --all`. That container has no network; `email domain`
  needs one: `docker compose run --rm worker email domain`.
- **Update:** `backup platform` and `backup --all`; `git pull`; `docker compose build`; `docker compose up --detach --wait`.
  `migrate` runs before `web` and `worker`. Stop both first (`docker compose stop web worker`) when the release says that
  its migrations do not suit the version before. A change of the images of others: a new tag **and** digest.
- **Backup:** the volume `odc-backups` must be copied off the machine, best to storage the database's accounts cannot reach
  (`audit/chain` proves that nobody rewrote the trail); a copy of `state/` elsewhere. RabbitMQ, Valkey, the definitions and
  OpenSearch need none: what they lose is made again, but for the logs.
- **A certificate** lasts 397 days: delete its two files in `state/tls`, run `setup`, restart the container. Nothing warns.
- **A new password** is not made by the script: `state/` is written once. The databases' go through PostgreSQL first.
- **Reset of a test machine:** `docker compose down --volumes`, then `sh stack-reset.sh --yes`.
- `docker compose logs` shows no container that sends its console to Fluent Bit; the proxy's error log is then in the volume
  `proxy-errors`, since it writes whole request lines.

## Sizes

Limits in MB; what is expected to be used is an estimate of `docs/SERVICES-ANALYSIS.md`, never measured.

| Container | 8 GB | 16 GB (reference) | 32 GB and more |
| --- | --- | --- | --- |
| `db` | 512, `shared_buffers` 128 MB | 2560, 640 MB | 8192, 2 GB |
| `web` | 1024, 4 processors | 2560, 4 | 6144, 8 |
| `worker` | 640 | 1280 | 2048 |
| `processing` | 512, one image at a time | 1024 | 2048 |
| `rabbitmq` / `valkey` / `proxy` | 384 / 64 / 32 | 512 / 96 / 64 | 1024 / 256 / 128 |
| `clamd` / `freshclam` | 2048 / 256 | 2560 / 1280 | 4096 / 1536 |
| `opensearch` / heap | 1280 / 512 MB | 2048 / 1 GB | 6144 / 3 GB |
| `fluent-bit` / `dashboards` | 64 / 640 | 128 / 768 | 256 / 1024 |
| **Sum** | **7456** | **14 880** | **32 896** |

The limits are ceilings, not reservations: the sum may come near the memory, as long as the use stays well below it.

### 8 GB: what is lost

- Four exchanges with the providers at once instead of 16, two a person; one image at a time.
- `freshclam` does not try new definitions before `clamd` loads them: a damaged update stops the scan, and with it every
  upload, until the next one.
- `clamd` answers no scan while it loads definitions, on every size (`ConcurrentDatabaseReload no`): some ten seconds to a
  minute a few times a day, during which an upload waits or is refused with 503.
- A small cache of the database and of OpenSearch: slow searches over long periods.
- In `.wslconfig`: `memory=6GB`, `swap=4GB`. Some 4.6 GB are expected to be used, so Windows itself is short of memory with everything
  on. Test in two passes when it is: `scan`, then `logs`.

### 16 GB: how it should be

- `compose.yaml` alone, without `compose.small.yaml`. On a Windows machine with other work `memory=12GB`, `swap=4GB`; the sum of the limits
  is above that, the expected use (some 7 to 8 GB) is not.
- A server of its own for the cabinet, Linux without a desktop, the disk encrypted, `odc-backups` on another machine.
- Measure for a week (`docker stats`), then move the limits to the use and a half of it.

### 32 GB and more

Raise the limits by an override file like `compose.small.yaml` with the last column. Give memory to `db` first (a quarter of its
limit to `shared_buffers`), then to `web`; more processors for `web` raise the lanes for PDF checks and passwords by themselves.

### Several hosts

What moves out first, and why:

1. **The database**: it decides whether data survives. A server of its own with a replica and archived WAL; the connection strings
   then need `SSL Mode=VerifyFull` and its authority, since the socket is gone.
2. **OpenSearch and Dashboards**: the largest and the least needed; logs also belong away from the machine they accuse. Three
   nodes when the logs must survive one.
3. **ClamAV**: only memory, no state. The connection to clamd has no encryption: a private network or a tunnel.
4. **`processing`**: already speaks mutual TLS; several of them behind one name.
5. **More `web` and `worker`**: `Organizations:Servers` counts the web processes, `Organizations:Processes` all of them; the files
   go to S3 (`storage copy`), `BackupRoot` to shared storage. RabbitMQ then as three nodes (the queue is a quorum queue).
   Compose is no longer the tool.

## Companions

`compose.companions.yaml` gives a machine of tests real servers. The S3 store is versitygw (Apache-2.0; MinIO is AGPL and
publishes no images any more). Taking the file puts the private files in S3 at once, so take a new stack.

- **Keycloak**: `127.0.0.1 keycloak` in the hosts file, `https://keycloak:8443`, the user `admin`, the password in
  `state/companions/keycloak_password`. The cabinet asks identity providers only at public addresses and will refuse
  the container's private one. That guard stays. Use a provider with a public address, or set `ODC_OIDC_NETWORK` on a
  machine of tests to a range the guard takes for public.
- **OpenLDAP**: `ldaps://directory:6360`, base `dc=example,dc=org`; its passwords stand in its log. The version this was written on has no
  sign-in through a directory: its settings must be added with that feature, and its own check of addresses looked at.

## Not verified

Everything; first of all:

1. `docker compose config` with every combination of files; the tags `!override` and `!reset`; that `compose.scan.yaml`
   without its profile is refused.
2. The settings of other packages by name: `Hosting:Role`, `Organizations:Processes`, `Outbox:Delivery`, `Broker:*`, `Processing:*`.
3. That `migrate` accepts two processes with a backplane it cannot reach, and sets the connection limits for two.
4. `SERedis_IssuerCertPath`: whether the client of Valkey trusts the stack's authority by it.
5. The default route of `web` (`gw_priority`), and that nothing but `web` reaches `proxy` and back.
6. RabbitMQ with a read-only root and its node on `localhost`; that only 5671 listens on `bus`; the import of `definitions.json`.
7. Valkey's list of commands against what the client sends (`users.acl`).
8. OpenSearch from `/run/opensearch/config`; Dashboards with a read-only root.
9. That Docker publishes the ports of networks without address translation (`edge`, `egress-dashboards`, `egress-forward`).
10. The owners of the volumes at the first start, `fluent-bit-state` above all.
11. Health checks inside the images: `nc`, `curl`, `clamdcheck.sh`.
12. LibreOffice within 512 MB and a `/work` of 128 MB.
13. That a wrong setting stops after five attempts (exit code 2) and the proxy starts with the changed sample.

`stack-setup.sh` was tried in an empty folder with OpenSSL 3.5: a second run changes nothing, the hashes and certificates match.
The owners could not be checked on Windows. The digests were read from the registry in December 2026; no image was pulled.

`services/` is left out of the build context by the root `.dockerignore`: `services/processing` needs a `Dockerfile.dockerignore`
of its own, or its build finds no sources.

## A penetration test in two passes

1. Outside: 443 alone is open on the machine's address; 5601 and 24224 only on 127.0.0.1.
2. From a shell in each container: which others answer (the table above is the claim), what can be written, which files of
   `/run/secrets` and `/etc/odc` are readable, whether the internet answers. From `web` as `odc_web`: reading `odc.outbox.deliver` is
   refused. From `worker`: `processing` is not there.
