#!/bin/bash
# Read-only inventory of the running stack for stream S11: digests, versions, history, modes, host firewall and listeners.
# Prints no secret value: of the state folder only modes, owners and names.
cd /root/odc/deploy/stack || exit 1
echo "== containers: image reference and digest"
for c in $(docker compose ps -q); do
  docker inspect --format '{{.Name}} {{.Config.Image}} {{.Image}}' "$c"
done
echo "== images"; docker image ls --digests --format '{{.Repository}}:{{.Tag}} {{.Digest}} {{.CreatedSince}} {{.Size}}'
echo "== versions"
x() { docker compose exec -T "$@" 2>&1 | head -4; }
x web sh -c '. /etc/os-release; echo "$PRETTY_NAME"; dpkg -l | grep -c ^ii; dotnet --list-runtimes; openssl version'
x web /usr/lib/postgresql/19/bin/pg_dump --version
x processing sh -c '. /etc/os-release; echo "$PRETTY_NAME"; soffice --version; tesseract --version 2>&1 | head -1; pdftoppm -v 2>&1 | head -1'
x processing sh -c 'dpkg-query -W -f "\${Package} \${Version}\n" libreoffice-core-nogui libpoppler* tesseract-ocr openssl libc6 | head -8'
x proxy nginx -v
x proxy cat /etc/alpine-release
x db postgres --version
x db sh -c '. /etc/os-release; echo "$PRETTY_NAME"; openssl version'
x rabbitmq sh -c '. /etc/os-release; echo "$PRETTY_NAME"; rabbitmqctl --silent version; cat /opt/erlang/lib/erlang/releases/*/OTP_VERSION; openssl version'
x valkey sh -c 'valkey-server --version; cat /etc/alpine-release'
x clamd clamd --version
echo "== native libraries of the applications"
docker compose exec -T web sh -c 'find /app -name "libvips*" -o -name "*.so*" | grep -v iit | head -20; ls -ld /app /app/iit; id'
echo "== history: ENV/ARG names only"
for i in odc:stack odc-processing:stack; do
  echo "-- $i"; docker history --no-trunc --format '{{.CreatedBy}}' "$i" | grep -oE '^(ENV|ARG) [A-Za-z_]+|\|[0-9]+ [A-Za-z_=.0-9-]+( [A-Z_]+=[^ ]{0,12})?' | sort -u
  docker history --no-trunc --format '{{.CreatedBy}}' "$i" | grep -icE 'password|secret|token'
done
echo "== leftovers in the final image"
docker compose exec -T web sh -c 'ls /; ls /app | grep -iE "\.(cs|csproj|slnx|pem|key|pfx|map)$|appsettings"; ls /source /root/.nuget /usr/share/dotnet/sdk 2>&1 | head -4; find /app -name "*.pdb" | wc -l'
echo "== state folder: modes and owners"
find /root/odc-state -printf '%M %U:%G %P\n' | sort -k3
ls -ld /root /root/odc-state; ls -l .env
echo "== host: bridges, listeners, INPUT"
docker version --format 'engine {{.Server.Version}}'; docker compose version --short; uname -r
for n in $(docker network ls --filter label=com.docker.compose.project=odc-stack -q); do
  docker network inspect --format '{{.Name}} internal={{.Internal}} ipv6={{.EnableIPv6}} {{range .IPAM.Config}}{{.Subnet}} gw={{.Gateway}}{{end}} {{.Options}}' "$n"
  ip -br addr show "br-$(echo "$n" | cut -c1-12)"
done
ss -ltnH | awk '{print $4}' | sort -u
iptables -S INPUT; iptables -S DOCKER-USER
echo "== masked environment names of the processes"
for s in auth web worker processing; do docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$(docker compose ps -q $s)" | sed 's/=.*//' | sort | tr '\n' ' '; echo; done
