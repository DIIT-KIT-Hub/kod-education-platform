# The image of the processing service (services/processing/CLAUDE.md). Build it from the root of the repository, with BuildKit:
#
#   docker build -f services/processing/Dockerfile -t odc-processing:trial .
#
# It holds the service, libvips (the package NetVips.Native of Directory.Packages.props: the very library the cabinet
# has), LibreOffice Writer without a window, fonts with Cyrillic letters, and what reads the words of scans: Tesseract
# with the Ukrainian and English data, and Poppler's tools, which draw the pages of a PDF. The base images are those of
# deploy/container/Dockerfile. linux/amd64 only, like the cabinet. No secret is needed for a build, and none may be
# passed to it.
#
# Run it with a read-only root (--read-only), without capabilities and new privileges, with these mounts:
#   /work      tmpfs, 256 MB   (owned by 1654:1654) the documents being converted and the scans being read, each
#                              in a folder of its own
#   /tmp       tmpfs, 16 MB    the pipes of LibreOffice, whose folder cannot be set
#   /var/log/odc               the log, read by Fluent Bit
# and the certificates at the paths of Tls:CertificatePath, Tls:KeyPath and Tls:ClientAuthorityPath.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG VERSION=0.0.0-local
ARG COMMIT=unknown
# CI=true restores in locked mode: a package the lock files do not name fails the build.
ENV CI=true DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /source
COPY . .
RUN dotnet publish services/processing/src/ODC.Processing -c Release -o /out -p:Version="$VERSION" -p:SourceRevisionId="$COMMIT"
# Nothing of the cabinet but the leaf library may have come along.
RUN set -eu; \
    test -f /out/ODC.Processing.dll; \
    test -f /out/ODC.Processing.Core.dll; \
    found="$(find /out \( -name 'ODC.Platform*' -o -name 'ODC.SharedKernel*' -o -name 'ODC.Modules*' -o -name 'ODC.Web*' -o -name 'Npgsql*' -o -name '*.pem' -o -name '*.key' -o -name '*.pfx' \) -print)"; \
    if [ -n "$found" ]; then echo "These files must not be in the image:" "$found" >&2; exit 1; fi

FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS final

# The fonts and their licences: DejaVu (Bitstream Vera and public domain), Liberation (SIL OFL 1.1; the measures of Arial,
# Times New Roman and Courier New), Carlito (SIL OFL 1.1; Calibri) and Caladea (Apache 2.0; Cambria). Their texts stay in
# /usr/share/doc. LibreOffice is under MPL 2.0, Tesseract and its data under Apache 2.0, Poppler under GPL 2 or 3 (run as
# programs of their own). Java, the help and the databases of LibreOffice are left out.
RUN set -eu; \
    test "$(dpkg --print-architecture)" = amd64; \
    apt-get -o Acquire::Retries=5 update; \
    apt-get -o Acquire::Retries=5 install -y --no-install-recommends libreoffice-writer-nogui fonts-dejavu-core fonts-liberation fonts-crosextra-carlito fonts-crosextra-caladea \
        tesseract-ocr tesseract-ocr-ukr tesseract-ocr-eng poppler-utils; \
    rm -rf /var/lib/apt/lists/*; \
    test -x /usr/bin/soffice; \
    test -x /usr/bin/tesseract; \
    test -x /usr/bin/pdftoppm; \
    test -x /usr/bin/pdfinfo; \
    test -x /usr/bin/prlimit; \
    test -f /usr/share/tesseract-ocr/5/tessdata/ukr.traineddata; \
    test -f /usr/share/tesseract-ocr/5/tessdata/eng.traineddata; \
    test -f /usr/share/tesseract-ocr/5/tessdata/osd.traineddata; \
    install -d -o 1654 -g 1654 -m 0700 /work /var/log/odc

WORKDIR /app
COPY --chmod=0755 --from=build /out /app/

# The base image names a port without TLS: the service would not open it, and the variable goes too.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS= \
    DOTNET_EnableDiagnostics=0 \
    HOME=/work \
    LANG=C.UTF-8 \
    Conversion__Command=/usr/bin/soffice \
    Conversion__WorkFolder=/work \
    Recognition__Command=/usr/bin/tesseract \
    Recognition__RasterizerCommand=/usr/bin/pdftoppm \
    Recognition__PageCountCommand=/usr/bin/pdfinfo \
    Recognition__LimiterCommand=/usr/bin/prlimit \
    Recognition__DataFolder=/usr/share/tesseract-ocr/5/tessdata \
    Recognition__WorkFolder=/work \
    Logs__FilePath=/var/log/odc/processing-.log

EXPOSE 8443
USER 1654:1654
STOPSIGNAL SIGTERM
# Only whether the port is open: every request, that for the health too, needs a client's certificate, and this container
# holds none. The cabinet's readiness asks the service itself.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 CMD ["/bin/bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8443"]
ENTRYPOINT ["dotnet", "/app/ODC.Processing.dll"]
