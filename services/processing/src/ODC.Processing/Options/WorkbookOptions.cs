using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// The reading of uploaded tables (<c>Workbooks</c>). One is read at a time.
/// </summary>
internal sealed class WorkbookOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Workbooks";

    /// <summary>
    /// Gets or sets how many tables may wait for the one being read.
    /// </summary>
    [Range(0, 64)]
    public int Waiting { get; set; } = 4;

    /// <summary>
    /// Gets or sets the common names of the clients that may send tables, all of them among <see cref="TlsOptions.AllowedClients"/>;
    /// empty: every one of those. The cabinet reads tables only in the process that does the background work, so where that
    /// one has a certificate of its own nobody else needs this address.
    /// </summary>
    public string[] AllowedClients { get; set; } = [];

    /// <summary>
    /// Whether a client may send tables.
    /// </summary>
    /// <param name="client">Its common name.</param>
    /// <returns>Whether it may.</returns>
    public bool Admits(string? client) => AllowedClients.Length == 0 || (client is not null && AllowedClients.Contains(client, StringComparer.Ordinal));
}
