#!/usr/bin/env bash
# Sends every scan of the test set to the real processing service (the stack's image, mutual TLS, its own limits) and keeps
# what it answers. The certificates are made for this run alone and removed with its folder.
#   run.sh <folder with in/>
set -euo pipefail
set="$1"
d="$HOME/odc-ocr-run"
mkdir -p "$d" "$set/out"
cd "$d"
if [ ! -f ca.crt ]; then
    openssl req -x509 -newkey rsa:2048 -nodes -days 3 -keyout ca.key -out ca.crt -subj "/CN=ocr run authority" \
        -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" 2>/dev/null
    for name in processing odc-worker; do
        if [ "$name" = processing ]; then usage=serverAuth; alt="DNS:processing,DNS:localhost"; else usage=clientAuth; alt="DNS:$name"; fi
        openssl req -newkey rsa:2048 -nodes -keyout "$name.key" -out "$name.csr" -subj "/CN=$name" 2>/dev/null
        printf 'basicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=%s\nsubjectAltName=%s\n' "$usage" "$alt" > "$name.ext"
        openssl x509 -req -in "$name.csr" -CA ca.crt -CAkey ca.key -CAcreateserial -days 3 -out "$name.crt" -extfile "$name.ext" 2>/dev/null
    done
    chmod 644 ./*.key ./*.crt
fi
docker rm -f odc-ocr-processing >/dev/null 2>&1 || true
docker run -d --name odc-ocr-processing --user 1654:1654 --init --memory 1g --cpus 2 --pids-limit 256 \
    --read-only --tmpfs /work:mode=0700,uid=1654,gid=1654,nosuid,nodev,size=256m --tmpfs /tmp:mode=1777,nosuid,nodev,size=16m \
    -p 127.0.0.1:8443:8443 \
    -e Tls__CertificatePath=/etc/odc/tls.crt -e Tls__KeyPath=/etc/odc/tls.key -e Tls__ClientAuthorityPath=/etc/odc/ca.crt \
    -e Tls__AllowedClients__0=odc-worker \
    -v "$d/processing.crt:/etc/odc/tls.crt:ro" -v "$d/processing.key:/etc/odc/tls.key:ro" -v "$d/ca.crt:/etc/odc/ca.crt:ro" \
    odc-processing:stack >/dev/null
call() { curl -sS --http2 --cacert ca.crt --cert odc-worker.crt --key odc-worker.key "$@"; }
for i in $(seq 1 45); do
    if call -o /dev/null -f https://localhost:8443/health/live 2>/dev/null; then echo "service is up after $((i * 2)) s"; break; fi
    sleep 2
    if [ "$i" = 45 ]; then echo "service did not come up"; docker logs --tail 30 odc-ocr-processing 2>&1 | cut -c1-300; exit 1; fi
done
docker exec odc-ocr-processing tesseract --version 2>&1 | head -2
docker image inspect odc-processing:stack --format 'image built {{.Created}}'
: > "$set/out/results.tsv"
for file in "$set"/in/*.png "$set"/in/*.jpg "$set"/in/*.pdf; do
    name="$(basename "$file")"
    answer="$(call -o "$set/out/$name.frame" -w '%{http_code}\t%{time_total}' --data-binary "@$file" -H 'Content-Type: application/octet-stream' https://localhost:8443/v1/recognitions || echo "000	0")"
    printf '%s\t%s\n' "$name" "$answer" >> "$set/out/results.tsv"
done
echo "sent $(wc -l < "$set/out/results.tsv") files; statuses: $(cut -f2 "$set/out/results.tsv" | sort | uniq -c | tr '\n' ' ')"
echo "warnings and errors in the service's log: $(docker logs odc-ocr-processing 2>&1 | grep -ciE '"@l":"(Warning|Error)"' || true)"
docker rm -f odc-ocr-processing >/dev/null
