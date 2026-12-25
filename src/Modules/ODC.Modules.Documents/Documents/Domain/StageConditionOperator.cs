namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// How a condition of a stage compares what a document says with its own values.
/// </summary>
public enum StageConditionOperator
{
    /// <summary>The number is greater.</summary>
    GreaterThan = 0,

    /// <summary>The number is greater or the same.</summary>
    GreaterOrEqual = 1,

    /// <summary>The number is less.</summary>
    LessThan = 2,

    /// <summary>The value is the same; a unit is the named one or stands below it.</summary>
    Equal = 3,

    /// <summary>The value is another one; a unit neither is the named one nor stands below it.</summary>
    NotEqual = 4,

    /// <summary>The value is one of several; a unit is one of them or stands below one.</summary>
    In = 5,

    /// <summary>The flag is set.</summary>
    IsTrue = 6,

    /// <summary>The flag is not set.</summary>
    IsFalse = 7,
}
