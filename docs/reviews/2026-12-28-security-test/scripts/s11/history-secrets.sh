#!/bin/bash
# Secret shapes in the whole history of the repository. Prints commit, path and kind only, never the matched value.
cd /c/Users/USER/Documents/kod-education-platform || exit 1
scan() { # kind, regex
  git log --all -G"$2" --format='@%h' --name-only -- . ':!*.lock.json' ':!*pnpm-lock.yaml' ':!*.wasm' | awk -v k="$1" '/^@/{c=$0;next} NF{print k, $0}' | sort | uniq -c
}
echo "== history"
scan private-key-block '-----BEGIN ([A-Z0-9]+ )*PRIVATE KEY-----'
scan aws 'AKIA[0-9A-Z]{16}'
scan github '(ghp|gho|ghs)_[A-Za-z0-9]{36}|github_pat_[A-Za-z0-9_]{40}'
scan google 'AIza[0-9A-Za-z_-]{35}'
scan telegram '[^0-9][0-9]{8,10}:AA[A-Za-z0-9_-]{33}'
scan slack 'xox[abp]-[A-Za-z0-9-]{20}'
echo "== json/config password values in history (paths, length of the value)"
for c in $(git log --all --format=%h -G'"[A-Za-z]*(Password|Secret|ApiKey|Token)"[ ]*:[ ]*"[^"]+"' -- '*.json' '*.config' '*.xml' '*.yml' '*.yaml'); do
  git show --format= -U0 "$c" -- '*.json' '*.config' '*.xml' '*.yml' '*.yaml' 2>/dev/null |
  awk '/^\+\+\+ /{f=substr($2,3)} /^\+/{ if (match($0,/"[A-Za-z_]*(Password|Secret|ApiKey|Token)"[ ]*:[ ]*"[^"]+"/)) { s=substr($0,RSTART,RLENGTH); k=s; sub(/"[ ]*:.*/,"",k); sub(/^[^:]*:[ ]*"/,"",s); print f, k "\"", "length", length(s)-1 } }'
done | grep -v locales | sort | uniq -c | sort -rn | head -40
echo "== connection strings in history (paths; length of the password)"
for c in $(git log --all --format=%h -i -G'(password|pwd)=[^;"$<{ ]{3,}' -- '*.json' '*.config' '*.cs' '*.yml' '*.md' '*.ps1' '*.sh'); do
  git show --format= -U0 "$c" -- '*.json' '*.config' '*.cs' '*.yml' '*.md' '*.ps1' '*.sh' 2>/dev/null |
  awk 'BEGIN{IGNORECASE=1} /^\+\+\+ /{f=substr($2,3)} /^\+/{ if (match($0,/(password|pwd)=[^;"$<{ ]+/)) print f, "length", RLENGTH }'
done | sort | uniq -c | sort -rn | grep -vE ' tests/' | head -40
