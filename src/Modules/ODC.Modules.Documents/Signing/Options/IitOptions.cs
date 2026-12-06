namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// Settings of the server-side verification of signatures of the national algorithms by the IIT library (section
/// <c>Signing:Iit</c>). The library ships with the application: the vendor's 64-bit modules live in
/// <c>Native/iit/{windows-x64,linux-x64}</c> of the project and are copied to <c>iit/</c> next to the app.
/// </summary>
public sealed class IitOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether signatures of the national algorithms are verified on the server; off —
    /// they are kept and not counted.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the folder of the library's modules (<c>EUSignCP.dll</c> and the others on Windows, <c>euscp.so</c>
    /// and the others on Linux), relative to the content root or absolute; empty — the modules shipped with the app
    /// (<c>iit/</c> next to it).
    /// </summary>
    public string? LibraryPath { get; set; }

    /// <summary>
    /// Gets or sets the folder of the library's certificate stores (a folder per process with the CA certificates of the
    /// trust list only; the server fills and clears them), relative to the content root or absolute.
    /// </summary>
    public string StorePath { get; set; } = "App_Data/iit";

    /// <summary>
    /// Gets or sets a value indicating whether the deployment must verify the national algorithms: the operator command
    /// <c>check</c> fails while the library is off or does not start.
    /// </summary>
    public bool Required { get; set; } = true;
}
