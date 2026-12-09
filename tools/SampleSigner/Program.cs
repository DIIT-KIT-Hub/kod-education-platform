// Signs the sample files of the cabinet's tests in every format, type, level and algorithm Дія offers, and appends a
// second signature of either algorithm to every cumulative one, with a qualified key through the IIT library the
// cabinet ships (src/ODC.Web/Native/iit/windows-x64, copied to %LOCALAPPDATA%/ODC/signer). docs/signing-samples.md.
//
//   dotnet run --project tools/SampleSigner [-- <key file>]
//
// The key: the argument, else the only *.jks, *.pfx, *.p12, *.zs2 or Key-6.dat in Downloads. The password is typed
// here without echo and goes only to the library: never printed, logged or saved. The signatures replace the files of
// tests/ODC.UnitTests/Modules/Documents/Fixtures/signed (git-ignored: they name the signer); .report.txt there lists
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

    private static readonly string Fixtures = Path.Combine(Repository, "tests", "ODC.UnitTests", "Modules", "Documents", "Fixtures");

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

        Console.Write("Пароль ключа (замість символів — зірочки), потім Enter: ");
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

        Directory.CreateDirectory(Output);
        foreach (var old in Directory.EnumerateFiles(Output))
        {
            File.Delete(old);
        }

        SignEverything();

        File.WriteAllLines(Path.Combine(Output, ".report.txt"), Report);
        var failed = Report.Count(static r => !r.StartsWith("OK", StringComparison.Ordinal));
        Console.WriteLine();
        Console.WriteLine($"Готово: {Report.Count - failed} підписів у {Output}, відмов бібліотеки: {failed} (див. .report.txt).");
        return 0;
    }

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
                        Check(SetRuntimeParameter(EU_SIGN_TYPE_PARAMETER, value));
                        Check(CtxAppendSign(_key, a, detached ? txt : null, signed, true, out byte[] sign));
                        return sign;
                    });
                }
            }

            // XAdES: detached (one file and two), enveloping, enveloped (an XML document, and a text file to see
            // what the library does with it), every level. XAdES has no append.
            foreach (var (level, value) in BaselineLevels)
            {
                var xades = (EU_XADES_SIGN_LEVEL)value;
                Make($"XAdES_detached_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.DETACHED, xades, ("sample.txt", txt)));
                Make($"XAdES_detached-2_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.DETACHED, xades, ("sample.txt", txt), ("sample-2.txt", txt2)));
                Make($"XAdES_enveloping_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.ENVELOPING, xades, ("sample.txt", txt)));
                Make($"XAdES_enveloped_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.ENVELOPED, xades, ("sample.xml", xml)));
                Make($"XAdES_enveloped-txt_XAdES-{level}{suffix}", ".xml", () => Xades(algo, EU_XADES_TYPE.ENVELOPED, xades, ("sample.txt", txt)));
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

            // ASiC-S and ASiC-E with CAdES or XAdES inside, every level: a document's container (one file) with a
            // second signature appended, and ASiC-E of two files as the signing tool makes it (no append: the
            // cabinet appends only to a document).
            foreach (var (type, extension, files, many, append) in new[]
            {
                (EU_ASIC_TYPE.S, ".asics", new[] { ("sample.txt", txt) }, string.Empty, true),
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

    private static byte[] Make(string name, string extension, Func<byte[]> sign)
    {
        Console.Write($"{name,-48} ");
        try
        {
            var bytes = sign();
            File.WriteAllBytes(Path.Combine(Output, name + extension), bytes);
            Report.Add($"OK    {name}{extension} ({bytes.Length} B)");
            Console.WriteLine("OK");
            return bytes;
        }
        catch (LibraryException e)
        {
            Report.Add($"ERROR {name}: {e.Message}");
            Console.WriteLine($"помилка: {e.Message}");
            return null;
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
            if (!file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && !file.EndsWith(".cap", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }
        }

        return target;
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

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
                Console.Write('*');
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
            throw new LibraryException(Describe(error));
        }
    }

    private static string Describe(int error) => $"0x{error:X} {GetErrorLangDesc(error, EU_LANG.UA)}";

    private sealed class LibraryException(string message) : Exception(message);
}
