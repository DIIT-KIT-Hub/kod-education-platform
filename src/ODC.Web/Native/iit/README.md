# IIT signing library (server side)

The 64-bit modules of «ІІТ Користувач ЦСК» for C# (EUSignCP-CS, release 20260824) from the vendor's site
(`https://iit.com.ua/download/EUSignCP-CS-20260824.zip`, SHA-256
`b383e9811d59414a21c47dab9b1bc6c0225b8ef5978065b3ce3e1b6352bc7304`): `Modules/Windows/64` → `windows-x64`,
`Modules/Linux/64` → `linux-x64`, without the drivers of hardware keys (below). Whether IIT permits this use is not confirmed in the repository
(`THIRD-PARTY-NOTICES.md`, "The IIT signing library"; review L45). The Windows modules carry the vendor's
Authenticode signature (AT "IIT"). The unsigned trust list bundle (`wwwroot/lib/eusign/data/CACertificates.p7b`) is
accepted as it is: IIT is the official supplier and it comes from its site (decided 2026-12-04; not a finding).

**Hardware keys: later.** The cabinet will support them (the owner's decision of 2026-12-20), but not yet: IIT licenses
signing with hardware keys (tokens, smart cards, ID cards, the network crypto module Гряда-301) apart, for a fee. Until the
owner has that license and starts the work, the cabinet signs with file keys and ships nothing that serves the others
(the decision of 2026-12-18): no EndUser library of the browser, and of the archive's modules not the drivers
`km.eka1c.so`, `km.ekc1.so`, `km.ncmg301.so`, `km.pkcs11.so` (Windows: `KM.EKeyAlmaz1C`, `KM.EKeyCrystal1`,
`KM.EPassport`, `KM.IDCard`, `KM.NCMGryada301`, `KM.PKCS11`, `KM.TCTEllipseSCard`) nor the modules only they load
(`ekc1.so`, `ncmg301.so`, `nchcp.so`; `EPCP`, `ISCP`, `NCHostCP`, `NCMGryada301`). The main module (`EUSignCP.dll`,
`euscp.so`) names none of them; it takes the drivers it finds beside it. `provenance.json` lists them as `leftOut` and
`IitManifestTests` fails when one comes back.

`ODC.Web.csproj` copies the modules of the target platform to `iit/` next to the app (`IitModules.targets`, which also removes
a module an earlier version left in the output or the publish folder: the server loads the library only from a folder
with exactly the modules of the manifest);
`ODC.Modules.Documents/Signing/Services/IitLibrary` binds the few functions the server needs to verify ДСТУ 4145
signatures, and `IitSignInfo` mirrors the vendor's packed `EU_SIGN_INFO` (164 bytes on x64: `IitSignInfoLayoutTests` pins
its size and offsets, as the vendor's C# binding `Usage/EUSignCP.cs` reads them). Terms of use: `THIRD-PARTY-NOTICES.md`. `linux-x64/ospus.ini` is an empty settings
file of the library's registry emulation, shipped so the library never has to create one in the read-only image. No
other settings file is shipped (the vendor's `osplm.ini` turned off the revocation lists and pointed at the vendor's
folders): the server names a settings file of its own per process under `Signing:Iit:StorePath` before it initializes the
library and sets everything there itself — its certificate store with the trust list's CA certificates only, no
revocation lists, OCSP of the signer's provider when `Signing:CheckRevocation` is on (anything but a good status is
refused). `IitManifestTests` fails when another `*.ini` comes back or `ospus.ini` is not empty.

On Linux the modules load each other from the folder `LD_LIBRARY_PATH` names (`libosi.so`, `euscp.so` and the
others read it), so the service, CI and a developer's runs set it to the `iit/` folder (`docs/DEPLOYMENT.md`); a failed
start says so in its log when the variable does not name that folder.

## The manifest

`manifest.json` pins the SHA-256 of every file the cabinet ships of the library: the browser library and its bundled
trust list (`browser`: `wwwroot/lib/eusign`) and the modules of each platform (`linux-x64`, `windows-x64`). It is
embedded into the Documents module. At start the server refuses to load native modules whose folder is not exactly the
release (a module missing, changed or added: `/health/ready` degraded, every ДСТУ signature refused with 503
`signature_unverifiable`), and checks the files it gives to browsers (`SigningLibraryIntegrity`: an error in the log and
a degraded readiness on a difference). The client builds the same hashes of the browser group into the signing worker,
which loads each script only after its SHA-256 matched. The files the native library writes into its own folder
at run time are neither listed nor compared: its settings (`*.ini`) and the tables of
the ДСТУ 4145 curves it caches (`*.cap`), which the server removes before it loads the library, so it reads back no
table it did not compute itself. `IitManifestTests` fails
when the manifest and the files differ.

A new release: replace both folders with the new archive's modules (without the drivers of hardware keys; keep the empty `ospus.ini`), update the release and
hash above and the archive in `provenance.json` (below), rewrite the manifest (`ODC_UPDATE_IIT_MANIFEST=1 dotnet test tests/Modules/ODC.Modules.Documents.UnitTests -c Lead --no-build --
--filter-class ODC.Modules.Documents.UnitTests.Signing.IitManifestTests`, then build again so the server, the client and
`tools/SampleSigner` embed it), review the diff of `manifest.json` (git shows it as text: `.gitattributes`) and sign a test document with a real key: its card must say «Перевірено
сервером». A new browser library is the same: replace `wwwroot/lib/eusign`, rewrite the manifest, rebuild the client.

## Provenance

`provenance.json` records where every file comes from, and `node tools/IitProvenance/verify.mjs` checks it.

### The browser files

IIT publishes no JavaScript distribution (its site has the installers of «ІІТ Користувач ЦСК» and the C# archive
above; integrators get EUSignCP-JS on request from supp@iit.org.ua). The browser files the cabinet ships come
from the public ID.GOV.UA sign widget v20260209, recorded on 2026-12-11 (review R7-V06): three scripts cut unchanged
from its worker:

| Source | Size | SHA-256 | Gives |
| --- | --- | --- | --- |
| `https://id.gov.ua/sign-widget/v20260209/js/euscp.worker.ex.js` (Last-Modified 2026-08-31 09:41 GMT) | 16 735 569 | `03f983d9d5c6b20fde103c45b5a5d6be21fcda0aed6eaa3d091e9354183d1231` | `euscpt.js`, `euscpm.js`, `euscp.ex.js` (EUSignCP-JS): each part of the worker from the comment `//./src/ExtLibrary/euscp/<name>` to the next one, the line break after the comment dropped, CR LF as LF |

The trust list's fallback (`data/CAs.json`, `data/CACertificates.p7b`) is IIT's
(`https://iit.com.ua/download/productfiles/…`; the same bytes on 2026-12-11); the server replaces it with the list it
downloads and its operator approves.

### The native modules

The 27 modules of `linux-x64` and `windows-x64` are the files of those names in the vendor's archive named at the top
(review R7-Z02; compared on 2026-12-15, all the same bytes). `provenance.json` names the archive with its size and
SHA-256, the folder of each group and the files of those folders that are not shipped (`osplm.ini` and the drivers of hardware keys).

### The check

`node tools/IitProvenance/verify.mjs` downloads the widget's worker and the archive, some 70 MB (nothing is written;
`--save DIR` keeps them in a new folder, `--from DIR` reads them from one), checks their size and SHA-256, rebuilds the
three scripts, takes every native module out of the archive and compares each with `manifest.json` and the shipped file; a
module the archive does not hold and a file of its folders nobody named fail too. Nothing downloaded is run. `--data`
also compares the trust list's fallback with IIT's copy (information only). It exits 0 when every file matches, 1 on a
difference, 2 when a source cannot be read; the workflow `iit-provenance.yml` runs it on every change of these files.
It says where the files come from, not that the vendor's software is sound. A new release: record its sources or archive
in `provenance.json` (or the copy IIT gives integrators, with its archive's name and SHA-256), rewrite the manifest and
run the tool.

Every file the browser runs is pinned (review R6-Q03/Q05): the worker loads exactly the three scripts of the group
(`euscp.ex.js` is asm.js: no `.wasm` or `.mem` file beside it) and runs them from `blob:` addresses of the checked
bytes. The library is given no address to load anything from: it gets the trust list as data, from `/api/v1/eusign/providers` and `/certificates`, and the
browser checks each file against the SHA-256 the server sends as its entity tag before it hands it over
(`shared/signing/trustList.ts`, review R6-V02). The `data/` files of the group are the server's fallback, checked by the
server (`SigningLibraryIntegrity`), never fetched by a browser.

## The server's library and the network

The server's library runs **offline** (review R3-V04): `Start` turns off OCSP and every download, and a signature is
verified with the certificates of its own store (the trust list's CA certificates) only. The library would connect by
itself to whichever address it is given or finds in a certificate, outside the relay's checks, so it goes online only
for a revocation check (`Signing:CheckRevocation`), one call under the gate, and only when every server that call may
ask — the issuer's OCSP access point of the trust list and the OCSP addresses in the certificate's
`authorityInfoAccess` — is a plain host name with a dot (`IitSignatureVerifier.AccessPoint`: letters, digits, dots and
dashes, a path of plain characters, a port number apart; no scheme, credentials, port in the address, query or space;
entries of `CAs.json` that are not are left out and logged) whose every address, resolved within
`Signing:ProxyTimeoutSeconds`, is public (`PublicAddresses`). Otherwise the status counts as unknown (400
`certificate_status_unknown`). Right after the call it is offline again; a failure to switch drops the library.

**One exception the library makes by itself** (found on 2026-12-28 by sending its requests to a local port): an XML signature
without validation data — XAdES B-B and B-T, in an ASiC container too — makes it ask the OCSP server of the signer's CA
although the offline mode is on, OCSP is off and no revocation list is used, and it asks **before** it compares the value: a
changed signature gives 0x0051 ("Error at an attempt to get status of certificate by OCSP protocol") while the server is
silent, 0x0023 ("Wrong signature") once it answers. No setting tried turned that off. So:

- such a signature reaches the library only when none of the servers it may ask leads to an internal address
  (`IitSignatureVerifier.MayBeAskedAsync`);
- an error about the status during the check of the value means "not verified" (503 `signature_unverifiable`), never
  "verified, status unknown" (`ValueOutcome`): an import took a signature for a confirmed one of other bytes before;
- while a provider's OCSP server is down, XAdES signatures of its keys at these two levels cannot be verified here.

## The ДСТУ sample

`DstuSampleTests` verifies a real ДСТУ 4145 signature the whole way the server does (the CMS, the certificate with its
taxpayer number, the IIT library with the bundled trust list). It is skipped until the sample exists. To make it once,
with a qualified key of a provider on the trust list (a person's key whose certificate carries a РНОКПП):

1. Sign `tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/dstu-sample.txt` as it is (do not open and save it: the bytes
   must not change) with the cabinet's file signing tool (or «ІІТ Користувач ЦСК»): format CAdES, detached signature,
   level CAdES-BES or CAdES-T, the key's ДСТУ 4145 signing key.
2. Save the signature next to it as `dstu-sample.txt.p7s`. Any other document works too: save it there as
   `dstu-sample.<extension>` and its signature as `dstu-sample.<extension>.p7s` (the test takes the first such pair).
3. Run `dotnet test tests/Modules/ODC.Modules.Documents.UnitTests -c Lead --no-build -- --filter-class ODC.Modules.Documents.UnitTests.Signing.DstuSampleTests`:
   it must pass, not skip.

The signature carries the signer's certificate — the name and the РНОКПП — so git ignores `Fixtures/signed/`
and `Fixtures/dstu-sample.*` but `dstu-sample.txt`: the open sample stays on the machines that run
the test, and goes into git only inside that archive (`node tools/SigningSamples/archive.mjs pack`, with the samples of
`tools/SampleSigner`; `docs/signing-samples.md`, sections 7 and 8). CI unpacks it only in a run of a protected branch, with
the secret `SIGNING_SAMPLES_KEY` of the environment `signing-samples`: there the test must pass, and a run without the
secret fails. Every other run skips the test; a repository secret of that name fails it.
