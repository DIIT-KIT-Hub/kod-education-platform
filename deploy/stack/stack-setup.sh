#!/bin/sh
# Makes the private authority, the certificates and the passwords of the stack in state/ (ignored by git), once:
#
#   docker compose run --rm setup
#
# or, as root on a Linux host with OpenSSL 3: ODC_HOST=cabinet.example.org ODC_STATE=/path sh stack-setup.sh
#
# state/ca            ca.crt, ca.key: the authority of the containers' own TLS; site-ca.crt: what a browser has to trust
# state/tls           <name>.crt, <name>.key: servers rabbitmq, valkey, processing, gateway, validation, auth, opensearch; clients web, worker,
#                     opensearch-admin; site, the proxy's; jwt-public-key.pem, the public half of the token signing key
# state/secrets       a folder per reader (shared, auth, web, worker, gateway, db, logs, fluent-bit), a file per value, called like the setting
# state/rabbitmq      definitions.json with salted hashes of the passwords
# state/valkey        users.acl with hashes of the passwords
# state/maintenance   the switch of the proxy: a file maintenance.on here closes the site (docs/STACK.md, «Обслуговування»)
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
# A run that was killed left private keys and passwords in its working folder (review R8-E08).
rm -rf "$PWD"/.new.*
# A signal ends the script by "exit", which runs the clean-up: a shell a signal ends by itself skips it.
work=''
trap 'if [ -n "$work" ]; then rm -rf "$work"; fi' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP
work="$(mktemp -d "$PWD/.new.XXXXXX")"

# The accounts inside the images. PostgreSQL and RabbitMQ: 999:999; Valkey: 999:1000; the cabinet, the processing service,
# the gateway, the validation service and Fluent Bit (which reads the cabinet's logs): 1654:1654; OpenSearch and Dashboards: 1000:1000. nginx reads as root.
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

mkdir -p ca tls maintenance
# The proxy's workers look into maintenance as the account nginx.
chmod 0755 . ca tls maintenance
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
leaf gateway "$cabinet" gateway serverAuth DNS:gateway
leaf validation "$cabinet" validation serverAuth DNS:validation
# The authentication server, as the web process calls it to renew a token.
leaf auth "$cabinet" auth serverAuth DNS:auth
# OpenSearch uses one certificate for its address and between nodes, where it is a client too. opensearch.yml names the two
# subjects, CN=opensearch and CN=opensearch-admin, exactly.
leaf opensearch "$search" opensearch serverAuth,clientAuth DNS:opensearch,DNS:localhost
# The administrator of OpenSearch's security, a certificate and no password (init.sh alone has it).
leaf opensearch-admin "$search" opensearch-admin clientAuth
# Who asks the processing service, the gateway and the validation service (Tls:AllowedClients of each names them); the web process asks the authentication server with the same
# certificate (Authentication:Server:AllowedClients).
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
    # The cabinet takes a provider only by a name with a dot.
    leaf keycloak 1000:0 keycloak serverAuth DNS:keycloak.odc.test,DNS:keycloak
    # 911 is the account the directory's image runs as: nobody else reads its key.
    leaf directory 911:911 directory serverAuth DNS:directory.odc.test,DNS:directory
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

# ---- What the passwords are made with.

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

# service_accounts FOLDER ROLE: the passwords of a process for the broker and for Valkey.
service_accounts() {
    password "$1/Broker__Password"
    password "$work/valkey_password"
    # No tie-breaker key and no channel of the client library's own: the user may neither read keys nor leave the cabinet's
    # channels.
    printf 'valkey:6379,ssl=true,sslHost=valkey,abortConnect=false,configChannel=,tiebreaker=,user=odc_%s,password=%s' \
        "$2" "$(text "$work/valkey_password")" > "$1/Realtime__Redis__ConnectionString"
}

# The objects and the permissions the cabinet's broker client needs (docs/DEPLOYMENT.md). To bind its own queue a process
# needs "write" on the queue and "read" on the exchange, hence the signals in all three. A service declares nothing but queues
# of signals. The web process and the authentication server write pointers and can neither read nor delete them; the worker
# reads them and writes none.
#
# broker_definitions SECRETS FILE: the definitions with the hashes of the passwords in SECRETS/<role>/Broker__Password.
broker_definitions() {
    cat > "$2" << JSON
{
  "users": [
    { "name": "odc_auth", "password_hash": "$(broker_hash "$1/auth/Broker__Password")", "hashing_algorithm": "rabbit_password_hashing_sha256", "tags": [] },
    { "name": "odc_web", "password_hash": "$(broker_hash "$1/web/Broker__Password")", "hashing_algorithm": "rabbit_password_hashing_sha256", "tags": [] },
    { "name": "odc_worker", "password_hash": "$(broker_hash "$1/worker/Broker__Password")", "hashing_algorithm": "rabbit_password_hashing_sha256", "tags": [] }
  ],
  "vhosts": [ { "name": "odc" } ],
  "permissions": [
    {
      "user": "odc_auth", "vhost": "odc",
      "configure": "^odc\\\\.signals\\\\..*\$",
      "write": "^(odc\\\\.outbox|odc\\\\.signals(\\\\..*)?)\$",
      "read": "^odc\\\\.signals(\\\\..*)?\$"
    },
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
}

# Publish and subscribe on the channels that begin with the cabinet's prefix (Realtime:Redis:ChannelPrefix), and what a
# connection needs; no key, no pattern subscription, no other command.
#
# valkey_users SECRETS FILE: the users, with the hashes of the passwords in SECRETS/<role>/Realtime__Redis__ConnectionString.
valkey_users() {
    {
        echo "user default reset off"
        for role in auth web worker; do
            sed 's/^.*,password=//' "$1/$role/Realtime__Redis__ConnectionString" > "$work/valkey_password"
            printf 'user odc_%s reset on #%s &odc* -@all +hello +auth +ping +echo +info +client|id +client|setname +client|setinfo +publish +subscribe +unsubscribe\n' \
                "$role" "$(valkey_hash "$work/valkey_password")"
        done
    } > "$2"
}

# The public half of the key that signs the access tokens, for the web process: made again whenever it is missing.
public_key() {
    if [ ! -e tls/jwt-public-key.pem ]; then
        quiet openssl pkey -in secrets/auth/jwt-signing-key.pem -pubout -out "$work/jwt-public-key.pem"
        chmod 0444 "$work/jwt-public-key.pem"
        mv "$work/jwt-public-key.pem" tls/jwt-public-key.pem
        echo "Made: the public half of the token signing key."
    fi
}

# add_auth: gives a state made before the authentication server its secrets. The signing key only moves, so everybody stays
# signed in; the other passwords stay as they are. The folder secrets/auth comes last: cut off before it, a second run
# makes everything here again.
add_auth() {
    for file in web/jwt-signing-key.pem web/Broker__Password worker/Broker__Password \
        web/Realtime__Redis__ConnectionString worker/Realtime__Redis__ConnectionString; do
        if [ ! -s "secrets/$file" ]; then
            echo "secrets/$file is missing: restore the state folder from a copy. No password was changed." >&2
            exit 1
        fi
    done

    more="$work/more"
    mkdir "$more" "$more/auth" "$more/web" "$more/worker"
    cp secrets/web/jwt-signing-key.pem "$more/auth/jwt-signing-key.pem"
    service_accounts "$more/auth" auth
    for role in web worker; do
        cp "secrets/$role/Broker__Password" "secrets/$role/Realtime__Redis__ConnectionString" "$more/$role/"
    done

    broker_definitions "$more" "$work/definitions.json"
    valkey_users "$more" "$work/users.acl"
    give "$broker" "$work/definitions.json"
    give "$valkey" "$work/users.acl"
    give "$cabinet" "$more"/auth/*
    chmod 0755 "$more/auth"
    mv "$work/definitions.json" rabbitmq/definitions.json
    mv "$work/users.acl" valkey/users.acl
    mv "$more/auth" secrets/auth
    echo "Made: the accounts of the authentication server; the token signing key is its own now."
}

# The token of the Telegram bot, which the gateway alone holds: a file that is empty until the operator writes it, so that the
# container can be made. A state made before the gateway kept the token with the worker's secrets: it moves.
telegram_token() {
    former=secrets/worker/Notifications__Telegram__BotToken
    if [ ! -e secrets/gateway/telegram_token ]; then
        mkdir -p secrets/gateway
        chmod 0755 secrets/gateway
        if [ -s "$former" ]; then
            cp "$former" "$work/telegram_token"
            echo "Moved: the token of the Telegram bot, to secrets/gateway. Take compose.gateway.yaml and the profile \"gateway\" (docs/STACK.md)."
        else
            : > "$work/telegram_token"
        fi

        give "$cabinet" "$work/telegram_token"
        mv "$work/telegram_token" secrets/gateway/telegram_token
    fi

    # Also what a run cut off after the move left behind; a token written there later by mistake stays to be seen.
    if [ -e "$former" ] && { [ ! -s "$former" ] || [ "$(text "$former")" = "$(text secrets/gateway/telegram_token)" ]; }; then
        rm -f "$former"
    fi
}

# ---- The passwords, with everything that repeats them or their hashes: made together or not at all.
made=0
for part in secrets rabbitmq valkey; do
    if [ -e "$part" ]; then
        made=$((made + 1))
    fi
done

if [ "$made" -eq 3 ]; then
    if [ ! -d secrets/auth ]; then
        if [ "${ODC_ADD_AUTH:-}" != yes ]; then
            cat >&2 << 'STEPS'
This state was made before the authentication server had a container of its own (docs/STACK.md, «Оновлення стека»):
secrets/auth is missing and the token signing key still lies in secrets/web. In this order:
  1. docker compose run --rm migrate backup platform, then backup --all; copy the state folder elsewhere
  2. docker compose build
  3. docker compose down                                       (never with --volumes)
  4. docker compose run --rm --env ODC_ADD_AUTH=yes setup      (adds what is missing and moves the key)
  5. docker compose up --detach --wait
Nobody is signed out: the key stays the same. No password was changed.
STEPS
            exit 1
        fi

        add_auth
    fi

    # What a run cut off after the folder was in place left behind: only one process may hold the key.
    if [ -s secrets/auth/jwt-signing-key.pem ] && [ -e secrets/web/jwt-signing-key.pem ]; then
        rm -f secrets/web/jwt-signing-key.pem
    fi

    public_key
    telegram_token
    echo "The passwords exist already: left as they are."
    exit 0
elif [ "$made" -ne 0 ]; then
    echo "Only some of secrets, rabbitmq and valkey exist: a run was cut off. Before the stack ever ran delete them all and run this again; afterwards restore them from a copy." >&2
    exit 1
fi

new="$work/new"
mkdir "$new" "$new/secrets" "$new/secrets/shared" "$new/secrets/auth" "$new/secrets/web" "$new/secrets/worker" \
    "$new/secrets/db" "$new/secrets/logs" "$new/secrets/fluent-bit" "$new/rabbitmq" "$new/valkey"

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

# The key that signs the access tokens: the authentication server alone has it (the web process gets its public half below).
quiet openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$new/secrets/auth/jwt-signing-key.pem"

# What only the operator knows; empty until they write it. Only the worker has it (the token of a bot: telegram_token).
: > "$new/secrets/worker/Email__Password"

for role in auth web worker; do
    service_accounts "$new/secrets/$role" "$role"
done

broker_definitions "$new/secrets" "$new/rabbitmq/definitions.json"
valkey_users "$new/secrets" "$new/valkey/users.acl"

# OpenSearch: Fluent Bit writes as odc_ingest, a person reads as odc_reader, Dashboards itself is odc_dashboards. Nobody
# administers it with a password.
for name in IngestPassword ReaderPassword DashboardsPassword DashboardsCookiePassword; do
    password "$new/secrets/logs/OpenSearch__$name"
done

# The same password for its other reader, whose account in the container is another one.
cp "$new/secrets/logs/OpenSearch__IngestPassword" "$new/secrets/fluent-bit/OpenSearch__IngestPassword"

give "$database" "$new"/secrets/db/*
give "$cabinet" "$new"/secrets/shared/* "$new"/secrets/auth/* "$new"/secrets/web/* "$new"/secrets/worker/* "$new"/secrets/fluent-bit/*
give "$broker" "$new"/rabbitmq/*
give "$valkey" "$new"/valkey/*
give "$search" "$new"/secrets/logs/*
find "$new" -type d -exec chmod 0755 {} +

for part in secrets rabbitmq valkey; do
    mv "$new/$part" "$part"
done

public_key
telegram_token

echo "Made: the passwords, the connection strings, the Data Protection certificate and the token signing key."
echo "Keep a copy of this folder apart from the backups: without it neither the database nor the backups open."
