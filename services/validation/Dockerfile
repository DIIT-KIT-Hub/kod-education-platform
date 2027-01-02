# The image of the European validation service (services/validation/CLAUDE.md). Build it from the root of the repository, with
# BuildKit:
#
#   docker build -f services/validation/Dockerfile -t odc-validation:trial .
#
# It holds EU DSS with the service around it and nothing of the cabinet. linux/amd64 only, like the cabinet. No secret is
# needed for a build, and none may be passed to it.
#
# Run it with a read-only root (--read-only), without capabilities and new privileges, with these mounts:
#   /tmp                   tmpfs, 256 MB
#   /var/cache/odc/lists   a volume: the trusted lists, fetched again when it is empty
#   /var/log/odc           the log, read by Fluent Bit
# with the certificates at the paths of Tls:CertificatePath, Tls:KeyPath and Tls:ClientAuthorityPath.

FROM --platform=$BUILDPLATFORM maven:3.10.3-eclipse-temurin-21-noble@sha256:83713a22c6ed0e7cc87143f3be0e3d89ee96b7d19b184f0ca504262a2c453743 AS build
WORKDIR /source
COPY services/validation/pom.xml services/validation/settings.xml ./
COPY services/validation/src src
# The tests open a port of this machine alone and ask nobody. -C: a package whose checksum differs fails the build.
RUN mvn -B -C -s settings.xml package
RUN set -eu; \
    test -f target/odc-validation.jar; \
    test -n "$(find target/lib -name 'dss-tsl-validation-*.jar' -print)"; \
    found="$(find target/lib \( -name 'xalan*' -o -name '*SNAPSHOT*' \) -print)"; \
    if [ -n "$found" ]; then echo "These files must not be in the image:" "$found" >&2; exit 1; fi

FROM --platform=linux/amd64 eclipse-temurin:21.0.13.1_2-jre-noble@sha256:24993b031606539deb2743c4623a63285995177fcabbf8f99378a241dddab5f7 AS final

# The fonts of the PDF report: Liberation (SIL OFL 1.1), for names in Cyrillic and Greek.
RUN set -eu; \
    test "$(dpkg --print-architecture)" = amd64; \
    apt-get -o Acquire::Retries=5 update; \
    apt-get -o Acquire::Retries=5 install -y --no-install-recommends fonts-liberation; \
    rm -rf /var/lib/apt/lists/*; \
    test -f /usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf; \
    test -f /usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf; \
    install -d -o 1654 -g 1654 -m 0700 /var/cache/odc/lists /var/log/odc

WORKDIR /app
# Jars of their own, so that the libraries under the LGPL can be replaced.
COPY --chmod=0644 --from=build /source/target/odc-validation.jar /app/
COPY --from=build /source/target/lib /app/lib

ENV LANG=C.UTF-8 \
    Lists__Folder=/var/cache/odc/lists \
    Logs__FilePath=/var/log/odc/validation-.log

EXPOSE 8443
USER 1654:1654
STOPSIGNAL SIGTERM
# Only whether the port is open: every request, that for the health too, needs a client's certificate, and this container
# holds none. The cabinet's readiness asks the service itself.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 CMD ["/bin/bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8443"]
# The memory holds people's files, so nothing writes it out: no dump of the heap or of a crash, no debugger that attaches.
# The limit of core files (ulimit -c 0) is the container's own to set. A process out of memory ends and is started again.
ENTRYPOINT ["java", "-XX:MaxRAMPercentage=70", "-XX:+ExitOnOutOfMemoryError", "-XX:-HeapDumpOnOutOfMemoryError", "-XX:-CreateCoredumpOnCrash", \
    "-XX:+DisableAttachMechanism", "-XX:-UsePerfData", "-XX:ErrorFile=/dev/stderr", "-Djava.awt.headless=true", "-jar", "/app/odc-validation.jar"]
