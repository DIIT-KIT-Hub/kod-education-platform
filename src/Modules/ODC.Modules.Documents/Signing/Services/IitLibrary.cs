using System.Runtime.InteropServices;
using System.Text;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The few functions of the IIT signing library ("ІІТ Користувач ЦСК", <c>EUSignCP.dll</c> on Windows,
/// <c>euscp.so</c> on Linux, the official C# distribution EUSignCP-CS) the server needs to verify signatures: settings,
/// the certificate store, the verification of a detached signature and the status of a certificate by OCSP. Loaded at
/// run time from the folder of <see cref="IitOptions.LibraryPath"/>; our own minimal binding instead of the vendor's
/// 40 000-line wrapper. XML signatures (XAdES) are verified by the same library (<see cref="VerifyXades"/>). The library keeps global state and is not thread-safe: <see cref="IitSignatureVerifier"/>
/// calls it under one lock. Strings are windows-1251, a DWORD is a C <c>unsigned long</c> (<see cref="CULong"/>), and
/// the structures are packed (64-bit processes only; <see cref="IitSignInfo"/>).
/// </summary>
#pragma warning disable S6640 // The vendor's library is native: its functions take pointers.
internal sealed unsafe class IitLibrary
#pragma warning restore S6640
{
    /// <summary>
    /// No error.
    /// </summary>
    public const int ErrorNone = 0x0000;

    /// <summary>
    /// The data (the signature or a certificate in it) cannot be parsed.
    /// </summary>
    public const int ErrorMalformed = 0x0021;

    /// <summary>
    /// The signature does not match.
    /// </summary>
    public const int ErrorBadSignature = 0x0023;

    /// <summary>
    /// A bad certificate.
    /// </summary>
    public const int ErrorBadCertificate = 0x0032;

    /// <summary>
    /// A certificate (the signer's or one of its chain) is not in the store.
    /// </summary>
    public const int ErrorCertificateNotFound = 0x0033;

    /// <summary>
    /// The certificate was not in force at the time.
    /// </summary>
    public const int ErrorInvalidCertificateTime = 0x0034;

    /// <summary>
    /// The certificate is on a revocation list.
    /// </summary>
    public const int ErrorCertificateInCrl = 0x0035;

    /// <summary>
    /// The OCSP server says the certificate is revoked or blocked.
    /// </summary>
    public const int ErrorCertificateBadByOcsp = 0x0053;

    /// <summary>
    /// The English language of the library's error descriptions.
    /// </summary>
    private const uint EnglishLanguage = 3;

    /// <summary>
    /// The text encoding of the library.
    /// </summary>
    private static readonly Encoding Cp1251 = CreateEncoding();

    /// <summary>
    /// EUSetSettingsFilePath.
    /// </summary>
    private readonly delegate* unmanaged<byte*, CULong> _setSettingsFilePath;

    /// <summary>
    /// EUInitialize.
    /// </summary>
    private readonly delegate* unmanaged<CULong> _initialize;

    /// <summary>
    /// EUSetUIMode.
    /// </summary>
    private readonly delegate* unmanaged<int, void> _setUiMode;

    /// <summary>
    /// EUSetRuntimeParameter.
    /// </summary>
    private readonly delegate* unmanaged<byte*, void*, CULong, CULong> _setRuntimeParameter;

    /// <summary>
    /// EUSetFileStoreSettings.
    /// </summary>
    private readonly delegate* unmanaged<byte*, int, int, int, int, int, int, CULong, CULong> _setFileStoreSettings;

    /// <summary>
    /// EUSetProxySettings.
    /// </summary>
    private readonly delegate* unmanaged<int, int, byte*, byte*, byte*, byte*, int, CULong> _setProxySettings;

    /// <summary>
    /// EUSetOCSPSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, int, byte*, byte*, CULong> _setOcspSettings;

    /// <summary>
    /// EUSetTSPSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, byte*, byte*, CULong> _setTspSettings;

    /// <summary>
    /// EUSetLDAPSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, byte*, byte*, int, byte*, byte*, CULong> _setLdapSettings;

    /// <summary>
    /// EUSetCMPSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, byte*, byte*, byte*, CULong> _setCmpSettings;

    /// <summary>
    /// EUSetModeSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, CULong> _setModeSettings;

    /// <summary>
    /// EUSetOCSPAccessInfoModeSettings.
    /// </summary>
    private readonly delegate* unmanaged<int, CULong> _setOcspAccessInfoModeSettings;

    /// <summary>
    /// EUSetOCSPAccessInfoSettings.
    /// </summary>
    private readonly delegate* unmanaged<byte*, byte*, byte*, CULong> _setOcspAccessInfoSettings;

    /// <summary>
    /// EUSaveCertificates.
    /// </summary>
    private readonly delegate* unmanaged<byte*, CULong, CULong> _saveCertificates;

    /// <summary>
    /// EUVerifyDataOnTimeEx.
    /// </summary>
    private readonly delegate* unmanaged<byte*, CULong, CULong, byte*, byte*, CULong, void*, int, int, IitSignInfo*, CULong> _verifyDataOnTimeEx;

    /// <summary>
    /// EUCheckCertificateByOCSP.
    /// </summary>
    private readonly delegate* unmanaged<byte*, CULong, CULong> _checkCertificateByOcsp;

    /// <summary>
    /// EUFreeSignInfo.
    /// </summary>
    private readonly delegate* unmanaged<IitSignInfo*, void> _freeSignInfo;

    /// <summary>
    /// EUGetErrorLangDesc.
    /// </summary>
    private readonly delegate* unmanaged<CULong, CULong, byte*> _getErrorLangDesc;

    /// <summary>
    /// <c>EUCtxCreate(void** context)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void**, CULong> _ctxCreate;

    /// <summary>
    /// <c>EUCtxFree(void* context)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, void> _ctxFree;

    /// <summary>
    /// <c>EUCtxHashDataBegin(void* context, DWORD algorithm, BYTE* certificate, DWORD length, void** hash)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, CULong, byte*, CULong, void**, CULong> _ctxHashDataBegin;

    /// <summary>
    /// <c>EUCtxHashDataContinue(void* hash, BYTE* data, DWORD length)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, byte*, CULong, CULong> _ctxHashDataContinue;

    /// <summary>
    /// <c>EUCtxHashDataEnd(void* hash, BYTE** value, DWORD* length)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, byte**, CULong*, CULong> _ctxHashDataEnd;

    /// <summary>
    /// <c>EUCtxFreeHash(void* hash)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, void> _ctxFreeHash;

    /// <summary>
    /// <c>EUFreeMemory(BYTE* memory)</c>.
    /// </summary>
    private readonly delegate* unmanaged<byte*, void> _freeMemory;

    /// <summary>
    /// <c>EUXAdESVerifyData(char* names, BYTE** data, DWORD* lengths, DWORD index, BYTE* xml, DWORD length,
    /// EU_SIGN_INFO* info)</c>: the names are zero-terminated strings one after another, ended by one more zero.
    /// </summary>
    private readonly delegate* unmanaged<byte*, byte**, CULong*, CULong, byte*, CULong, IitSignInfo*, CULong> _xadesVerifyData;

    /// <summary>
    /// <c>EUXAdESGetSignerInfo(DWORD index, BYTE* xml, DWORD length, EU_CERT_INFO_EX** info, BYTE** certificate,
    /// DWORD* certificateLength)</c>.
    /// </summary>
    private readonly delegate* unmanaged<CULong, byte*, CULong, void**, byte**, CULong*, CULong> _xadesGetSignerInfo;

    /// <summary>
    /// <c>EUASiCGetSignsCount(BYTE* asic, DWORD length, DWORD* count)</c>.
    /// </summary>
    private readonly delegate* unmanaged<byte*, CULong, CULong*, CULong> _asicGetSignsCount;

    /// <summary>
    /// <c>EUASiCGetSignerInfo(DWORD index, BYTE* asic, DWORD length, EU_CERT_INFO_EX** info, BYTE** certificate,
    /// DWORD* certificateLength)</c>.
    /// </summary>
    private readonly delegate* unmanaged<CULong, byte*, CULong, void**, byte**, CULong*, CULong> _asicGetSignerInfo;

    /// <summary>
    /// <c>EUASiCVerifyData(DWORD index, BYTE* asic, DWORD length, EU_SIGN_INFO* info)</c>: one signature of an ASiC
    /// container with everything it covers (the data files, through its manifest for ASiC-E).
    /// </summary>
    private readonly delegate* unmanaged<CULong, byte*, CULong, IitSignInfo*, CULong> _asicVerifyData;

    /// <summary>
    /// <c>EUASiCIsAllContentCovered(DWORD index, BYTE* asic, DWORD length, BOOL* covered)</c>.
    /// </summary>
    private readonly delegate* unmanaged<CULong, byte*, CULong, int*, CULong> _asicIsAllContentCovered;

    /// <summary>
    /// <c>EUFreeCertificateInfoEx(EU_CERT_INFO_EX* info)</c>.
    /// </summary>
    private readonly delegate* unmanaged<void*, void> _freeCertificateInfoEx;

    /// <summary>
    /// Initializes a new instance of the <see cref="IitLibrary"/> class.
    /// </summary>
    /// <param name="handle">The loaded library.</param>
    private IitLibrary(nint handle)
    {
        _setSettingsFilePath = (delegate* unmanaged<byte*, CULong>)Export(handle, "EUSetSettingsFilePath");
        _initialize = (delegate* unmanaged<CULong>)Export(handle, "EUInitialize");
        _setUiMode = (delegate* unmanaged<int, void>)Export(handle, "EUSetUIMode");
        _setRuntimeParameter = (delegate* unmanaged<byte*, void*, CULong, CULong>)Export(handle, "EUSetRuntimeParameter");
        _setFileStoreSettings = (delegate* unmanaged<byte*, int, int, int, int, int, int, CULong, CULong>)Export(handle, "EUSetFileStoreSettings");
        _setProxySettings = (delegate* unmanaged<int, int, byte*, byte*, byte*, byte*, int, CULong>)Export(handle, "EUSetProxySettings");
        _setOcspSettings = (delegate* unmanaged<int, int, byte*, byte*, CULong>)Export(handle, "EUSetOCSPSettings");
        _setTspSettings = (delegate* unmanaged<int, byte*, byte*, CULong>)Export(handle, "EUSetTSPSettings");
        _setLdapSettings = (delegate* unmanaged<int, byte*, byte*, int, byte*, byte*, CULong>)Export(handle, "EUSetLDAPSettings");
        _setCmpSettings = (delegate* unmanaged<int, byte*, byte*, byte*, CULong>)Export(handle, "EUSetCMPSettings");
        _setModeSettings = (delegate* unmanaged<int, CULong>)Export(handle, "EUSetModeSettings");
        _setOcspAccessInfoModeSettings = (delegate* unmanaged<int, CULong>)Export(handle, "EUSetOCSPAccessInfoModeSettings");
        _setOcspAccessInfoSettings = (delegate* unmanaged<byte*, byte*, byte*, CULong>)Export(handle, "EUSetOCSPAccessInfoSettings");
        _saveCertificates = (delegate* unmanaged<byte*, CULong, CULong>)Export(handle, "EUSaveCertificates");
        _verifyDataOnTimeEx = (delegate* unmanaged<byte*, CULong, CULong, byte*, byte*, CULong, void*, int, int, IitSignInfo*, CULong>)Export(handle, "EUVerifyDataOnTimeEx");
        _checkCertificateByOcsp = (delegate* unmanaged<byte*, CULong, CULong>)Export(handle, "EUCheckCertificateByOCSP");
        _freeSignInfo = (delegate* unmanaged<IitSignInfo*, void>)Export(handle, "EUFreeSignInfo");
        _getErrorLangDesc = (delegate* unmanaged<CULong, CULong, byte*>)Export(handle, "EUGetErrorLangDesc");
        _ctxCreate = (delegate* unmanaged<void**, CULong>)Export(handle, "EUCtxCreate");
        _ctxFree = (delegate* unmanaged<void*, void>)Export(handle, "EUCtxFree");
        _ctxHashDataBegin = (delegate* unmanaged<void*, CULong, byte*, CULong, void**, CULong>)Export(handle, "EUCtxHashDataBegin");
        _ctxHashDataContinue = (delegate* unmanaged<void*, byte*, CULong, CULong>)Export(handle, "EUCtxHashDataContinue");
        _ctxHashDataEnd = (delegate* unmanaged<void*, byte**, CULong*, CULong>)Export(handle, "EUCtxHashDataEnd");
        _ctxFreeHash = (delegate* unmanaged<void*, void>)Export(handle, "EUCtxFreeHash");
        _freeMemory = (delegate* unmanaged<byte*, void>)Export(handle, "EUFreeMemory");
        _xadesVerifyData = (delegate* unmanaged<byte*, byte**, CULong*, CULong, byte*, CULong, IitSignInfo*, CULong>)Export(handle, "EUXAdESVerifyData");
        _xadesGetSignerInfo = (delegate* unmanaged<CULong, byte*, CULong, void**, byte**, CULong*, CULong>)Export(handle, "EUXAdESGetSignerInfo");
        _asicGetSignsCount = (delegate* unmanaged<byte*, CULong, CULong*, CULong>)Export(handle, "EUASiCGetSignsCount");
        _asicGetSignerInfo = (delegate* unmanaged<CULong, byte*, CULong, void**, byte**, CULong*, CULong>)Export(handle, "EUASiCGetSignerInfo");
        _asicVerifyData = (delegate* unmanaged<CULong, byte*, CULong, IitSignInfo*, CULong>)Export(handle, "EUASiCVerifyData");
        _asicIsAllContentCovered = (delegate* unmanaged<CULong, byte*, CULong, int*, CULong>)Export(handle, "EUASiCIsAllContentCovered");
        _freeCertificateInfoEx = (delegate* unmanaged<void*, void>)Export(handle, "EUFreeCertificateInfoEx");
    }

    /// <summary>
    /// Gets the file name of the library on this platform.
    /// </summary>
    public static string FileName => OperatingSystem.IsWindows() ? "EUSignCP.dll" : "euscp.so";

    /// <summary>
    /// Loads the library from a folder (the library loads its other modules from the same folder).
    /// </summary>
    /// <param name="folder">The folder of the modules.</param>
    /// <returns>The library.</returns>
    /// <exception cref="PlatformNotSupportedException">A 32-bit process or another system than Windows or Linux.</exception>
    public static IitLibrary Load(string folder)
    {
        if (!Environment.Is64BitProcess || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
        {
            throw new PlatformNotSupportedException("The IIT library is bound for 64-bit Windows and Linux only.");
        }

        return new IitLibrary(NativeLibrary.Load(Path.Combine(folder, FileName)));
    }

    /// <summary>
    /// Sets the file of the library's own settings (before <see cref="Initialize"/>; otherwise it keeps one next to its
    /// modules, which are read-only in a container).
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The error code.</returns>
    public int SetSettingsFile(string path)
    {
        fixed (byte* file = Text(path))
        {
            return Code(_setSettingsFilePath(file));
        }
    }

    /// <summary>
    /// Initializes the library.
    /// </summary>
    /// <returns>The error code.</returns>
    public int Initialize() => Code(_initialize());

    /// <summary>
    /// Turns the library's own dialogs off.
    /// </summary>
    public void DisableUi() => _setUiMode(0);

    /// <summary>
    /// Sets a runtime parameter of four bytes (a BOOL or an integer).
    /// </summary>
    /// <param name="name">The parameter.</param>
    /// <param name="value">The value.</param>
    /// <returns>The error code.</returns>
    public int SetRuntimeParameter(string name, int value)
    {
        fixed (byte* text = Text(name))
        {
            return Code(_setRuntimeParameter(text, &value, new CULong(sizeof(int))));
        }
    }

    /// <summary>
    /// Sets the file store of certificates and revocation lists.
    /// </summary>
    /// <param name="path">The folder of the store.</param>
    /// <param name="checkCrls">Whether revocation lists decide a certificate's status.</param>
    /// <param name="autoDownloadCrls">Whether revocation lists are downloaded by the addresses in certificates.</param>
    /// <param name="saveLoadedCertificates">Whether certificates met in signatures are kept in the store.</param>
    /// <returns>The error code.</returns>
    public int SetFileStore(string path, bool checkCrls, bool autoDownloadCrls, bool saveLoadedCertificates)
    {
        fixed (byte* folder = Text(path))
        {
            return Code(_setFileStoreSettings(folder, Bool(checkCrls), 0, 0, 0, Bool(autoDownloadCrls), Bool(saveLoadedCertificates), new CULong(3600)));
        }
    }

    /// <summary>
    /// Turns the outgoing proxy, the time-stamp, LDAP and CMP servers off (none of them is needed to verify).
    /// </summary>
    /// <returns>The first error code, or <see cref="ErrorNone"/>.</returns>
    public int DisableServices()
    {
        fixed (byte* empty = Text(string.Empty))
        {
            var proxy = Code(_setProxySettings(0, 1, empty, empty, empty, empty, 0));
            var tsp = Code(_setTspSettings(0, empty, empty));
            var ldap = Code(_setLdapSettings(0, empty, empty, 1, empty, empty));
            var cmp = Code(_setCmpSettings(0, empty, empty, empty));
            return new[] { proxy, tsp, ldap, cmp }.FirstOrDefault(static e => e != ErrorNone);
        }
    }

    /// <summary>
    /// Sets the OCSP use: asked before the store, the default server of each CA by its access point.
    /// </summary>
    /// <param name="use">Whether OCSP is used.</param>
    /// <returns>The error code.</returns>
    public int SetOcsp(bool use)
    {
        fixed (byte* empty = Text(string.Empty), port = Text("80"))
        {
            var ocsp = Code(_setOcspSettings(Bool(use), 1, empty, port));
            return ocsp != ErrorNone ? ocsp : Code(_setOcspAccessInfoModeSettings(Bool(use)));
        }
    }

    /// <summary>
    /// Sets the OCSP server of a CA (by the CA's common name).
    /// </summary>
    /// <param name="issuer">The CA's common name.</param>
    /// <param name="address">The OCSP access point.</param>
    /// <param name="port">The port.</param>
    /// <returns>The error code.</returns>
    public int SetOcspAccessPoint(string issuer, string address, string port)
    {
        fixed (byte* name = Text(issuer), point = Text(address), number = Text(port))
        {
            return Code(_setOcspAccessInfoSettings(name, point, number));
        }
    }

    /// <summary>
    /// Sets whether the library works without any CA server.
    /// </summary>
    /// <param name="offline">Whether it is offline.</param>
    /// <returns>The error code.</returns>
    public int SetOffline(bool offline) => Code(_setModeSettings(Bool(offline)));

    /// <summary>
    /// Saves certificates (a PKCS#7 bundle or one certificate) into the store.
    /// </summary>
    /// <param name="certificates">The certificates.</param>
    /// <returns>The error code.</returns>
    public int SaveCertificates(byte[] certificates)
    {
        fixed (byte* data = certificates)
        {
            return Code(_saveCertificates(data, new CULong((nuint)certificates.Length)));
        }
    }

    /// <summary>
    /// Verifies the first signature of a detached CMS of a document, at the signing time (or the time stamp) of the
    /// signature.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="offline">Whether no CA server is asked.</param>
    /// <param name="noCrls">Whether revocation lists are not used.</param>
    /// <param name="signer">The issuer and serial of the signer's certificate the library verified with.</param>
    /// <returns>The error code.</returns>
    public int Verify(byte[] document, byte[] signature, bool offline, bool noCrls, out (string Issuer, string Serial) signer)
    {
        signer = (string.Empty, string.Empty);
        IitSignInfo info = default;
        int error;
        fixed (byte* data = document, sign = signature)
        {
            error = Code(_verifyDataOnTimeEx(data, new CULong((nuint)document.Length), new CULong(0), null, sign, new CULong((nuint)signature.Length), null, Bool(offline), Bool(noCrls), &info));
        }

        return error != ErrorNone ? error : Signer(&info, out signer);
    }

    /// <summary>
    /// Verifies one XML signature (XAdES) of a file: its value, the digests of what it references (the outside files
    /// given by their URIs) and the signer's certificate.
    /// </summary>
    /// <param name="xml">The XML file.</param>
    /// <param name="index">Which signature of the file, in document order.</param>
    /// <param name="references">The data of the references to outside files, by the URI the signature writes.</param>
    /// <param name="signer">The issuer and serial of the signer's certificate the library verified with.</param>
    /// <returns>The error code.</returns>
    public int VerifyXades(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, out (string Issuer, string Serial) signer)
    {
        signer = (string.Empty, string.Empty);
        byte[]? names = null;
        if (references.Count > 0)
        {
            using var buffer = new MemoryStream();
            foreach (var (uri, _) in references)
            {
                buffer.Write(Text(uri));
            }

            buffer.WriteByte(0);
            names = buffer.ToArray();
        }

        var pins = new GCHandle[references.Count];
        var pointers = new nint[references.Count];
        var lengths = new CULong[references.Count];
        IitSignInfo info = default;
        int error;
        try
        {
            for (var i = 0; i < references.Count; i++)
            {
                pins[i] = GCHandle.Alloc(references[i].Data, GCHandleType.Pinned);
                pointers[i] = pins[i].AddrOfPinnedObject();
                lengths[i] = new CULong((nuint)references[i].Data.Length);
            }

            fixed (byte* text = names, sign = xml)
            {
                fixed (nint* data = pointers)
                {
                    fixed (CULong* sizes = lengths)
                    {
                        error = Code(_xadesVerifyData(text, (byte**)data, sizes, new CULong((uint)index), sign, new CULong((nuint)xml.Length), &info));
                    }
                }
            }
        }
        finally
        {
            foreach (var pin in pins)
            {
                if (pin.IsAllocated)
                {
                    pin.Free();
                }
            }
        }

        return error != ErrorNone ? error : Signer(&info, out signer);
    }

    /// <summary>
    /// The certificate of the signer of one XML signature (XAdES) of a file, as the library reads it.
    /// </summary>
    /// <param name="xml">The XML file.</param>
    /// <param name="index">Which signature of the file, in document order.</param>
    /// <param name="certificate">The certificate (DER).</param>
    /// <returns>The error code.</returns>
    public int XadesSigner(byte[] xml, int index, out byte[] certificate)
    {
        fixed (byte* data = xml)
        {
            return SignerCertificate(_xadesGetSignerInfo, index, data, xml.Length, out certificate);
        }
    }

    /// <summary>
    /// The number of signatures of an ASiC container, as the library counts them.
    /// </summary>
    /// <param name="asic">The container.</param>
    /// <param name="count">The number.</param>
    /// <returns>The error code.</returns>
    public int AsicSignatures(byte[] asic, out int count)
    {
        CULong value = default;
        int error;
        fixed (byte* data = asic)
        {
            error = Code(_asicGetSignsCount(data, new CULong((nuint)asic.Length), &value));
        }

        count = error == ErrorNone ? (int)value.Value : 0;
        return error;
    }

    /// <summary>
    /// The certificate of the signer of one signature of an ASiC container, as the library reads it.
    /// </summary>
    /// <param name="asic">The container.</param>
    /// <param name="index">Which signature, as the library counts them.</param>
    /// <param name="certificate">The certificate (DER).</param>
    /// <returns>The error code.</returns>
    public int AsicSigner(byte[] asic, int index, out byte[] certificate)
    {
        fixed (byte* data = asic)
        {
            return SignerCertificate(_asicGetSignerInfo, index, data, asic.Length, out certificate);
        }
    }

    /// <summary>
    /// Whether one signature of an ASiC container covers every data file of it.
    /// </summary>
    /// <param name="asic">The container.</param>
    /// <param name="index">Which signature, as the library counts them.</param>
    /// <param name="covered">Whether it does.</param>
    /// <returns>The error code.</returns>
    public int AsicCoversAll(byte[] asic, int index, out bool covered)
    {
        var value = 0;
        int error;
        fixed (byte* data = asic)
        {
            error = Code(_asicIsAllContentCovered(new CULong((uint)index), data, new CULong((nuint)asic.Length), &value));
        }

        covered = error == ErrorNone && value != 0;
        return error;
    }

    /// <summary>
    /// Verifies one signature of an ASiC container with everything it covers (CAdES or XAdES inside; for ASiC-E the
    /// manifest and the digests it gives of the data files) and the signer's certificate.
    /// </summary>
    /// <param name="asic">The container.</param>
    /// <param name="index">Which signature, as the library counts them.</param>
    /// <param name="signer">The issuer and serial of the signer's certificate the library verified with.</param>
    /// <returns>The error code.</returns>
    public int VerifyAsic(byte[] asic, int index, out (string Issuer, string Serial) signer)
    {
        signer = (string.Empty, string.Empty);
        IitSignInfo info = default;
        int error;
        fixed (byte* data = asic)
        {
            error = Code(_asicVerifyData(new CULong((uint)index), data, new CULong((nuint)asic.Length), &info));
        }

        return error != ErrorNone ? error : Signer(&info, out signer);
    }

    /// <summary>
    /// Asks the OCSP server of the certificate's CA for its status now.
    /// </summary>
    /// <param name="certificate">The certificate (DER).</param>
    /// <returns>The error code.</returns>
    public int CheckByOcsp(byte[] certificate)
    {
        fixed (byte* data = certificate)
        {
            return Code(_checkCertificateByOcsp(data, new CULong((nuint)certificate.Length)));
        }
    }

    /// <summary>
    /// Hashes data with an algorithm of the library (<c>EU_CTX_HASH_ALGO_*</c>: 1 ГОСТ 34.311 with the parameters of
    /// the certificate or the default ones, 7–9 ДСТУ 7564 of 256, 384 and 512 bits), in chunks of a megabyte.
    /// </summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="data">The data.</param>
    /// <param name="certificate">The certificate whose parameters ГОСТ 34.311 uses, or null for the default ones.</param>
    /// <param name="hash">The hash.</param>
    /// <returns>The error code.</returns>
    public int Hash(int algorithm, ReadOnlySpan<byte> data, byte[]? certificate, out byte[] hash)
    {
        const int Chunk = 1024 * 1024;
        hash = [];
        void* context = null;
        var error = Code(_ctxCreate(&context));
        if (error != ErrorNone)
        {
            return error;
        }

        void* state = null;
        try
        {
            fixed (byte* parameters = certificate)
            {
                error = Code(_ctxHashDataBegin(context, new CULong((uint)algorithm), parameters, new CULong((nuint)(certificate?.Length ?? 0)), &state));
            }

            for (var at = 0; error == ErrorNone && at < data.Length; at += Chunk)
            {
                var part = data.Slice(at, Math.Min(Chunk, data.Length - at));
                fixed (byte* bytes = part)
                {
                    error = Code(_ctxHashDataContinue(state, bytes, new CULong((nuint)part.Length)));
                }
            }

            if (error != ErrorNone)
            {
                return error;
            }

            byte* value = null;
            CULong length = default;
            error = Code(_ctxHashDataEnd(state, &value, &length));
            if (error == ErrorNone && value is not null)
            {
                hash = new ReadOnlySpan<byte>(value, checked((int)length.Value)).ToArray();
                _freeMemory(value);
            }

            return error;
        }
        finally
        {
            if (state is not null)
            {
                _ctxFreeHash(state);
            }

            _ctxFree(context);
        }
    }

    /// <summary>
    /// The library's English description of an error.
    /// </summary>
    /// <param name="error">The error code.</param>
    /// <returns>The description.</returns>
    public string Describe(int error) => $"0x{error:X4} {Read(_getErrorLangDesc(new CULong((uint)error), new CULong(EnglishLanguage)))}";

    /// <summary>
    /// A function of the library.
    /// </summary>
    /// <param name="handle">The library.</param>
    /// <param name="name">The function.</param>
    /// <returns>Its address.</returns>
    private static nint Export(nint handle, string name) => NativeLibrary.GetExport(handle, name);

    /// <summary>
    /// A DWORD result as an integer.
    /// </summary>
    /// <param name="value">The result.</param>
    /// <returns>The error code.</returns>
    private static int Code(CULong value) => unchecked((int)(ulong)value.Value);

    /// <summary>
    /// A BOOL.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>1 or 0.</returns>
    private static int Bool(bool value) => value ? 1 : 0;

    /// <summary>
    /// A zero-terminated windows-1251 string.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Text(string value)
    {
        var bytes = new byte[Cp1251.GetByteCount(value) + 1];
        Cp1251.GetBytes(value, bytes);
        return bytes;
    }

    /// <summary>
    /// Reads a zero-terminated windows-1251 string.
    /// </summary>
    /// <param name="text">The string, or null.</param>
    /// <returns>The text.</returns>
    private static string Read(byte* text) => text is null ? string.Empty : Cp1251.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text));

    /// <summary>
    /// The windows-1251 encoding (the code pages provider registered first).
    /// </summary>
    /// <returns>The encoding.</returns>
    private static Encoding CreateEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1251);
    }

    /// <summary>
    /// Reads the certificate of a signer of a signature (<c>EU…GetSignerInfo</c>), then frees what the library allocated.
    /// </summary>
    /// <param name="read">The library's function.</param>
    /// <param name="index">Which signature.</param>
    /// <param name="data">The signed file.</param>
    /// <param name="length">Its length.</param>
    /// <param name="certificate">The certificate (DER).</param>
    /// <returns>The error code.</returns>
    private int SignerCertificate(delegate* unmanaged<CULong, byte*, CULong, void**, byte**, CULong*, CULong> read, int index, byte* data, int length, out byte[] certificate)
    {
        certificate = [];
        void* info = null;
        byte* bytes = null;
        CULong size = default;
        var error = Code(read(new CULong((uint)index), data, new CULong((nuint)length), &info, &bytes, &size));
        try
        {
            if (error == ErrorNone && bytes is not null)
            {
                certificate = new ReadOnlySpan<byte>(bytes, checked((int)size.Value)).ToArray();
            }
        }
        finally
        {
            if (info is not null)
            {
                _freeCertificateInfoEx(info);
            }

            if (bytes is not null)
            {
                _freeMemory(bytes);
            }
        }

        return error;
    }

    /// <summary>
    /// Reads the signer of a verification the library filled in, then frees what the library allocated for it.
    /// </summary>
    /// <param name="info">The information of a successful verification.</param>
    /// <param name="signer">The issuer and serial of the signer's certificate.</param>
    /// <returns><see cref="ErrorNone"/>.</returns>
    private int Signer(IitSignInfo* info, out (string Issuer, string Serial) signer)
    {
        signer = (string.Empty, string.Empty);
        try
        {
            if (info->Filled != 0)
            {
                signer = (Read(info->Issuer), Read(info->Serial));
            }
        }
        finally
        {
            _freeSignInfo(info);
        }

        return ErrorNone;
    }
}
