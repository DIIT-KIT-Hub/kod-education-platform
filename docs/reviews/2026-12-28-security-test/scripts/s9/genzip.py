#!/usr/bin/env python3
# S9 — generate malformed ASiC/ZIP containers. Run in WSL: python3 genzip.py OUTDIR
import sys, os, zipfile, io, struct
out = sys.argv[1]
os.makedirs(out, exist_ok=True)

def w(name, data):
    with open(os.path.join(out, name), 'wb') as f:
        f.write(data)
    print(name, len(data))

# 1. Zip bomb: one entry that inflates to 300 MB (declared uncompressed 300 MB) — SafeZip must refuse by declared size.
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_DEFLATED) as z:
    z.writestr('mimetype', 'application/vnd.etsi.asic-e+zip')
    zi = zipfile.ZipInfo('big.bin')
    zi.compress_type = zipfile.ZIP_DEFLATED
    z.writestr(zi, b'\x00' * (300 * 1024 * 1024))
w('zipbomb_big.asice', buf.getvalue())

# 2. Nested zip bomb-ish: many medium entries so declared total > 50MB.
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_DEFLATED) as z:
    z.writestr('mimetype', 'application/vnd.etsi.asic-e+zip')
    for i in range(60):
        z.writestr(f'f{i}.bin', b'\x00' * (1024 * 1024))  # 60 MB declared total
w('zip_total.asice', buf.getvalue())

# 3. 101 small entries (over MaxEntries 100).
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_STORED) as z:
    for i in range(101):
        z.writestr(f'e{i}.txt', b'x')
w('zip_manyentries.asice', buf.getvalue())

# 4. Duplicate entry names.
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_STORED) as z:
    z.writestr('META-INF/signatures.xml', b'<a/>')
    z.writestr('META-INF/signatures.xml', b'<b/>')
    z.writestr('doc.txt', b'hello')
w('zip_dupnames.asice', buf.getvalue())

# 5. Path traversal / absolute / NUL names.
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_STORED) as z:
    z.writestr('../../etc/evil.txt', b'x')
    z.writestr('mimetype', 'application/vnd.etsi.asic-e+zip')
w('zip_traversal.asice', buf.getvalue())

# 6. A real-looking but incomplete ASiC: a CAdES signature entry that is garbage.
buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_STORED) as z:
    z.writestr('mimetype', 'application/vnd.etsi.asic-e+zip')
    z.writestr('doc.txt', b'contract')
    z.writestr('META-INF/signature001.p7s', b'\x30\x80\x00\x00')
w('zip_badsig.asice', buf.getvalue())

print('done')
