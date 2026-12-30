using System.ComponentModel.DataAnnotations;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// How much the files of chats, documents and requests may take (section <c>Storage:Quotas</c>), so nobody fills the disk
/// every organization shares. The defaults are generous: an ordinary person never meets them. An upload beyond a quota
/// answers 409 <c>storage_quota</c>; a platform administrator (<c>administration.all</c>) is never refused by one, though
/// what they keep counts. The files of the signing tool have quotas of their own (<c>Signing:SignedFiles</c>).
/// </summary>
public sealed class StorageQuotaOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Storage:Quotas";

    /// <summary>
    /// The bytes in a megabyte.
    /// </summary>
    private const long Megabyte = 1024L * 1024;

    /// <summary>
    /// Gets or sets how many megabytes the files of one person's chat messages may take in an organization.
    /// </summary>
    [Range(1, 1_048_576)]
    public int ChatsPersonMegabytes { get; set; } = 5_120;

    /// <summary>
    /// Gets or sets how many megabytes the chat files of an organization may take together (a file forwarded any number of
    /// times counts once).
    /// </summary>
    [Range(1, 104_857_600)]
    public int ChatsOrganizationMegabytes { get; set; } = 102_400;

    /// <summary>
    /// Gets or sets how many megabytes the document files one author uploaded may take in an organization.
    /// </summary>
    [Range(1, 1_048_576)]
    public int DocumentsPersonMegabytes { get; set; } = 20_480;

    /// <summary>
    /// Gets or sets how many megabytes the document files of an organization may take together (signatures are not
    /// counted: a signer is never refused for want of space of another).
    /// </summary>
    [Range(1, 104_857_600)]
    public int DocumentsOrganizationMegabytes { get; set; } = 409_600;

    /// <summary>
    /// Gets or sets how many megabytes the files one person added to requests may take.
    /// </summary>
    [Range(1, 1_048_576)]
    public int RequestsPersonMegabytes { get; set; } = 2_048;

    /// <summary>
    /// Gets or sets how many megabytes the files of all the requests to the platform support may take together.
    /// </summary>
    [Range(1, 104_857_600)]
    public int RequestsTotalMegabytes { get; set; } = 51_200;

    /// <summary>
    /// Gets or sets how many megabytes the files of one person's imports and exports may take in an organization.
    /// </summary>
    [Range(1, 1_048_576)]
    public int JobsPersonMegabytes { get; set; } = 10_240;

    /// <summary>
    /// Gets or sets how many megabytes the files of an organization's imports and exports may take.
    /// </summary>
    [Range(1, 104_857_600)]
    public int JobsOrganizationMegabytes { get; set; } = 51_200;

    /// <summary>
    /// Gets the quotas of an area.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <returns>The bytes of one person and of everybody together.</returns>
    public (long Person, long Everyone) Of(StorageArea area) => area switch
    {
        StorageArea.Chats => (ChatsPersonMegabytes * Megabyte, ChatsOrganizationMegabytes * Megabyte),
        StorageArea.Documents => (DocumentsPersonMegabytes * Megabyte, DocumentsOrganizationMegabytes * Megabyte),
        StorageArea.Requests => (RequestsPersonMegabytes * Megabyte, RequestsTotalMegabytes * Megabyte),
        StorageArea.Jobs => (JobsPersonMegabytes * Megabyte, JobsOrganizationMegabytes * Megabyte),
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };
}
