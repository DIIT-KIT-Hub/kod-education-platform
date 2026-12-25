#!/bin/sh
# Makes the private authority, the certificates and the passwords of the stack in state/ (ignored by git), once:
#
#   docker compose run --rm setup
#
# or, as root on a Linux host with OpenSSL 3: ODC_HOST=cabinet.example.org ODC_STATE=/path sh stack-setup.sh
#
# state/ca            ca.crt, ca.key: the authority of the containers' own TLS; site-ca.crt: what a browser has to trust
# state/tls           <name>.crt, <name>.key: servers rabbitmq, valkey, processing, opensearch; clients web, worker,
#                     opensearch-admin; site, the proxy's
# state/secrets       a folder per reader (shared, web, worker, db, logs, fluent-bit), a file per value, called like the setting
# state/rabbitmq      definitions.json with salted hashes of the passwords
# state/valkey        users.acl with hashes of the passwords
# state/companions    the keys of compose.companions.yaml, only with ODC_COMPANIONS
#
# OpenSearch's accounts have no hashes here: its init.sh has OpenSearch's own tool make them.
#
# Nothing that exists is written again: the passwords would no longer open the database, nor the certificate the data. To
# renew a certificate (397 days) delete its two files in state/tls and run this again, then restart the container that has
# it. No secret is printed, and none stands in a command line.
set -eu
umask 077

state="${ODC_STATE:-/state}"
host="${ODC_HOST:-}"
case "$host" in
    '' | .* | -* | *[!a-z0-9.-]*)
        echo "ODC_HOST must be a host name in lower case, without a port." >&2
        exit 2
        ;;
esac

if [ ! -d "$state" ]; then
    echo "The folder $state does not exist." >&2
    exit 2
fi

cd "$state"
work="$(mktemp -d "$PWD/.new.XXXXXX")"
trap 'rm -rf "$work"' EXIT

# The accounts inside the images. PostgreSQL and RabbitMQ: 999:999; Valkey: 999:1000; the cabinet, the processing service
# and Fluent Bit (which reads the cabinet's logs): 1654:1654; OpenSearch and Dashboards: 1000:1000. nginx reads as root.
database=999:999
broker=999:999
valkey=999:1000
cabinet=1654:1654
search=1000:1000

# give OWNER FILE...: each file is read by its owner alone.
give() {
    owner="$1"
    shift
    chmod 0400 "$@"
    chown "$owner" "$@" || echo "The owner of $* could not be set: on Linux the containers will not read it." >&2
}

# text FILE: the value of a file, without a line's end.
text() {
    tr -d '\r\n' < "$1"
}

# password FILE: 256 random bits.
password() {
    openssl rand -hex 32 | tr -d '\n' > "$1"
}

# quiet COMMAND...: openssl tells its progress on the error stream; shown only when it failed.
quiet() {
    if ! "$@" 2> "$work/errors"; then
        cat "$work/errors" >&2
        exit 1
    fi
}

mkdir -p ca tls
chmod 0755 . ca tls
# Fluent Bit's image has no folder of its account, so the volume of its positions would belong to root.
if [ -d /volumes/fluent-bit ]; then
    chown "$cabinet" /volumes/fluent-bit
fi

# What stack-reset.sh asks for before it deletes anything.
: > .odc-stack-state

# ---- The authority of the stack: it signs for the containers alone and stays here, so their certificates can be renewed.
if [ -e ca/ca.crt ] && [ -e ca/ca.key ]; then
    echo "The authority exists already: left as it is."
elif [ -e ca/ca.crt ] || [ -e ca/ca.key ]; then
    echo "Only one of ca/ca.crt and ca/ca.key exists: a run was cut off. Delete it, and every certificate in tls but site." >&2
    exit 1
else
    quiet openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -days 3650 -subj "/CN=ODC stack CA" \
        -addext "basicConstraints=critical,CA:TRUE,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" \
        -keyout "$work/ca.key" -out "$work/ca.crt"
    give 0:0 "$work/ca.key"
    chmod 0444 "$work/ca.crt"
    mv "$work/ca.key" ca/ca.key
    mv "$work/ca.crt" ca/ca.crt
    echo "Made: the authority of the stack."
fi

# leaf NAME OWNER COMMON-NAME USAGE [SUBJECT-ALTERNATIVE-NAMES]: a certificate signed by the stack's authority.
leaf() {
    if [ -e "tls/$1.crt" ] && [ -e "tls/$1.key" ]; then
        return
    fi

    rm -f "tls/$1.crt" "tls/$1.key"
    # The key is PKCS#8 ("BEGIN PRIVATE KEY"), the one form every program here reads.
    quiet openssl req -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -subj "/CN=$3" \
        -keyout "$work/$1.key" -out "$work/$1.csr"
    {
        printf '%s\n' "basicConstraints=critical,CA:FALSE" "keyUsage=critical,digitalSignature" "extendedKeyUsage=$4" \
            "authorityKeyIdentifier=keyid" "subjectKeyIdentifier=hash"
        if [ -n "${5:-}" ]; then
            printf 'subjectAltName=%s\n' "$5"
        fi
    } > "$work/$1.ext"
    quiet openssl x509 -req -in "$work/$1.csr" -CA ca/ca.crt -CAkey ca/ca.key -set_serial "0x$(openssl rand -hex 16)" \
        -sha256 -days 397 -extfile "$work/$1.ext" -out "$work/$1.crt"
    give "$2" "$work/$1.key"
    chmod 0444 "$work/$1.crt"
    mv "$work/$1.key" "tls/$1.key"
    mv "$work/$1.crt" "tls/$1.crt"
    echo "Made: the certificate of $1."
}

leaf rabbitmq "$broker" rabbitmq serverAuth DNS:rabbitmq
leaf valkey "$valkey" valkey serverAuth DNS:valkey
leaf processing "$cabinet" processing serverAuth DNS:processing
# OpenSearch uses one certificate for its address and between nodes, where it is a client too. opensearch.yml names the two
# subjects, CN=opensearch and CN=opensearch-admin, exactly.
leaf opensearch "$search" opensearch serverAuth,clientAuth DNS:opensearch,DNS:localhost
# The administrator of OpenSearch's security, a certificate and no password (init.sh alone has it).
leaf opensearch-admin "$search" opensearch-admin clientAuth
# Who asks the processing service (Tls:AllowedClients names them).
leaf web "$cabinet" odc-web clientAuth
leaf worker "$cabinet" odc-worker clientAuth

# ---- The site's certificate: signed by an authority of its own that may sign for this one name only and whose key goes away
# with the working folder, since a person's browser is asked to trust it. On a server put a real certificate (the chain) and
# its key in the place of tls/site.crt and tls/site.key.
if [ -e tls/site.crt ] && [ -e tls/site.key ]; then
    echo "The certificate of the site exists already: left as it is."
else
    rm -f tls/site.crt tls/site.key ca/site-ca.crt
    quiet openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -days 397 -subj "/CN=ODC stack site CA ($host)" \
        -addext "basicConstraints=critical,CA:TRUE,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" \
        -addext "nameConstraints=critical,permitted;DNS:$host" \
        -keyout "$work/site-ca.key" -out "$work/site-ca.crt"
    quiet openssl req -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -subj "/CN=$host" \
        -keyout "$work/site.key" -out "$work/site.csr"
    printf '%s\n' "basicConstraints=critical,CA:FALSE" "keyUsage=critical,digitalSignature" "extendedKeyUsage=serverAuth" \
        "subjectAltName=DNS:$host" "authorityKeyIdentifier=keyid" "subjectKeyIdentifier=hash" > "$work/site.ext"
    quiet openssl x509 -req -in "$work/site.csr" -CA "$work/site-ca.crt" -CAkey "$work/site-ca.key" \
        -set_serial "0x$(openssl rand -hex 16)" -sha256 -days 397 -extfile "$work/site.ext" -out "$work/leaf.crt"
    cat "$work/leaf.crt" "$work/site-ca.crt" > "$work/site.crt"
    give 0:0 "$work/site.key"
    chmod 0444 "$work/site.crt" "$work/site-ca.crt"
    mv "$work/site-ca.crt" ca/site-ca.crt
    mv "$work/site.key" tls/site.key
    mv "$work/site.crt" tls/site.crt
    echo "Made: the certificate of https://$host. Let the browser trust ca/site-ca.crt of the state folder."
fi

# ---- The servers of compose.companions.yaml, for tests alone: only when that file asks for them.
if [ -n "${ODC_COMPANIONS:-}" ]; then
    leaf s3 0:0 s3 serverAuth DNS:s3
    leaf keycloak 1000:0 keycloak serverAuth DNS:keycloak
    leaf directory 0:0 directory serverAuth DNS:directory
    if [ ! -e companions ]; then
        mkdir "$work/companions" "$work/companions/s3" "$work/companions/cabinet"
        openssl rand -hex 10 | tr -d '\n' > "$work/companions/s3/access_key"
        password "$work/companions/s3/secret_key"
        # The same keys for the cabinet, whose account is another one.
        cp "$work/companions/s3/access_key" "$work/companions/cabinet/Storage__S3__AccessKey"
        cp "$work/companions/s3/secret_key" "$work/companions/cabinet/Storage__S3__SecretKey"
        password "$work/companions/keycloak_password"
        give 0:0 "$work"/companions/s3/*
        give "$cabinet" "$work"/companions/cabinet/*
        give 1000:0 "$work/companions/keycloak_password"
        find "$work/companions" -type d -exec chmod 0755 {} +
        mv "$work/companions" companions
        echo "Made: the keys of the companions."
    fi
fi

# ---- The passwords, with everything that repeats them or their hashes: made together or not at all.
made=0
for part in secrets rabbitmq valkey; do
    if [ -e "$part" ]; then
        made=$((made + 1))
    fi
done

if [ "$made" -eq 3 ]; then
    echo "The passwords exist already: left as they are."
    exit 0
elif [ "$made" -ne 0 ]; then
    echo "Only some of secrets, rabbitmq and valkey exist: a run was cut off. Before the stack ever ran delete them all and run this again; afterwards restore them from a copy." >&2
    exit 1
fi

new="$work/new"
mkdir "$new" "$new/secrets" "$new/secrets/shared" "$new/secrets/web" "$new/secrets/worker" "$new/secrets/db" \
    "$new/secrets/logs" "$new/secrets/fluent-bit" "$new/rabbitmq" "$new/valkey"

# The database, reached through its socket, which its container shares with the cabinet's: nothing crosses a network.
for name in superuser owner admin; do
    password "$new/secrets/db/${name}_password"
done

server='Host=/run/postgresql;Port=5432'
printf '%s;Database=odc;Username=odc;Password=%s' "$server" "$(text "$new/secrets/db/owner_password")" \
    > "$new/secrets/shared/ConnectionStrings__Database"
printf '%s;Database=postgres;Username=odc_admin;Password=%s' "$server" "$(text "$new/secrets/db/admin_password")" \
    > "$new/secrets/shared/ConnectionStrings__Administration"

password "$new/secrets/shared/DataProtection__CertificatePassword"
quiet openssl req -x509 -newkey rsa:3072 -noenc -sha256 -days 3650 -subj "/CN=ODC stack Data Protection" \
    -keyout "$work/dp.key" -out "$work/dp.crt"
openssl pkcs12 -export -inkey "$work/dp.key" -in "$work/dp.crt" \
    -passout "file:$new/secrets/shared/DataProtection__CertificatePassword" -out "$new/secrets/shared/dataprotection.pfx"

# The key that signs the access tokens: the web process alone has it.
quiet openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$new/secrets/web/jwt-signing-key.pem"

# What only the operator knows; empty until they write it. The web process has neither.
: > "$new/secrets/worker/Email__Password"
: > "$new/secrets/worker/Notifications__Telegram__BotToken"

# broker_hash PASSWORD-FILE: RabbitMQ's salted SHA-256, base64(salt ‖ SHA-256(salt ‖ password)).
broker_hash() {
    openssl rand 4 > "$work/salt"
    { cat "$work/salt"; text "$1"; } | openssl dgst -sha256 -binary > "$work/digest"
    cat "$work/salt" "$work/digest" | openssl base64 -A
}

# valkey_hash PASSWORD-FILE: Valkey's form of a password it keeps, SHA-256 in hex (the password has 256 random bits).
valkey_hash() {
    text "$1" | openssl dgst -sha256 -r | cut -c1-64
}

for role in web worker; do
    password "$new/secrets/$role/Broker__Password"
    password "$work/valkey_$role"
    # No tie-breaker key and no channel of the client library's own: the user may neither read keys nor leave the cabinet's
    # channels.
    printf 'valkey:6379,ssl=true,sslHost=valkey,abortConnect=false,configChannel=,tiebreaker=,user=odc_%s,password=%s' \
        "$role" "$(text "$work/valkey_$role")" > "$new/secrets/$role/Realtime__Redis__ConnectionString"
done

# The objects and the permissions the cabinet's broker client needs (docs/pending/broker.md). To bind its own queue a process
# needs "write" on the queue and "read" on the exchange, hence the signals in all three. A service declares nothing but queues
# of signals. The web process writes pointers and can neither read nor delete them; the worker reads them and writes none.
cat > "$new/rabbitmq/definitions.json" << JSON
{
  "users": [
    { "name": "odc_web", "password_hash": "$(broker_hash "$new/secrets/web/Broker__Password")", "hashing_algorithm": "rabbit_password_hashing_sha256", "tags": [] },
    { "name": "odc_worker", "password_hash": "$(broker_hash "$new/secrets/worker/Broker__Password")", "hashing_algorithm": "rabbit_password_hashing_sha256", "tags": [] }
  ],
  "vhosts": [ { "name": "odc" } ],
  "permissions": [
    {
      "user": "odc_web", "vhost": "odc",
      "configure": "^odc\\\\.signals\\\\..*\$",
      "write": "^(odc\\\\.outbox|odc\\\\.signals(\\\\..*)?)\$",
      "read": "^odc\\\\.signals(\\\\..*)?\$"
    },
    {
      "user": "odc_worker", "vhost": "odc",
      "configure": "^odc\\\\.signals\\\\..*\$",
      "write": "^odc\\\\.signals(\\\\..*)?\$",
      "read": "^(odc\\\\.outbox\\\\.deliver|odc\\\\.signals(\\\\..*)?)\$"
    }
  ],
  "topic_permissions": [],
  "parameters": [],
  "global_parameters": [],
  "policies": [],
  "exchanges": [
    { "name": "odc.outbox", "vhost": "odc", "type": "direct", "durable": true, "auto_delete": false, "internal": false, "arguments": {} },
    { "name": "odc.signals", "vhost": "odc", "type": "fanout", "durable": true, "auto_delete": false, "internal": false, "arguments": {} },
    { "name": "odc.dead", "vhost": "odc", "type": "fanout", "durable": true, "auto_delete": false, "internal": false, "arguments": {} }
  ],
  "queues": [
    {
      "name": "odc.outbox.deliver", "vhost": "odc", "durable": true, "auto_delete": false,
      "arguments": { "x-queue-type": "quorum", "x-delivery-limit": 5, "x-dead-letter-exchange": "odc.dead" }
    },
    {
      "name": "odc.dead", "vhost": "odc", "durable": true, "auto_delete": false,
      "arguments": { "x-queue-type": "quorum", "x-max-length": 10000, "x-overflow": "drop-head" }
    }
  ],
  "bindings": [
    { "source": "odc.outbox", "vhost": "odc", "destination": "odc.outbox.deliver", "destination_type": "queue", "routing_key": "deliver", "arguments": {} },
    { "source": "odc.dead", "vhost": "odc", "destination": "odc.dead", "destination_type": "queue", "routing_key": "", "arguments": {} }
  ]
}
JSON

# Publish and subscribe on the channels that begin with the cabinet's prefix (Realtime:Redis:ChannelPrefix), and what a
# connection needs; no key, no pattern subscription, no other command.
{
    echo "user default reset off"
    for role in web worker; do
        printf 'user odc_%s reset on #%s &odc* -@all +hello +auth +ping +echo +info +client|id +client|setname +client|setinfo +publish +subscribe +unsubscribe\n' \
            "$role" "$(valkey_hash "$work/valkey_$role")"
    done
} > "$new/valkey/users.acl"

# OpenSearch: Fluent Bit writes as odc_ingest, a person reads as odc_reader, Dashboards itself is odc_dashboards. Nobody
# administers it with a password.
for name in IngestPassword ReaderPassword DashboardsPassword DashboardsCookiePassword; do
    password "$new/secrets/logs/OpenSearch__$name"
done

# The same password for its other reader, whose account in the container is another one.
cp "$new/secrets/logs/OpenSearch__IngestPassword" "$new/secrets/fluent-bit/OpenSearch__IngestPassword"

give "$database" "$new"/secrets/db/*
give "$cabinet" "$new"/secrets/shared/* "$new"/secrets/web/* "$new"/secrets/worker/* "$new"/secrets/fluent-bit/*
give "$broker" "$new"/rabbitmq/*
give "$valkey" "$new"/valkey/*
give "$search" "$new"/secrets/logs/*
find "$new" -type d -exec chmod 0755 {} +

for part in secrets rabbitmq valkey; do
    mv "$new/$part" "$part"
done

echo "Made: the passwords, the connection strings, the Data Protection certificate and the token signing key."
echo "Keep a copy of this folder apart from the backups: without it neither the database nor the backups open."
