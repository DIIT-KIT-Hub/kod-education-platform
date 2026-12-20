// Signs the sample files of the cabinet's tests in every format, type, level and algorithm of a qualified signature the
// cabinet offers, and appends a second signature of either algorithm to every cumulative one, with a qualified key
// through the IIT library the cabinet ships (src/ODC.Web/Native/iit/windows-x64, copied to %LOCALAPPDATA%/ODC/signer and
// loaded only when the copies match src/ODC.Web/Native/iit/manifest.json, as the server checks them). docs/signing-samples.md.
//
//   dotnet run --project tools/SampleSigner [-- <key file>]
//   dotnet run --project tools/SampleSigner -- --only CAdES_ [<key file>]   (only the samples whose name starts so)
//   dotnet run --project tools/SampleSigner -- --cades [<key file>]   (how the library appends to the CAdES samples)
//   dotnet run --project tools/SampleSigner -- --probe [part of a name …]   (no key: what the library reads of the samples)
//
// The key: the argument, else the only *.jks, *.pfx, *.p12, *.zs2 or Key-6.dat in Downloads. The password is typed
// here without echo and goes only to the library: never printed, logged or saved. The signatures replace the files of
// tests/Modules/ODC.Modules.Documents.UnitTests/Fixtures/signed (git-ignored: they name the signer); .report.txt there lists
// what was made and what the library refused.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using EUSignCP;
using static EUSignCP.IEUSignCP;

internal static class Program
{
    private static readonly string Repository = FindRepository();

    private static readonly string Fixtures = Path.Combine(Repository, "tests", "Modules", "ODC.Modules.Documents.UnitTests", "Fixtures");

    private static readonly string Output = Path.Combine(Fixtures, "signed");

    private static readonly string Work = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ODC", "signer");

    private static readonly (string Suffix, string Append, int Code)[] Algorithms =
    [
        (string.Empty, "+ДСТУ", EU_CTX_SIGN_ALGO_DSTU4145_WITH_DSTU7564),
        ("_ГОСТ", "+ГОСТ", EU_CTX_SIGN_ALGO_DSTU4145_WITH_GOST34311),
    ];

    private static readonly (string Name, int Value)[] CadesLevels =
    [
        ("CAdES-BES", 1), ("CAdES-T", 4), ("CAdES-C", 8), ("CAdES-XLong", 16), ("CAdES-XLong-CSK", 16 | 128),
    ];

    private static readonly (string Name, int Value)[] BaselineLevels =
    [
        ("B-B", 1), ("B-T", 4), ("B-LT", 16), ("B-LTA", 32),
    ];

    private static readonly List<string> Report = [];

    private static IntPtr _key;

    /// <summary>The library context the key was read in (the signature-level functions take it, not the key).</summary>
    private static IntPtr _context;

    /// <summary>The errors of the library that trying again does not help: damaged data, a bad key or password, an
    /// operation it does not support.</summary>
    private static readonly HashSet<int> Permanent = [0x21, 0x18, 0xFFFE];

    /// <summary>The prefix of the samples signed again (--only), or null for all of them.</summary>
    private static string _only;

    /// <summary>What the last signature needed (shown in the report).</summary>
    private static string Note;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            return Run(args);
        }
        finally
        {
            if (_key != IntPtr.Zero)
            {
                CtxFreePrivateKey(_key);
            }
        }
    }

    private static int Run(string[] args)
    {
        if (args is ["--probe", ..])
        {
            var probeModules = PrepareModules();
            NativeLibrary.SetDllImportResolver(typeof(Program).Assembly, (name, _, _) =>
                name.StartsWith("EUSignCP", StringComparison.OrdinalIgnoreCase) ? NativeLibrary.Load(Path.Combine(probeModules, "EUSignCP.dll")) : IntPtr.Zero);
            Start(JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Repository, "src", "ODC.Web", "wwwroot", "lib", "eusign", "data", "CAs.json"))).RootElement.EnumerateArray().ToList());
            Probe(args.Skip(1).ToArray());
            return 0;
        }

        // --cades: no new samples; the existing CAdES ones are used to find out why the library appends nothing to them.
        var diagnose = args is ["--cades", ..];
        if (diagnose)
        {
            args = args[1..];
        }

        // --only PREFIX: only the samples whose name starts with it are signed again; the others stay as they are.
        if (args is ["--only", var prefix, ..])
        {
            _only = prefix;
            args = args[2..];
        }

        var keyFile = args.Length > 0 ? args[0] : FindKey();
        if (keyFile is null || !File.Exists(keyFile))
        {
            Console.Error.WriteLine("Не знайдено файл ключа: передайте шлях до нього аргументом (dotnet run -- \"шлях\").");
            return 2;
        }

        Console.WriteLine($"Ключ: {Path.GetFileName(keyFile)}");
        var modules = PrepareModules();
        NativeLibrary.SetDllImportResolver(typeof(Program).Assembly, (name, _, _) =>
            name.StartsWith("EUSignCP", StringComparison.OrdinalIgnoreCase) ? NativeLibrary.Load(Path.Combine(modules, "EUSignCP.dll")) : IntPtr.Zero);

        var providers = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Repository, "src", "ODC.Web", "wwwroot", "lib", "eusign", "data", "CAs.json"))).RootElement.EnumerateArray().ToList();
        Start(providers);

        Console.Write("Пароль ключа (на екрані нічого не з'являється), потім Enter: ");
        var password = ReadPassword();
        Console.WriteLine();

        var issuer = ReadKey(File.ReadAllBytes(keyFile), keyFile, password, providers);
        password = null;
        if (issuer is null)
        {
            return 1;
        }

        var provider = providers.FirstOrDefault(p => p.GetProperty("issuerCNs").EnumerateArray().Any(i => i.GetString() == issuer));
        if (provider.ValueKind == JsonValueKind.Undefined)
        {
            Console.Error.WriteLine($"Надавача «{issuer}» немає у CAs.json: позначки часу й OCSP не налаштувати.");
            return 1;
        }

        Console.WriteLine($"Надавач: {issuer}");
        UseProvider(provider);

        if (diagnose)
        {
            DiagnoseCades();
            return 0;
        }

        Directory.CreateDirectory(Output);
        foreach (var old in Directory.EnumerateFiles(Output).Where(static o => _only is null || Path.GetFileName(o).StartsWith(_only, StringComparison.Ordinal)))
        {
            File.Delete(old);
        }

        SignEverything();

        File.WriteAllLines(Path.Combine(Output, _only is null ? ".report.txt" : $".report-{_only}.txt"), Report);
        var failed = Report.Count(static r => !r.StartsWith("OK", StringComparison.Ordinal));
        Console.WriteLine();
        Console.WriteLine($"Готово: {Report.Count - failed} підписів у {Output}, відмов бібліотеки: {failed} (див. {(_only is null ? ".report.txt" : $".report-{_only}.txt")}).");
        return 0;
    }

    /// <summary>Tries every way the library offers to add a signature to a CAdES one and prints what each answered.</summary>
    private static void DiagnoseCades()
    {
        var txt = Read("sample.txt");
        Check(CtxGetOwnCertificate(_key, EU_CERT_KEY_TYPE_DSTU4145, EU_KEY_USAGE_DIGITAL_SIGNATURE, out EU_CERT_INFO_EX _, out byte[] certificate));
        Console.WriteLine($"Сертифікат підписувача: {certificate.Length} B");
        foreach (var (suffix, _, algo) in Algorithms)
        {
            var hashAlgo = algo == EU_CTX_SIGN_ALGO_DSTU4145_WITH_GOST34311 ? EU_CTX_HASH_ALGO_GOST34311 : EU_CTX_HASH_ALGO_DSTU7564_256;
            Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, 1));
            foreach (var detached in new[] { true, false })
            {
                var name = $"CAdES_{(detached ? "detached" : "enveloped")}_CAdES-BES{suffix}";
                Console.WriteLine($"== {name}");
                var path = Path.Combine(Output, name + ".p7s");
                if (!File.Exists(path))
                {
                    Console.WriteLine("   немає файлу");
                    continue;
                }

                var previous = File.ReadAllBytes(path);
                var data = detached ? txt : null;
                Console.WriteLine($"   GetSignsCount: {Show(GetSignsCount(previous, out int count))} {count}");
                Console.WriteLine($"   CtxIsAlreadySigned: {Show(CtxIsAlreadySigned(_key, algo, previous, out bool already))} {already}");
                Console.WriteLine($"   CtxAppendSign: {Show(CtxAppendSign(_key, algo, data, previous, true, out byte[] _))}");

                // A signature without signers, then one signer, then the same signer again: tells whether appending
                // works at all and whether the library refuses a signer who already signed.
                var e = CtxCreateEmptySign(_context, algo, detached ? null : txt, null, out byte[] empty);
                Console.WriteLine($"   CtxCreateEmptySign: {Show(e)} {empty?.Length}");
                if (e == EU_ERROR_NONE)
                {
                    e = CtxAppendSign(_key, algo, data, empty, true, out byte[] one);
                    Console.WriteLine($"   CtxAppendSign до порожнього: {Show(e)} {one?.Length}");
                    if (e == EU_ERROR_NONE)
                    {
                        Console.WriteLine($"   CtxAppendSign ще раз: {Show(CtxAppendSign(_key, algo, data, one, true, out byte[] _))}");
                    }
                }

                // The signer made apart and added to the signature (the library's lower-level append).
                e = CtxHashData(_context, hashAlgo, certificate, txt, out byte[] hash);
                Console.WriteLine($"   CtxHashData: {Show(e)}");
                if (e == EU_ERROR_NONE)
                {
                    e = CtxCreateSigner(_key, algo, hash, out byte[] signer);
                    Console.WriteLine($"   CtxCreateSigner: {Show(e)} {signer?.Length}");
                    if (e == EU_ERROR_NONE)
                    {
                        e = CtxAppendSigner(_context, algo, signer, certificate, previous, out byte[] appended);
                        Console.WriteLine($"   CtxAppendSigner: {Show(e)} {appended?.Length}");
                        if (e == EU_ERROR_NONE)
                        {
                            Console.WriteLine($"   GetSignsCount після: {Show(GetSignsCount(appended, out int after))} {after}");
                        }
                    }
                }
            }
        }
    }

    private static string Show(int error) => error == EU_ERROR_NONE ? "OK" : Describe(error);

    private static void Probe(string[] patterns)
    {
        var files = Directory.EnumerateFiles(Output).Where(f => patterns.Length == 0 || patterns.Any(p => Path.GetFileName(f).Contains(p, StringComparison.Ordinal))).Order();
        foreach (var path in files)
        {
            var bytes = File.ReadAllBytes(path);
            var name = Path.GetFileName(path);
            if (name.EndsWith(".xml", StringComparison.Ordinal))
            {
                var e = XAdESGetSignsCount(bytes, out int count);
                XAdESGetType(bytes, out EU_XADES_TYPE type);
                Console.WriteLine($"{name}: count {count} ({e:X}) type {type}");
                for (var i = 0; i < count; i++)
                {
                    e = XAdESGetSignReferences(i, bytes, out string[] refs);
                    Console.WriteLine($"  [{i}] refs ({e:X}): {string.Join(" | ", (refs ?? []).Select(static r => "'" + r + "'"))}");
                    foreach (var r in refs ?? [])
                    {
                        e = XAdESGetReference(bytes, r, out byte[] data);
                        Console.WriteLine($"    ref '{r}' ({e:X}) {data?.Length} bytes: {Snippet(data)}");
                    }

                    e = XAdESGetSignerInfo(i, bytes, out EU_CERT_INFO_EX info, out byte[] cert);
                    Console.WriteLine($"    signer ({e:X}) {info.serial} cert {cert?.Length}");
                    var others = (refs ?? []).Where(static r => r.Length > 0 && !r.StartsWith('#')).ToArray();
                    var sample = others.Select(static r => File.Exists(Path.Combine(Fixtures, r)) ? File.ReadAllBytes(Path.Combine(Fixtures, r)) : Read("sample.txt")).ToArray();
                    e = XAdESVerifyData(others.Length > 0 ? others : null, others.Length > 0 ? sample : null, i, bytes, out EU_SIGN_INFO signInfo);
                    Console.WriteLine($"    verify ({e:X}) {(e == 0 ? signInfo.serial : Describe(e))}");
                }
            }
            else if (name.EndsWith(".asics", StringComparison.Ordinal) || name.EndsWith(".asice", StringComparison.Ordinal))
            {
                var e = ASiCGetSignsCount(bytes, out int count);
                ASiCGetASiCType(bytes, out EU_ASIC_TYPE type);
                ASiCGetSignType(bytes, out EU_ASIC_SIGN_TYPE signType);
                Console.WriteLine($"{name}: count {count} ({e:X}) {type} {signType}");
                for (var i = 0; i < count; i++)
                {
                    e = ASiCGetSignReferences(i, bytes, out string[] refs);
                    ASiCIsAllContentCovered(i, bytes, out bool covered);
                    Console.WriteLine($"  [{i}] refs ({e:X}) covered {covered}: {string.Join(" | ", refs ?? [])}");
                    foreach (var r in refs ?? [])
                    {
                        e = ASiCGetReference(bytes, r, out byte[] data);
                        Console.WriteLine($"    ref '{r}' ({e:X}) {data?.Length} bytes");
                    }

                    e = ASiCGetSignerInfo(i, bytes, out EU_CERT_INFO_EX info, out byte[] cert);
                    Console.WriteLine($"    signer ({e:X}) {info.serial}");
                    e = ASiCVerifyData(i, bytes, out EU_SIGN_INFO signInfo);
                    Console.WriteLine($"    verify ({e:X}) {(e == 0 ? signInfo.serial : Describe(e))}");
                }
            }
        }
    }

    private static string Snippet(byte[] data) => data is null ? "-" : Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 120)).ReplaceLineEndings(" ");

    private static void SignEverything()
    {
        var txt = Read("sample.txt");
        var txt2 = Read("sample-2.txt");
        var pdf = Read("sample.pdf");
        var xml = Read("sample.xml");

        foreach (var (suffix, _, algo) in Algorithms)
        {
            // CAdES: detached and enveloped, every level.
            foreach (var (level, value) in CadesLevels)
            {
                foreach (var detached in new[] { true, false })
                {
                    var name = $"CAdES_{(detached ? "detached" : "enveloped")}_{level}{suffix}";
                    var signed = Make(name, ".p7s", () =>
                    {
                        Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, value));
                        Check(CtxSignData(_key, algo, txt, detached, true, out byte[] sign));
                        return sign;
                    });
                    AppendEach(name, ".p7s", signed, a =>
                    {
                        // As the cabinet's worker appends (another person's signature): CtxAppendSign.
                        Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, value));
                        var error = CtxAppendSign(_key, a, detached ? txt : null, signed, true, out byte[] sign);
                        if (error == EU_ERROR_NONE)
                        {
                            Note = "CtxAppendSign";
                            return sign;
                        }

                        // The library's CtxAppendSign refuses a signer the signature already holds (CtxIsAlreadySigned),
                        // and the samples have one key: the second signature is made apart and added with the
                        // library's lower-level functions, the same CMS a second person's CtxAppendSign makes.
                        Check(CtxIsAlreadySigned(_key, a, signed, out bool already));
                        if (!already)
                        {
                            Check(error);
                        }

                        Note = $"той самий підписант: CtxCreateSigner + CtxAppendSigner (CtxAppendSign: {Describe(error)})";
                        return AppendSameSigner(a, value, txt, signed);
                    });
                }
            }

            // XAdES: detached (one file and two) and enveloped (the signature inside an XML document), every level.
            // XAdES has no append. (Enveloping — the data inside the signature — fails in the library for a file
            // that is no XML, so the cabinet does not offer it.)
            foreach (var (level, value) in BaselineLevels)
            {
                var xades = (EU_XADES_SIGN_LEVEL)value;
                Make($"XAdES_detached_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.DETACHED, xades, ("sample.txt", txt)));
                Make($"XAdES_detached-2_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.DETACHED, xades, ("sample.txt", txt), ("sample-2.txt", txt2)));
                Make($"XAdES_enveloped_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.ENVELOPED, xades, ("sample.xml", xml)));
            }

            // PAdES: every level, and a second signature on each.
            foreach (var (level, value) in BaselineLevels)
            {
                var name = $"PAdES_-_PAdES-{level}{suffix}";
                var signed = Make(name, ".pdf", () =>
                {
                    Check(CtxPDFSignData(_key, algo, pdf, (EU_PADES_SIGN_LEVEL)value, out byte[] sign));
                    return sign;
                });
                AppendEach(name, ".pdf", signed, a =>
                {
                    Check(CtxPDFSignData(_key, a, signed, (EU_PADES_SIGN_LEVEL)value, out byte[] sign));
                    return sign;
                });
            }

            // ASiC-S and ASiC-E with CAdES or XAdES inside, every level: a container of one file (ASiC-E with a
            // second signature appended: the library appends nothing to ASiC-S), and ASiC-E of two files as the
            // signing tool makes it (no append: the cabinet appends only to a document).
            foreach (var (type, extension, files, many, append) in new[]
            {
                (EU_ASIC_TYPE.S, ".asics", new[] { ("sample.txt", txt) }, string.Empty, false),
                (EU_ASIC_TYPE.E, ".asice", new[] { ("sample.txt", txt) }, "-1", true),
                (EU_ASIC_TYPE.E, ".asice", new[] { ("sample.txt", txt), ("sample-2.txt", txt2) }, string.Empty, false),
            })
            {
                var names = files.Select(static f => f.Item1).ToArray();
                var data = files.Select(static f => f.Item2).ToArray();
                var levels = CadesLevels.Select(l => (EU_ASIC_SIGN_TYPE.CADES, "CAdES", l.Name, l.Value))
                    .Concat(BaselineLevels.Select(l => (EU_ASIC_SIGN_TYPE.XADES, "XAdES", "XAdES-" + l.Name, l.Value)));
                foreach (var (inside, insideName, level, value) in levels)
                {
                    var name = $"ASiC-{type}_{insideName}{many}_{level}{suffix}";
                    var signed = Make(name, extension, () =>
                    {
                        if (inside == EU_ASIC_SIGN_TYPE.CADES)
                        {
                            Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, value));
                        }

                        Check(CtxASiCSignData(_key, algo, type, inside, value, names, data, out byte[] sign));
                        return sign;
                    });
                    AppendEach(name, extension, append ? signed : null, a =>
                    {
                        if (inside == EU_ASIC_SIGN_TYPE.CADES)
                        {
                            Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, value));
                        }

                        Check(CtxASiCAppendSign(_key, a, type, inside, value, names, signed, out byte[] sign));
                        return sign;
                    });
                }
            }
        }
    }

    private static byte[] Xades(int algo, EU_XADES_TYPE type, EU_XADES_SIGN_LEVEL level, params (string Name, byte[] Data)[] files)
    {
        Check(CtxXAdESSignData(_key, algo, type, level, files.Select(static f => f.Name).ToArray(), files.Select(static f => f.Data).ToArray(), out byte[] sign));
        return sign;
    }

    /// <summary>Appends a second signature with each algorithm to a signed file (nothing when the first failed).</summary>
    /// <summary>Adds a second signature of the samples' only signer to a CAdES signature: the signer made by the key,
    /// its validation data for the level, then the signer added to the signature.</summary>
    private static byte[] AppendSameSigner(int algo, int level, byte[] data, byte[] previous)
    {
        Check(CtxGetOwnCertificate(_key, EU_CERT_KEY_TYPE_DSTU4145, EU_KEY_USAGE_DIGITAL_SIGNATURE, out EU_CERT_INFO_EX _, out byte[] certificate));
        var hashAlgo = algo == EU_CTX_SIGN_ALGO_DSTU4145_WITH_GOST34311 ? EU_CTX_HASH_ALGO_GOST34311 : EU_CTX_HASH_ALGO_DSTU7564_256;
        Check(CtxHashData(_context, hashAlgo, certificate, data, out byte[] hash));
        Check(CtxCreateSigner(_key, algo, hash, out byte[] signer));
        if (level != 1)
        {
            Check(AppendValidationDataToSignerEx(signer, certificate, level, out signer));
        }

        Check(CtxAppendSigner(_context, algo, signer, certificate, previous, out byte[] sign));
        return sign;
    }

    private static void AppendEach(string name, string extension, byte[] signed, Func<int, byte[]> append)
    {
        if (signed is null)
        {
            return;
        }

        foreach (var (_, suffix, algo) in Algorithms)
        {
            Make(name + suffix, extension, () => append(algo));
        }
    }

    /// <summary>Signs one sample: a failure of the network (OCSP, time-stamps) is tried again, three times in all.</summary>
    private static byte[] Make(string name, string extension, Func<byte[]> sign)
    {
        if (_only is not null && !name.StartsWith(_only, StringComparison.Ordinal))
        {
            var kept = Path.Combine(Output, name + extension);
            return File.Exists(kept) ? File.ReadAllBytes(kept) : null;
        }

        Console.Write($"{name,-48} ");
        for (var attempt = 1; ; attempt++)
        {
            Note = null;
            try
            {
                var bytes = sign();
                File.WriteAllBytes(Path.Combine(Output, name + extension), bytes);
                Report.Add($"OK    {name}{extension} ({bytes.Length} B){(Note is null ? string.Empty : " " + Note)}");
                Console.WriteLine(Note is null ? "OK" : $"OK ({Note})");
                return bytes;
            }
            catch (LibraryException e) when (attempt < 3 && !Permanent.Contains(e.Code))
            {
                Console.Write($"[{e.Message}; ще раз] ");
                System.Threading.Thread.Sleep(TimeSpan.FromSeconds(5 * attempt));
            }
            catch (LibraryException e)
            {
                Report.Add($"ERROR {name}: {e.Message}");
                Console.WriteLine($"помилка: {e.Message}");
                return null;
            }
        }
    }

    private static void Start(List<JsonElement> providers)
    {
        var settings = Path.Combine(Work, "settings");
        Directory.CreateDirectory(settings);
        Check(SetSettingsFilePath(Path.Combine(settings, "settings.ini")));
        Check(Initialize());
        SetUIMode(false);
        Check(SetRuntimeParameter(EU_SAVE_SETTINGS_PARAMETER, 0));
        Check(SetRuntimeParameter(EU_UI_MODE_PARAMETER, 0));
        Check(SetRuntimeParameter("ConnectionsTimeout", 60000));

        var store = Path.Combine(Work, "store");
        if (Directory.Exists(store))
        {
            Directory.Delete(store, true);
        }

        Directory.CreateDirectory(store);
        Check(SetFileStoreSettings(store, false, true, false, false, false, true, 3600));
        Check(SetProxySettings(false, true, string.Empty, string.Empty, string.Empty, string.Empty, false));
        Check(SetModeSettings(false));
        Check(SetTSPSettings(false, string.Empty, string.Empty));
        Check(SetOCSPSettings(true, true, string.Empty, "80"));
        Check(SetCMPSettings(false, string.Empty, string.Empty, string.Empty));
        Check(SetLDAPSettings(false, string.Empty, string.Empty, true, string.Empty, string.Empty));
        Check(SetOCSPAccessInfoModeSettings(true));
        foreach (var provider in providers)
        {
            foreach (var issuer in provider.GetProperty("issuerCNs").EnumerateArray())
            {
                Check(SetOCSPAccessInfoSettings(issuer.GetString(), Text(provider, "ocspAccessPointAddress"), Text(provider, "ocspAccessPointPort", "80")));
            }
        }

        Check(SaveCertificates(File.ReadAllBytes(Path.Combine(Repository, "src", "ODC.Web", "wwwroot", "lib", "eusign", "data", "CACertificates.p7b"))));
    }

    private static void UseProvider(JsonElement provider)
    {
        Check(SetTSPSettings(true, Text(provider, "tspAddress"), Text(provider, "tspAddressPort", "80")));
        Check(SetOCSPSettings(true, true, Text(provider, "ocspAccessPointAddress"), Text(provider, "ocspAccessPointPort", "80")));
        var cmp = Text(provider, "cmpAddress");
        Check(SetCMPSettings(cmp.Length > 0, cmp, "80", string.Empty));
    }

    /// <summary>Reads the key (a JKS container's key with its certificates, else the file itself; certificates by CMP
    /// when the key carries none) and returns the issuer of its certificate, or null after printing why it failed.</summary>
    private static string ReadKey(byte[] key, string file, string password, List<JsonElement> providers)
    {
        if (file.EndsWith(".jks", StringComparison.OrdinalIgnoreCase))
        {
            if (EnumJKSPrivateKeys(key, 0, out string alias) != EU_ERROR_NONE
                || GetJKSPrivateKey(key, alias, out byte[] privateKey, out byte[][] certificates) != EU_ERROR_NONE)
            {
                Console.Error.WriteLine("Контейнер JKS не прочитано.");
                return null;
            }

            foreach (var certificate in certificates ?? [])
            {
                SaveCertificate(certificate);
            }

            key = privateKey;
        }

        Check(CtxCreate(out var context));
        _context = context;
        var error = CtxReadPrivateKeyBinary(context, key, password, out _key, out EU_CERT_OWNER_INFO owner);
        if (error == EU_ERROR_CERT_NOT_FOUND)
        {
            var servers = providers.Select(p => Text(p, "cmpAddress")).Where(static a => a.Length > 0).Distinct().ToArray();
            if (GetKeyInfoBinary(key, password, out byte[] info) == EU_ERROR_NONE
                && GetCertificatesByKeyInfo(info, servers, servers.Select(static _ => "80").ToArray(), out byte[] found) == EU_ERROR_NONE)
            {
                SaveCertificates(found);
                error = CtxReadPrivateKeyBinary(context, key, password, out _key, out owner);
            }
        }

        if (error != EU_ERROR_NONE)
        {
            _key = IntPtr.Zero;
            Console.Error.WriteLine($"Ключ не прочитано: {Describe(error)}");
            return null;
        }

        return owner.issuerCN;
    }

    /// <summary>Copies the modules of the library into the tool's own folder and checks the copies against the manifest
    /// the server checks (src/ODC.Web/Native/iit/manifest.json, embedded: IitManifest), with the server's own comparison:
    /// exactly the listed files, each with its SHA-256, nothing missing or added. Nothing is loaded otherwise. The
    /// trust list the tool reads (wwwroot/lib/eusign/data) is checked against the browser group the same way.</summary>
    private static string PrepareModules()
    {
        var source = Path.Combine(Repository, "src", "ODC.Web", "Native", "iit", "windows-x64");
        var target = Path.Combine(Work, "iit");
        if (Directory.Exists(target))
        {
            Directory.Delete(target, true);
        }

        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if (!ODC.Modules.Documents.Signing.Services.IitManifest.IsWrittenByLibrary("windows-x64", Path.GetFileName(file)))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            }
        }

        // The copies are what gets loaded, so the copies are checked (a file changed between the check and the load
        // would otherwise pass).
        Require("windows-x64", target);
        Require(ODC.Modules.Documents.Signing.Services.IitManifest.Browser, Path.Combine(Repository, "src", "ODC.Web", "wwwroot", "lib", "eusign"));
        return target;
    }

    /// <summary>Stops the tool when a folder is not exactly the checked release of a group of the manifest.</summary>
    private static void Require(string group, string folder)
    {
        var problems = ODC.Modules.Documents.Signing.Services.IitManifest.Shipped.Compare(group, folder);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"{folder} is not the release of the IIT library the cabinet checked ({group}: {string.Join("; ", problems)}); "
                + "src/ODC.Web/Native/iit/README.md describes a new release.");
        }
    }

    /// <summary>The repository: the folder above the tool that holds the solution.</summary>
    private static string FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "OrganizationalDocumentsCabinet.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Run the tool from the repository (dotnet run --project tools/SampleSigner).");
    }

    private static string FindKey()
    {
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var keys = Directory.EnumerateFiles(downloads)
            .Where(static f => f.EndsWith(".jks", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".p12", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".zs2", StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(f).Equals("Key-6.dat", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return keys.Count == 1 ? keys[0] : null;
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected)
        {
            return Console.In.ReadLine() ?? string.Empty;
        }

        var password = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                return password.ToString();
            }

            // Nothing goes to the screen, not even an asterisk per character (review R6-Q05): the length of a password
            // is part of what an onlooker or a screen recording must not learn.
            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }

    private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Fixtures, name));

    private static string Text(JsonElement element, string name, string fallback = "")
        => element.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text ? text : fallback;

    private static void Check(int error)
    {
        if (error != EU_ERROR_NONE)
        {
            throw new LibraryException(Describe(error), error);
        }
    }

    private static string Describe(int error) => $"0x{error:X} {GetErrorLangDesc(error, EU_LANG.UA)}";

    /// <summary>An error of the library with its code.</summary>
    private sealed class LibraryException(string message, int code) : Exception(message)
    {
        /// <summary>Gets the library's error code.</summary>
        public int Code => code;
    }
}
