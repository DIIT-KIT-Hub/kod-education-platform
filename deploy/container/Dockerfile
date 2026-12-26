# The image of the cabinet (docs/CONTAINERS.md). Build it from the root of the repository, with BuildKit:
#
#   docker build -f deploy/container/Dockerfile -t odc:trial .
#
# For production do not build the sources: put the verified archive of a release into the image, which replaces the
# stage "publish" (docs/DEPLOYMENT.md, "Публікація": only that archive runs on a server):
#
#   docker build -f deploy/container/Dockerfile --build-context publish=<the unpacked archive> -t odc:<version> .
#
# Every base image is pinned by its digest. The versions follow global.json, src/ODC.Client/package.json and
# .github/workflows/ci.yml; ContainerSamplesTests holds them together. The image is linux/amd64 only: the signing
# modules of IIT are built for no other processor. No secret is needed for a build, and none may be passed to it.

# ---- The client -------------------------------------------------------------------------------------------------------
FROM --platform=$BUILDPLATFORM node:24-bookworm-slim@sha256:57701ab7c5e907b8a28c043c4ae5dad66156fc2016bc05602f07d688cf2c0202 AS client
ENV CI=true COREPACK_ENABLE_DOWNLOAD_PROMPT=0
WORKDIR /source/src/ODC.Client
RUN corepack enable
# The packages first: a change of the sources alone does not install them again.
COPY src/ODC.Client/package.json src/ODC.Client/pnpm-lock.yaml src/ODC.Client/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY src/ODC.Client/ ./
# The hashes of IIT's browser library, which the client builds in (vite.config.ts).
COPY src/ODC.Web/Native/iit/manifest.json ../ODC.Web/Native/iit/manifest.json
RUN pnpm build

# ---- The server -------------------------------------------------------------------------------------------------------
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG VERSION=0.0.0-local
ARG COMMIT=unknown
# CI=true restores in locked mode: a package the lock files do not name fails the build.
ENV CI=true DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /source
COPY . .
COPY --from=client /source/src/ODC.Client/dist src/ODC.Client/dist
RUN dotnet publish src/ODC.Web -c Release -o /out -p:SkipClientBuild=true -p:Version="$VERSION" -p:SourceRevisionId="$COMMIT"
# What the archive of a release is checked for too (.github/workflows/release.yml).
RUN set -eu; \
    test -f /out/ODC.Web.dll; \
    test -f /out/ClientApp/index.html; \
    test -f /out/iit/libosi.so; \
    found="$(find /out \( -name '*.map' -o -name '*.pfx' -o -name '*.pem' -o -name '*.key' -o -name '*.eml' -o -name 'secrets.json' -o -name 'appsettings.Production.json' \) -print)"; \
    if [ -n "$found" ]; then echo "These files must not be in the image:" "$found" >&2; exit 1; fi

# ---- The published application, alone: "--build-context publish=…" puts a release in its place --------------------------
FROM scratch AS publish
COPY --from=build /out /

# ---- The image that runs ---------------------------------------------------------------------------------------------
FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS final

# pg_dump and pg_restore of the server's major version, from the repository of PostgreSQL itself (the key is pinned by its
# digest; its fingerprint is B97B0AFCAA1A47F044F244A07FCC7D46ACCC4CF8). openssl only makes the keys of the trial
# (trial-setup.sh). The base image has what the signing modules and libvips need: glibc, libstdc++ and libgcc.
ADD --chmod=0644 --checksum=sha256:0144068502a1eddd2a0280ede10ef607d1ec592ce819940991203941564e8e76 https://www.postgresql.org/media/keys/ACCC4CF8.asc /usr/share/keyrings/postgresql.asc
RUN set -eu; \
    test "$(dpkg --print-architecture)" = amd64; \
    . /etc/os-release; \
    echo "deb [signed-by=/usr/share/keyrings/postgresql.asc] https://apt.postgresql.org/pub/repos/apt $VERSION_CODENAME-pgdg main" > /etc/apt/sources.list.d/pgdg.list; \
    apt-get -o Acquire::Retries=5 update; \
    apt-get -o Acquire::Retries=5 install -y --no-install-recommends openssl postgresql-client-19; \
    rm -rf /var/lib/apt/lists/*; \
    /usr/lib/postgresql/19/bin/pg_dump --version

# The application belongs to root and is only read; the account of the service (the base image's "app") owns nothing but
# its three folders. App_Data is where the application keeps what has no setting of its own (the generated key of the
# access tokens), so it leads to the folder of the data.
WORKDIR /app
COPY --chmod=0755 --from=publish / /app/
COPY --chmod=0755 deploy/container/healthcheck.sh /usr/local/bin/odc-healthcheck
RUN set -eu; \
    test -f /app/ODC.Web.dll; \
    test ! -e /app/App_Data; \
    install -d -o 1654 -g 1654 -m 0700 /var/lib/odc /var/backups/odc /var/log/odc; \
    ln -s /var/lib/odc /app/App_Data

# Where things lie in the image. An environment variable wins over appsettings.Production.json: to keep the data
# elsewhere, mount another folder at these paths instead of changing them. LD_LIBRARY_PATH is that of deploy/odc.service.
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    HOME=/var/lib/odc \
    LD_LIBRARY_PATH=/app/iit \
    Storage__PrivateRoot=/var/lib/odc/storage \
    Signing__TrustList__CacheFolder=/var/lib/odc/eusign \
    Signing__Iit__StorePath=/var/lib/odc/iit \
    Organizations__BackupRoot=/var/backups/odc \
    Organizations__PostgresTools=/usr/lib/postgresql/19/bin \
    Logs__FilePath=/var/log/odc/odc-.log

VOLUME ["/var/lib/odc", "/var/backups/odc", "/var/log/odc"]
EXPOSE 8080
USER 1654:1654
STOPSIGNAL SIGTERM
# The port opens only after the migrations of every database.
HEALTHCHECK --interval=30s --timeout=6s --start-period=180s --retries=3 CMD ["/usr/local/bin/odc-healthcheck"]
# The arguments are the operator's commands: docker compose run --rm odc backup --all.
ENTRYPOINT ["dotnet", "/app/ODC.Web.dll"]
