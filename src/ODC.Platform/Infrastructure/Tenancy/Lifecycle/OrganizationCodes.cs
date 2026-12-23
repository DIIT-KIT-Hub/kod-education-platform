using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Which codes an organization may take beyond the form every code has (<see cref="SharedKernel.Domain.Guard.Code"/>):
/// the words the operator's commands and the audit log read specially where a code stands are nobody's code (review
/// TEN-N2). Asked only of a new organization and of a code that changes: one registered under such a code before keeps
/// it and starts as usual.
/// </summary>
public static class OrganizationCodes
{
    /// <summary>
    /// The words read specially in the place of a code: the platform itself (<c>backup platform</c>,
    /// <c>?trail=platform</c>), <c>audit-archive show</c> and <c>audit-verify accept</c>. The options (<c>--all</c>,
    /// <c>--yes</c>) are refused by their first character.
    /// </summary>
    private static readonly HashSet<string> Reserved = new(["PLATFORM", "SHOW", "ACCEPT"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Why an organization may not take a code.
    /// </summary>
    /// <param name="code">The code (of the form every code has).</param>
    /// <returns>The reason for the person, or <see langword="null"/> when it may.</returns>
    public static string? RefusalOf(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (!char.IsAsciiLetterOrDigit(code[0]))
        {
            return Texts.T("Код організації має починатися з латинської літери або цифри.");
        }

        return Reserved.Contains(code)
            ? Texts.T("Код «{0}» зарезервовано для самого кабінету. Оберіть інший код.", code)
            : null;
    }
}
