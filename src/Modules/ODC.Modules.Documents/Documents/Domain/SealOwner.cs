namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// The organization an electronic seal belongs to, as the certificate of the seal names it.
/// </summary>
/// <param name="Code">Its code in the state register (ЄДРПОУ).</param>
/// <param name="Name">Its name.</param>
public sealed record SealOwner(string Code, string Name)
{
    /// <summary>
    /// The longest name kept.
    /// </summary>
    public const int NameMaxLength = 256;
}
