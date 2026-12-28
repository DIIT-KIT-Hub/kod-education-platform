#!/bin/bash
# Build a throwaway CMS SignedData (opaque, DER), and a copy with trailing bytes. For S9-01.
set -eu
out=/root/pen-state/w4b/out
mkdir -p "$out"
cd "$out"
# throwaway self-signed key+cert (not the national algorithms; .NET-readable ECDSA/RSA). Serial carries a fake TIN serialNumber.
openssl req -x509 -newkey rsa:2048 -nodes -keyout k.pem -out c.pem -days 2 \
  -subj "/CN=W4B Throwaway/serialNumber=TINUA-0000000000" >/dev/null 2>&1
printf 'w4b signed content' > content.bin
# opaque (content embedded), DER
openssl cms -sign -binary -in content.bin -signer c.pem -inkey k.pem -outform DER -nodetach -out cms.der >/dev/null 2>&1
# copy with a tail appended after the one CMS object
cp cms.der cms-tail.der
printf 'TRAILING-BYTES-AFTER-CMS-OBJECT-0123456789' >> cms-tail.der
ls -l cms.der cms-tail.der
echo "sizes: $(stat -c%s cms.der) $(stat -c%s cms-tail.der)"
rm -f k.pem   # keep nothing that could sign again
