#!/usr/bin/env bash
# Tries other settings of Tesseract on the test set, with the programs of the service's own image.
#   try.sh <folder with in/> <name of the try> <pattern of the files> <arguments of tesseract ...>
set -euo pipefail
set="$1"; name="$2"; pattern="$3"; shift 3
mkdir -p "$set/$name"
docker run --rm --user 1654:1654 --memory 1g --cpus 2 --network none -e OMP_THREAD_LIMIT=1 \
    -v "$set/in:/in:ro" -v "$set/$name:/out" --tmpfs /work:mode=1777,size=256m --entrypoint /bin/bash odc-processing:stack -c '
        pattern="$1"; shift
        : > /out/results.tsv
        for file in /in/$pattern; do
            case "$file" in *.txt|*.pdf) continue;; esac
            base="$(basename "$file")"
            if tesseract "$file" /work/page "$@" >/dev/null 2>&1; then status=200; cp /work/page.txt "/out/$base.plain"; else status=500; fi
            printf "%s\t%s\t0\n" "$base" "$status" >> /out/results.tsv
        done
        wc -l < /out/results.tsv' -- "$pattern" "$@"
