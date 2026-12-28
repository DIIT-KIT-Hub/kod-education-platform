#!/bin/bash
# Inspect the mail pickup folder read-only; mask addresses and never print codes.
dir=${1:-/var/lib/odc/mail}
echo "dir=$dir  exists=$([ -d "$dir" ] && echo yes || echo no)"
ls -lt "$dir" 2>/dev/null | head -6
echo "--- newest 6 .eml (time | To masked | Subject) ---"
for f in $(ls -t "$dir"/*.eml 2>/dev/null | head -6); do
  to=$(grep -i '^To:' "$f" | head -1 | sed -E 's/([^@<]*)@/<masked>@/')
  subj=$(grep -i '^Subject:' "$f" | head -1 | cut -c1-40)
  dt=$(stat -c '%y' "$f" | cut -c1-19)
  echo "$dt | $to | $subj"
done
