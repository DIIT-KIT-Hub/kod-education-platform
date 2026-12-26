namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// How much demo data a start with <c>Seed:DemoData</c> creates.
/// </summary>
public enum DemoVolume
{
    /// <summary>
    /// Two organizations, a small structure and fourteen people: what the tests rely on.
    /// </summary>
    Basic,

    /// <summary>
    /// Three organizations, their whole structures and well over a hundred people of every role, for looking at the
    /// cabinet with lists that are full (<c>tools/DemoData</c> fills the documents, chats and the rest through the API).
    /// </summary>
    Full,
}
