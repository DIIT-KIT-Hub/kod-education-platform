#!/usr/bin/env bash
# S9 — generate signed-elsewhere files for the document-import reader.
# Output goes to $1 (a directory). Uses throwaway keys; nothing here is secret.
set -u
OUT="${1:?usage: gen.sh OUTDIR}"
mkdir -p "$OUT"
cd "$OUT" || exit 1

log(){ printf '[gen] %s\n' "$*"; }

# ---- A self-signed signer certificate carrying a famous-looking name + TINUA ----
mkqc() { # make a cert: $1 name tag, $2 CN, $3 serialNumber(RDN), $4 extra ext file
  openssl req -x509 -newkey rsa:2048 -keyout "$1.key" -out "$1.crt" -days 400 -nodes \
    -subj "/CN=$2/serialNumber=$3/O=Impostor Bank JSC" \
    -addext "keyUsage=critical,digitalSignature,nonRepudiation" >/dev/null 2>&1
}

# Honest baseline: a person cert with a valid-looking taxpayer number (10 digits, check-digit computed below is fake but TaxNumber.IsValid checks it; we use a known-valid demo number 3000055555 style)
mkqc person "Петренко Іван Миколайович" "TINUA-3000055555"
mkqc seal   "Impostor Bank JSC" "TINUA-3000055555"

# content documents
printf 'Contract body S9 %s\n' "$(date +%s)" > doc.txt
printf '%%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%%%EOF\n' > doc.pdf

# 1. Enveloped CAdES (content inside) — importable, verdict should be Indeterminate/UnknownIssuer
openssl cms -sign -cades -binary -in doc.txt -signer person.crt -inkey person.key \
  -outform DER -nodetach -out env_cades.p7s >/dev/null 2>&1 && log "env_cades.p7s $(stat -c%s env_cades.p7s)"

# 2. Detached CAdES (needs the original beside it)
openssl cms -sign -cades -binary -in doc.txt -signer person.crt -inkey person.key \
  -outform DER -out det_cades.p7s >/dev/null 2>&1 && log "det_cades.p7s $(stat -c%s det_cades.p7s)"

# 3. Detached CAdES but over OTHER bytes (honesty: must be Invalid when paired with doc.txt)
printf 'DIFFERENT bytes\n' > other.txt
openssl cms -sign -cades -binary -in other.txt -signer person.crt -inkey person.key \
  -outform DER -out det_other.p7s >/dev/null 2>&1 && log "det_other.p7s $(stat -c%s det_other.p7s)"

# 4. Enveloped CAdES WITHOUT -cades (no signing-certificate-v2) -> should be signature_invalid (Misnamed)
openssl cms -sign -binary -in doc.txt -signer person.crt -inkey person.key \
  -outform DER -nodetach -out env_nocades.p7s >/dev/null 2>&1 && log "env_nocades.p7s $(stat -c%s env_nocades.p7s)"

# 5. Two signers in one CMS (same key twice) enveloped — CountRefusal / signature_signers behaviour
openssl cms -sign -cades -binary -in doc.txt -signer person.crt -inkey person.key \
  -outform DER -nodetach -out env_cades_1.p7s >/dev/null 2>&1
# resign the existing CMS to add a second signer
openssl cms -resign -cades -binary -in env_cades_1.p7s -inform DER -signer seal.crt -inkey seal.key \
  -outform DER -out env_two.p7s >/dev/null 2>&1 && log "env_two.p7s $(stat -c%s env_two.p7s)"

log "done"
ls -la "$OUT"
