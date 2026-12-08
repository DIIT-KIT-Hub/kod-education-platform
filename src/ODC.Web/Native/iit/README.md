# IIT signing library (server side)

The 64-bit modules of «ІІТ Користувач ЦСК» for C# (EUSignCP-CS, release 20260824) from the vendor's site
(`https://iit.com.ua/download/EUSignCP-CS-20260824.zip`, SHA-256
`b383e9811d59414a21c47dab9b1bc6c0225b8ef5978065b3ce3e1b6352bc7304`): `Modules/Windows/64` → `windows-x64`,
`Modules/Linux/64` → `linux-x64`. IIT allows using them in the project. The Windows modules carry the vendor's
Authenticode signature (AT "IIT"), all but `KM.PKCS11.dll` (it serves hardware keys, which the server never opens).
The unsigned module and the unsigned trust list bundle (`wwwroot/lib/eusign/data/CACertificates.p7b`) are accepted as
they are: IIT is the official supplier of the software and both come from its site (decided 2026-12-04; not a finding).

`ODC.Web.csproj` copies the modules of the target platform to `iit/` next to the app;
`ODC.Modules.Documents/Signing/Services/IitLibrary` binds the few functions the server needs to verify ДСТУ 4145
signatures, and `IitSignInfo` mirrors the vendor's packed `EU_SIGN_INFO` (164 bytes on x64: `IitSignInfoLayoutTests` pins
its size and offsets, as the vendor's C# binding `Usage/EUSignCP.cs` reads them). Terms of use: `THIRD-PARTY-NOTICES.md`. `linux-x64/ospus.ini` is an empty settings
file of the library's registry emulation, shipped so the library never has to create one in the read-only image.

## The manifest

`manifest.json` pins the SHA-256 of every file the cabinet ships of the library: the browser library and its bundled
trust list (`browser`: `wwwroot/lib/eusign`) and the modules of each platform (`linux-x64`, `windows-x64`). It is
embedded into the Documents module. At start the server refuses to load native modules whose folder is not exactly the
release (a module missing, changed or added: `/health/ready` degraded, every ДСТУ signature refused with 503
`signature_unverifiable`), and checks the files it gives to browsers (`SigningLibraryIntegrity`: an error in the log and
a degraded readiness on a difference). The client builds the same hashes of the browser group into the signing worker,
which loads each script only after its SHA-256 matched. The files the native library writes into its own folder
at run time are neither listed nor compared: its settings (`*.ini`, e.g. `osplm.ini` and `ospus.ini`) and the tables of
the ДСТУ 4145 curves it caches (`*.cap`), which the server removes before it loads the library, so it reads back no
table it did not compute itself. `IitManifestTests` fails
when the manifest and the files differ.

A new release: replace both folders with the new archive's modules (keep the empty `ospus.ini`), update the release and
hash above, rewrite the manifest (`ODC_UPDATE_IIT_MANIFEST=1 dotnet test tests/ODC.UnitTests -c Lead --no-build --
--filter-class ODC.UnitTests.Modules.Documents.IitManifestTests`, then build again so the server and the client embed
it), review the diff of `manifest.json` and sign a test document with a real key: its card must say «Перевірено
сервером». A new browser library is the same: replace `wwwroot/lib/eusign`, rewrite the manifest, rebuild the client.

## The ДСТУ sample

`DstuSampleTests` verifies a real ДСТУ 4145 signature the whole way the server does (the CMS, the certificate with its
taxpayer number, the IIT library with the bundled trust list). It is skipped until the sample exists. To make it once,
with a qualified key of a provider on the trust list (a person's key whose certificate carries a РНОКПП):

1. Sign `tests/ODC.UnitTests/Modules/Documents/Fixtures/dstu-sample.txt` as it is (do not open and save it: the bytes
   must not change) with the cabinet's file signing tool (or «ІІТ Користувач ЦСК»): format CAdES, detached signature,
   level B-B or B-T, the key's ДСТУ 4145 signing key.
2. Save the signature next to it as `dstu-sample.txt.p7s`. Any other document works too: save it there as
   `dstu-sample.<extension>` and its signature as `dstu-sample.<extension>.p7s` (the test takes the first such pair).
3. Run `dotnet test tests/ODC.UnitTests -c Lead --no-build -- --filter-class ODC.UnitTests.Modules.Documents.DstuSampleTests`:
   it must pass, not skip.

The signature carries the signer's certificate — the name and the РНОКПП — so git ignores everything in `Fixtures`
but `dstu-sample.txt`: the sample stays on the machines that run the test, and CI skips it.
