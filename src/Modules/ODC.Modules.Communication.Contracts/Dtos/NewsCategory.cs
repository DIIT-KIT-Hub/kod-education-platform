namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// What a news article of the cabinet is about. Stored by its name.
/// </summary>
public enum NewsCategory
{
    /// <summary>A new or changed feature of the cabinet.</summary>
    Feature = 0,

    /// <summary>Planned maintenance and outages.</summary>
    Maintenance = 1,

    /// <summary>How to do something in the cabinet.</summary>
    Guide = 2,

    /// <summary>Safe use of keys, passwords and accounts.</summary>
    Security = 3,

    /// <summary>Changes in the law on electronic documents and signatures.</summary>
    Legislation = 4,

    /// <summary>Anything else every user should know.</summary>
    Announcement = 5,
}
