#!/bin/bash
# Copies the repository's own test files into the state folder, where the probes read them (/state/fx).
R=/mnt/c/Users/USER/Documents/kod-education-platform/tests
F=/root/pen-state/s3b/fx
S="$R/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed"
mkdir -p "$F"
cp "$R"/fixtures/processing/* "$F/"
find "$R/fixtures/pdf-parity" -name '*.pdf' -exec cp {} "$F/" \;
cp "$S/ASiC-E_CAdES-1_CAdES-BES.asice" "$F/cades.asice"
cp "$S/ASiC-E_XAdES_XAdES-B-B.asice" "$F/xades.asice"
cp "$S/ASiC-S_XAdES_XAdES-B-B.asics" "$F/xades.asics"
ls "$S" | grep -viE '\.asic[es]$' | sed -n '1~6p'
first=$(ls "$S" | grep -i '\.pdf$' | head -1); [ -n "$first" ] && cp "$S/$first" "$F/pades.pdf"
first=$(ls "$S" | grep -i '\.p7s$' | head -1); [ -n "$first" ] && cp "$S/$first" "$F/cades.p7s"
first=$(ls "$S" | grep -i '\.xml$' | head -1); [ -n "$first" ] && cp "$S/$first" "$F/xades.xml"
ls -la "$F"
