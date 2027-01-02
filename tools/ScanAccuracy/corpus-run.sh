#!/usr/bin/env bash
# Sends the scans of a collected corpus to the real processing service, as the worker would, and has Poppler read the text of
# every PDF as a reference for the cabinet's own reader. Several services run side by side (each reads one scan at a time,
# as in a deployment); a run goes on where the one before stopped.
#   corpus-run.sh <corpus folder> <out folder with the lists> [<services> = 4] [<part> = all|scans|check|full|texts]
# The parts: scans (scans.tsv -> ocr) and check (check.tsv -> ocr-check) read the first OCR_MAX_PAGES pages of a file (3; the
# header the cabinet sends for a card's proposals), full (scans-full.tsv -> ocr-full) reads what the service's own limits
# allow, as the worker does for the search, texts is Poppler's reference. OCR_MAX_PAGES=0 reads scans and check whole too.
# A whole reading goes as the cabinet's worker goes: part after part, each request beginning with the page the answer before
# named, up to OCR_FILE_PAGES pages of a file (300, Documents:Search:Recognition:MaxPages). Its status file holds a line a
# part ("<first page>\t<HTTP code>\t<seconds>"), its answers are <name>.<first page>.frame.
set -euo pipefail
corpus="$1"
out="$2"
services="${3:-4}"
part="${4:-all}"
d="$HOME/odc-ocr-run"
mkdir -p "$d" "$out/ocr" "$out/ocr-check" "$out/reference"
cd "$d"
if [ ! -f ca.crt ]; then
    openssl req -x509 -newkey rsa:2048 -nodes -days 30 -keyout ca.key -out ca.crt -subj "/CN=ocr run authority" \
        -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" 2>/dev/null
    for name in processing odc-worker; do
        if [ "$name" = processing ]; then usage=serverAuth; alt="DNS:processing,DNS:localhost"; else usage=clientAuth; alt="DNS:$name"; fi
        openssl req -newkey rsa:2048 -nodes -keyout "$name.key" -out "$name.csr" -subj "/CN=$name" 2>/dev/null
        printf 'basicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=%s\nsubjectAltName=%s\n' "$usage" "$alt" > "$name.ext"
        openssl x509 -req -in "$name.csr" -CA ca.crt -CAkey ca.key -CAcreateserial -days 30 -out "$name.crt" -extfile "$name.ext" 2>/dev/null
    done
    chmod 644 ./*.key ./*.crt
fi
pages=()
call() { curl -sS --http2 --cacert "$d/ca.crt" --cert "$d/odc-worker.crt" --key "$d/odc-worker.key" "$@"; }

# Starts the services that are not running yet: the stack's image with its own limits.
start() {
    for i in $(seq 1 "$services"); do
        if [ -z "$(docker ps -q -f "name=^odc-ocr-$i\$")" ]; then
            docker rm -f "odc-ocr-$i" >/dev/null 2>&1 || true
            docker run -d --name "odc-ocr-$i" --user 1654:1654 --init --memory 1g --cpus 2 --pids-limit 256 \
                --read-only --tmpfs /work:mode=0700,uid=1654,gid=1654,nosuid,nodev,size=256m --tmpfs /tmp:mode=1777,nosuid,nodev,size=16m \
                -p "127.0.0.1:$((8442 + i)):8443" \
                -e Tls__CertificatePath=/etc/odc/tls.crt -e Tls__KeyPath=/etc/odc/tls.key -e Tls__ClientAuthorityPath=/etc/odc/ca.crt \
                -e Tls__AllowedClients__0=odc-worker \
                -v "$d/processing.crt:/etc/odc/tls.crt:ro" -v "$d/processing.key:/etc/odc/tls.key:ro" -v "$d/ca.crt:/etc/odc/ca.crt:ro" \
                odc-processing:stack >/dev/null
        fi
    done
    for i in $(seq 1 "$services"); do
        for attempt in $(seq 1 45); do
            if call -o /dev/null -f "https://localhost:$((8442 + i))/health/live" 2>/dev/null; then break; fi
            sleep 2
            if [ "$attempt" = 45 ]; then echo "service $i did not come up"; docker logs --tail 30 "odc-ocr-$i" 2>&1 | cut -c1-300; exit 1; fi
        done
    done
}

# One file read whole, part after part.
#   whole <index> <name> <file> <folder of the answers>
whole() {
    local index="$1" name="$2" file="$3" to="$4" first=1 next answer most="${OCR_FILE_PAGES:-300}"
    : > "$to/$name.parts"
    while :; do
        for attempt in 1 2 3; do
            answer="$(call -o "$to/$name.$first.frame" -w '%{http_code}\t%{time_total}' --max-time 185 --data-binary "@$corpus/$file" \
                -H 'Content-Type: application/octet-stream' -H "ODC-First-Page: $first" -H "ODC-Max-Pages: $((most - first + 1))" \
                "https://localhost:$((8442 + index))/v1/recognitions" 2>/dev/null || echo "000	0")"
            if [ "${answer%%	*}" != 503 ] && [ "${answer%%	*}" != 000 ]; then break; fi
            sleep 5
        done
        printf '%s\t%s\n' "$first" "$answer" >> "$to/$name.parts"
        if [ "${answer%%	*}" != 200 ]; then break; fi
        next="$(od -An -tu4 --endian=big -j16 -N4 "$to/$name.$first.frame" | tr -d ' ')"
        if [ -z "$next" ] || [ "$next" -le "$first" ] || [ "$next" -gt "$most" ]; then break; fi
        first="$next"
    done
    mv "$to/$name.parts" "$to/$name.status"
}

# One service's share of a list: every line whose number gives its index, sent one after another.
#   worker <index> <list> <folder of the answers> [whole]
worker() {
    local index="$1" list="$2" to="$3" mode="${4:-first}" number=0 name file answer
    while IFS=$'\t' read -r name file; do
        number=$((number + 1))
        if [ $((number % services)) -ne $((index - 1)) ] || [ -s "$to/$name.status" ]; then continue; fi
        if [ "$mode" = whole ]; then whole "$index" "$name" "$file" "$to"; continue; fi
        # The cabinet waits 180 s for a scan (Documents:Search:Recognition:TimeoutSeconds); a busy service is asked again.
        for attempt in 1 2 3; do
            answer="$(call -o "$to/$name.frame" -w '%{http_code}\t%{time_total}' --max-time 185 --data-binary "@$corpus/$file" \
                -H 'Content-Type: application/octet-stream' "${pages[@]}" "https://localhost:$((8442 + index))/v1/recognitions" 2>/dev/null || echo "000	0")"
            if [ "${answer%%	*}" != 503 ] && [ "${answer%%	*}" != 000 ]; then break; fi
            sleep 5
        done
        printf '%s\n' "$answer" > "$to/$name.status"
    done < "$list"
}

# Sends a list through every service at once.
#   recognize <list> <folder of the answers> [whole]
recognize() {
    local list="$1" to="$2" mode="${3:-first}"
    [ -s "$list" ] || return 0
    start
    for i in $(seq 1 "$services"); do worker "$i" "$list" "$to" "$mode" & done
    wait
    echo "$(basename "$list"): $(find "$to" -name '*.status' | wc -l) answered of $(wc -l < "$list")"
}

mkdir -p "$out/ocr-full"
pages=(-H "ODC-Max-Pages: ${OCR_MAX_PAGES:-3}")
mode=first
if [ "${OCR_MAX_PAGES:-3}" = 0 ]; then mode=whole; fi
if [ "$part" = all ] || [ "$part" = scans ]; then recognize "$out/scans.tsv" "$out/ocr" "$mode"; fi
if [ "$part" = all ] || [ "$part" = check ]; then recognize "$out/check.tsv" "$out/ocr-check" "$mode"; fi
if [ "$part" = all ] || [ "$part" = full ]; then recognize "$out/scans-full.tsv" "$out/ocr-full" whole; fi

if [ "$part" = all ] || [ "$part" = texts ]; then
    # Poppler in the same image, with no network and nothing to write but the answers: strangers' files are read there alone.
    docker run --rm --network none --user "$(id -u):$(id -g)" --memory 1g --cpus 4 --pids-limit 256 --read-only \
        -v "$corpus:/in:ro" -v "$out:/out" --entrypoint /bin/sh odc-processing:stack -c '
        read_share() {
            number=0
            while IFS="$(printf "\t")" read -r name file; do
                number=$((number + 1))
                if [ $((number % 4)) -ne "$1" ] || [ -e "/out/reference/$name.txt" ]; then continue; fi
                timeout 60 pdftotext -enc UTF-8 -q "/in/$file" "/out/reference/$name.part" 2>/dev/null || : > "/out/reference/$name.part"
                mv "/out/reference/$name.part" "/out/reference/$name.txt"
            done < /out/texts.tsv
        }
        for share in 0 1 2 3; do read_share "$share" & done
        wait'
    echo "reference texts: $(find "$out/reference" -name '*.txt' | wc -l) of $(wc -l < "$out/texts.tsv")"
fi

if [ "$part" != texts ]; then
    for i in $(seq 1 "$services"); do
        echo "service $i: warnings and errors in its log: $(docker logs "odc-ocr-$i" 2>&1 | grep -ciE '"@l":"(Warning|Error)"' || true)"
        docker logs "odc-ocr-$i" > "$out/service-$i.log" 2>&1 || true
    done
fi
