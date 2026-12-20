using System.Runtime.InteropServices;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// <c>EU_SIGN_INFO</c> of the IIT library (<c>EUSignCP.h</c>, appendix A.4.8 of the vendor's C/C++ description
/// "EUSignMSWCPPAppendixA"): what <c>EUVerifyDataOnTimeEx</c> reports about the signer. The library's structures are
/// packed — the vendor's own C# binding (<c>EUSignCP.cs</c> of EUSignCP-CS 20260824) reads them field after field without
/// padding and allocates <c>EU_SIGN_INFO_SIZE</c> = 164 bytes, which is this layout in a 64-bit process:
/// <c>IitSignInfoLayoutTests</c> pins the size and every offset.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
#pragma warning disable S6640 // The layout of the native library, read through pointers.
internal unsafe struct IitSignInfo
#pragma warning restore S6640
{
    /// <summary>
    /// The size the vendor's binding allocates (<c>EUMarshal.EU_SIGN_INFO_SIZE</c>).
    /// </summary>
    public const int VendorSize = 164;

    /// <summary>
    /// <c>bFilled</c>: whether the structure was filled.
    /// </summary>
    public int Filled;

    /// <summary>
    /// <c>pszIssuer</c>: the distinguished name of the CA that issued the signer's certificate.
    /// </summary>
    public byte* Issuer;

    /// <summary>
    /// <c>pszIssuerCN</c>: the common name of that CA.
    /// </summary>
    public byte* IssuerCommonName;

    /// <summary>
    /// <c>pszSerial</c>: the serial number of the signer's certificate (hexadecimal).
    /// </summary>
    public byte* Serial;

    /// <summary>
    /// <c>pszSubject</c>: the distinguished name of the signer.
    /// </summary>
    public byte* Subject;

    /// <summary>
    /// <c>pszSubjCN</c>: the signer's common name.
    /// </summary>
    public byte* SubjectCommonName;

    /// <summary>
    /// <c>pszSubjOrg</c>: the signer's organization.
    /// </summary>
    public byte* SubjectOrganization;

    /// <summary>
    /// <c>pszSubjOrgUnit</c>: the signer's unit.
    /// </summary>
    public byte* SubjectOrganizationUnit;

    /// <summary>
    /// <c>pszSubjTitle</c>: the signer's title.
    /// </summary>
    public byte* SubjectTitle;

    /// <summary>
    /// <c>pszSubjState</c>: the signer's region.
    /// </summary>
    public byte* SubjectState;

    /// <summary>
    /// <c>pszSubjLocality</c>: the signer's locality.
    /// </summary>
    public byte* SubjectLocality;

    /// <summary>
    /// <c>pszSubjFullName</c>: the signer's full name.
    /// </summary>
    public byte* SubjectFullName;

    /// <summary>
    /// <c>pszSubjAddress</c>: the signer's address.
    /// </summary>
    public byte* SubjectAddress;

    /// <summary>
    /// <c>pszSubjPhone</c>: the signer's phone.
    /// </summary>
    public byte* SubjectPhone;

    /// <summary>
    /// <c>pszSubjEMail</c>: the signer's e-mail address.
    /// </summary>
    public byte* SubjectEmail;

    /// <summary>
    /// <c>pszSubjDNS</c>: the DNS name of a technical device.
    /// </summary>
    public byte* SubjectDns;

    /// <summary>
    /// <c>pszSubjEDRPOUCode</c>: the ЄДРПОУ code of the signer's organization.
    /// </summary>
    public byte* SubjectEdrpouCode;

    /// <summary>
    /// <c>pszSubjDRFOCode</c>: the signer's taxpayer number (ДРФО).
    /// </summary>
    public byte* SubjectDrfoCode;

    /// <summary>
    /// <c>bTimeAvail</c>: whether the signature carries a time.
    /// </summary>
    public int TimeAvailable;

    /// <summary>
    /// <c>bTimeStamp</c>: whether that time is a time-stamp of a TSP server.
    /// </summary>
    public int TimeStamp;

    /// <summary>
    /// <c>Time</c>: the signing time or the time-stamp.
    /// </summary>
    public IitSystemTime Time;
}
