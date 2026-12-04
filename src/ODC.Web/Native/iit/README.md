# IIT signing library (server side)

The 64-bit modules of «ІІТ Користувач ЦСК» for C# (EUSignCP-CS, release 20260824) from the vendor's site
(`https://iit.com.ua/download/EUSignCP-CS-20260824.zip`, SHA-256
`b383e9811d59414a21c47dab9b1bc6c0225b8ef5978065b3ce3e1b6352bc7304`): `Modules/Windows/64` → `windows-x64`,
`Modules/Linux/64` → `linux-x64`. IIT allows using them in the project. The Windows modules carry the vendor's
Authenticode signature (AT "IIT"), all but `KM.PKCS11.dll` (it serves hardware keys, which the server never opens).
The unsigned module and the unsigned trust list bundle (`wwwroot/lib/eusign/data/CACertificates.p7b`) are accepted as
they are: IIT is the official supplier of the software and both come from its site (decided 2026-12-04; not a finding).

`ODC.Web.csproj` copies the modules of the target platform to `iit/` next to the app; `Features/Signing/IitLibrary`
binds the few functions the server needs to verify ДСТУ 4145 signatures. `linux-x64/ospus.ini` is an empty settings
file of the library's registry emulation, shipped so the library never has to create one in the read-only image.

A new release: replace both folders with the new archive's modules (keep the empty `ospus.ini`), update the release and
hash above, build, and sign a test document with a real key: its card must say «Перевірено сервером».
