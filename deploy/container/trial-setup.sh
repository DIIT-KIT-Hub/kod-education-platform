#!/bin/sh
# Makes the secrets of the trial in deploy/container/trial (ignored by git), once:
#
#   docker compose run --rm setup
#
# trial/db, trial/odc  the passwords of the database, the connection strings, the certificate of Data Protection
# trial/proxy          the certificate of the site, signed by a certification authority of this trial alone, whose key is
#                      thrown away; ca.pem is what the browser has to trust
# trial/maintenance    the switch of the proxy: a file maintenance.on here closes the site (docs/CONTAINERS.md)
#
# Nothing that exists is written again: the passwords would no longer open the database, nor the certificate the data. To
# renew the site's certificate (it lasts 397 days) or change ODC_HOST delete trial/proxy and run this again.
set -eu
umask 077

cd /work
host="${ODC_HOST:-}"
case "$host" in
    '' | .* | -* | *[!a-z0-9.-]*)
        echo "ODC_HOST must be a host name in lower case, without a port." >&2
        exit 2
        ;;
esac

# The accounts inside the images: the cabinet's and PostgreSQL's. nginx reads its key as root.
odc=1654
postgres=999

# A run that was killed left private keys and passwords in its working folder (review R8-E08).
rm -rf /work/.trial-new.*
# A signal ends the script by "exit", which runs the clean-up: a shell a signal ends by itself skips it.
work=''
trap 'if [ -n "$work" ]; then rm -rf "$work"; fi' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP
work="$(mktemp -d /work/.trial-new.XXXXXX)"
mkdir -p trial/maintenance
# The proxy's workers look into maintenance as the account nginx.
chmod 0755 trial trial/maintenance

# give OWNER FOLDER: the folder may be entered by all, each file read by its owner alone.
give() {
    chmod 0755 "$2"
    chmod 0400 "$2"/*
    chown "$1:$1" "$2"/* || echo "The owner of the files in $2 could not be set: on Linux the containers will not read them." >&2
}

if [ -e trial/db ] || [ -e trial/odc ]; then
    if [ ! -d trial/db ] || [ ! -d trial/odc ]; then
        echo "Only one of trial/db and trial/odc exists: a run was cut off. Delete both, and the volumes (docker compose down --volumes)." >&2
        exit 1
    fi

    echo "The passwords and the Data Protection certificate exist already: left as they are."
else
    mkdir "$work/db" "$work/odc"
    for name in superuser owner admin; do
        openssl rand -hex 32 | tr -d '\n' > "$work/db/${name}_password"
    done

    # The server is reached through its socket, which the two containers share: nothing crosses a network.
    server='Host=/run/postgresql;Port=5432'
    printf '%s;Database=odc;Username=odc;Password=%s' "$server" "$(cat "$work/db/owner_password")" > "$work/odc/ConnectionStrings__Database"
    printf '%s;Database=postgres;Username=odc_admin;Password=%s' "$server" "$(cat "$work/db/admin_password")" > "$work/odc/ConnectionStrings__Administration"

    openssl rand -hex 32 | tr -d '\n' > "$work/odc/DataProtection__CertificatePassword"
    openssl req -x509 -newkey rsa:3072 -noenc -sha256 -days 3650 -subj "/CN=ODC trial Data Protection" \
        -keyout "$work/dp.key" -out "$work/dp.crt"
    openssl pkcs12 -export -inkey "$work/dp.key" -in "$work/dp.crt" \
        -passout "file:$work/odc/DataProtection__CertificatePassword" -out "$work/odc/dataprotection.pfx"

    give "$postgres" "$work/db"
    give "$odc" "$work/odc"
    mv "$work/db" trial/db
    mv "$work/odc" trial/odc
    echo "Made: the passwords, the connection strings and the Data Protection certificate."
fi

if [ -e trial/proxy ]; then
    echo "The certificate of the site exists already: left as it is."
else
    mkdir "$work/proxy"
    # The authority may sign for this one name only, and its key goes away with the working folder.
    openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -days 397 -subj "/CN=ODC trial CA ($host)" \
        -addext "basicConstraints=critical,CA:TRUE,pathlen:0" -addext "keyUsage=critical,keyCertSign,cRLSign" \
        -addext "nameConstraints=critical,permitted;DNS:$host" \
        -keyout "$work/ca.key" -out "$work/proxy/ca.pem"
    openssl req -newkey ec -pkeyopt ec_paramgen_curve:P-256 -noenc -sha256 -subj "/CN=$host" \
        -keyout "$work/proxy/privkey.pem" -out "$work/site.csr"
    printf '%s\n' "basicConstraints=critical,CA:FALSE" "keyUsage=critical,digitalSignature" "extendedKeyUsage=serverAuth" \
        "subjectAltName=DNS:$host" "authorityKeyIdentifier=keyid" "subjectKeyIdentifier=hash" > "$work/site.ext"
    openssl x509 -req -in "$work/site.csr" -CA "$work/proxy/ca.pem" -CAkey "$work/ca.key" -set_serial "0x$(openssl rand -hex 16)" \
        -sha256 -days 397 -extfile "$work/site.ext" -out "$work/site.crt"
    cat "$work/site.crt" "$work/proxy/ca.pem" > "$work/proxy/fullchain.pem"
    give 0 "$work/proxy"
    chmod 0444 "$work/proxy/ca.pem"
    mv "$work/proxy" trial/proxy
    echo "Made: the certificate of https://$host. Let the browser trust deploy/container/trial/proxy/ca.pem."
fi
