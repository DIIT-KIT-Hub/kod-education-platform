# Container image, trial compose, production compose

Notes for merging into `README.md`, `docs/DEPLOYMENT.md`, `CLAUDE.md` and `.github/workflows/ci.yml`. Nothing here was
built or run yet: no image, no compose file, no test.

## What was added

`deploy/container/` (`Dockerfile`, `compose.yaml`, `compose.production.yaml`, their scripts), the root `.dockerignore`,
`docs/CONTAINERS.md` (Ukrainian) and `ContainerSamplesTests` (`tests/ODC.Web.UnitTests/Hosting`), which holds the samples
to the versions of `global.json`, `RuntimeVersion.Minimum` and `ci.yml`. No setting, permission, endpoint or migration.

## For `README.md` (Ukrainian, where the ways to run are listed)

> **Спробувати в контейнерах.** `deploy/container` містить образ кабінету й `compose.yaml` для проби на одній машині:
> PostgreSQL, кабінет і nginx із https. П'ять кроків, відмінності від робочого кабінету, оновлення й копії —
> [docs/CONTAINERS.md](docs/CONTAINERS.md).

`docs/DEPLOYMENT.md`: a link to `CONTAINERS.md` beside the systemd section. `docs/COMPETITIVE-ANALYSIS.md` lists
"Dockerfile / compose" as missing.

## Decisions to know

- **The trial weakens no check.** Its database has no network and is reached through a Unix socket in a shared volume, which
  `DatabaseTransport` accepts as local; `SSL Mode` was not relaxed. Trial only: `Email:PickupDirectory`, the site's own
  certification authority, an image built locally.
- **`compose.production.yaml` stands alone** instead of overriding `compose.yaml`: an override would inherit the pickup
  folder and the socket.
- **Production images come from a release archive.** `--build-context publish=<folder>` replaces the stage `publish`, so the
  rule "only the verified archive runs on a server" holds. Without the option the sources are built.
- **The proxy's rules have one source.** `proxy-start.sh` changes `deploy/nginx/odc.conf` with `sed` and refuses to start
  when a line it changes is gone; the test names the same lines.
- **Paths are environment variables of the image**, so they win over `appsettings.Production.json`.
- **When a version changes**: the SDK and runtime (`global.json`), Node, PostgreSQL and nginx (`ci.yml`) have digests in the
  `Dockerfile` and `compose.yaml` too. Dependabot's `docker` ecosystem could watch `/deploy/container`.

## CI job for the maintainer to add

A job `container` in `ci.yml` (`permissions: contents: read`, no secret, `timeout-minutes: 40`; adding its lines to
`.github/tests/workflow-rules.mjs`):

1. `shellcheck deploy/container/*.sh`; `docker compose -f deploy/container/compose.yaml config --quiet`.
2. In `deploy/container`: `docker compose build`, `docker compose run --rm setup`, `docker compose up --detach --wait
   --wait-timeout 600`; on failure `docker compose logs`.
3. Smoke test, through the proxy, with the trial's own authority:
   `curl --fail --cacert trial/proxy/ca.pem --resolve cabinet.example.org:443:127.0.0.1 https://cabinet.example.org/`
   (200, the client's page); the same for `/api/v1/auth/context` without a 5xx; `/health/live`
   through the proxy answers 403.
4. `/health/ready` inside the container answers `Healthy` (`Degraded`: the log says why): this is what shows that the IIT library loads.
   `docker compose exec odc /usr/local/bin/odc-healthcheck` exits 0.
5. `docker compose run --rm odc backup --all`, `backup platform` and `audit-verify --all` exit 0 (`pg_dump` over the socket).
6. `docker compose exec odc id -u` prints 1654; `docker compose exec odc touch /app/x` fails.
7. The production path: `dotnet publish` output as `--build-context publish=…` builds without the stages `client` and `build`.
8. `docker compose down --volumes`.

The threat model gains an asset: secrets of compose are plain files on the host, unlike systemd's encrypted credentials.
