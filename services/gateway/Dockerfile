# The image of the notification gateway (services/gateway/CLAUDE.md). Build it from the root of the repository, with BuildKit:
#
#   docker build -f services/gateway/Dockerfile -t odc-gateway:trial .
#
# It holds the service and nothing else. The base images are those of deploy/container/Dockerfile. linux/amd64 only, like the
# cabinet. No secret is needed for a build, and none may be passed to it.
#
# Run it with a read-only root (--read-only), without capabilities and new privileges, with these mounts:
#   /tmp           tmpfs, 16 MB
#   /var/log/odc   the log, read by Fluent Bit
# with the certificates at the paths of Tls:CertificatePath, Tls:KeyPath and Tls:ClientAuthorityPath, and with the token of
# the bot as the file of Telegram:BotTokenPath, never as a variable.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG VERSION=0.0.0-local
ARG COMMIT=unknown
# CI=true restores in locked mode: a package the lock files do not name fails the build.
ENV CI=true DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /source
COPY . .
RUN dotnet publish services/gateway/src/ODC.Gateway -c Release -o /out -p:Version="$VERSION" -p:SourceRevisionId="$COMMIT"
# Nothing of the cabinet but the two leaf libraries may have come along.
RUN set -eu; \
    test -f /out/ODC.Gateway.dll; \
    test -f /out/ODC.Channels.Core.dll; \
    test -f /out/ODC.Processing.Core.dll; \
    found="$(find /out \( -name 'ODC.Platform*' -o -name 'ODC.SharedKernel*' -o -name 'ODC.Modules*' -o -name 'ODC.Web*' -o -name 'Npgsql*' -o -name '*.pem' -o -name '*.key' -o -name '*.pfx' \) -print)"; \
    if [ -n "$found" ]; then echo "These files must not be in the image:" "$found" >&2; exit 1; fi

FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS final

RUN install -d -o 1654 -g 1654 -m 0700 /var/log/odc

WORKDIR /app
COPY --chmod=0755 --from=build /out /app/

# The base image names a port without TLS: the service would not open it, and the variable goes too.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS= \
    DOTNET_EnableDiagnostics=0 \
    LANG=C.UTF-8 \
    Logs__FilePath=/var/log/odc/gateway-.log

EXPOSE 8443
USER 1654:1654
STOPSIGNAL SIGTERM
# Only whether the port is open: every request, that for the health too, needs a client's certificate, and this container
# holds none. The cabinet's readiness asks the service itself.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 CMD ["/bin/bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8443"]
ENTRYPOINT ["dotnet", "/app/ODC.Gateway.dll"]
