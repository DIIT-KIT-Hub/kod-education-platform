namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// How an appeal reached the organization.
/// </summary>
public enum AppealWay
{
    /// <summary>At a personal reception.</summary>
    InPerson,

    /// <summary>By post.</summary>
    Post,

    /// <summary>By e-mail.</summary>
    Email,

    /// <summary>By phone.</summary>
    Phone,

    /// <summary>Through an electronic form or another online service.</summary>
    Electronic,

    /// <summary>Sent on by another body.</summary>
    Forwarded,
}
