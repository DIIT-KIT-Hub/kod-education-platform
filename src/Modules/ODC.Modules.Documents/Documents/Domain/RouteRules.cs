using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// The rules every route follows, a document's and a saved one.
/// </summary>
public static class RouteRules
{
    /// <summary>
    /// Whether the route waits for a participant of this role before it goes on.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>False only for those who are merely told of the document.</returns>
    public static bool IsBlocking(ParticipantRole role) => role != ParticipantRole.Inform;

    /// <summary>
    /// What an author hears whose route asks nothing of anybody.
    /// </summary>
    /// <returns>The message.</returns>
    public static string NobodyActsMessage()
        => Texts.T("Додайте щонайменше одного учасника, який підписує, погоджує або ознайомлюється з документом.");

    /// <summary>
    /// Lays the stages an author wrote out as the steps of a route: empty stages are left out, the others numbered in order.
    /// </summary>
    /// <param name="stages">The stages.</param>
    /// <returns>The steps in route order.</returns>
    internal static List<RouteStep> Lay(IReadOnlyList<RouteStage> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        var steps = new List<RouteStep>();
        var number = 0;
        foreach (var stage in stages.Where(static s => s.Participants.Count > 0))
        {
            number++;
            foreach (var participant in stage.Participants)
            {
                var person = participant.IsPerson ? participant.UserId : Guid.Empty;
                steps.Add(new RouteStep(person, participant.Role, number, steps.Count + 1, stage.DaysLimit, participant.Address, participant.Invitee));
            }
        }

        if (steps.Count > Document.MaxSigners)
        {
            throw new DomainException(Texts.T("Маршрут не може містити більше {0} учасників.", Document.MaxSigners));
        }

        if (steps.Exists(static s => !Enum.IsDefined(s.Role)))
        {
            throw new DomainException(Texts.T("Оберіть роль кожного учасника маршруту."));
        }

        if (steps.Exists(static s => s.DaysLimit is < 1 or > DeadlineRules.MaxDays))
        {
            throw new DomainException(Texts.T("Строк етапу має бути від 1 до {0} днів.", DeadlineRules.MaxDays));
        }

        if (steps.Exists(static s => s.Address is { } address && !IsWhole(address)))
        {
            throw new DomainException(Texts.T("Оберіть посаду або групу для кожного етапу, який адресовано не людині."));
        }

        CheckInvited(steps);
        if (steps.DistinctBy(static s => (s.UserId, s.Address, s.Invitee)).Count() != steps.Count)
        {
            throw new DomainException(Texts.T("Кожного учасника можна додати до маршруту лише один раз."));
        }

        return steps;
    }

    /// <summary>
    /// Checks the people without an account on a route: they only sign, there are not many of them, and each has an address and
    /// a key of their own.
    /// </summary>
    /// <param name="steps">The steps.</param>
    private static void CheckInvited(List<RouteStep> steps)
    {
        var invited = steps.FindAll(static s => s.Invitee is not null);
        if (invited.Count > Invitee.MaxPerDocument)
        {
            throw new DomainException(Texts.T("Без облікового запису документ можуть підписати не більше {0} людей.", Invitee.MaxPerDocument));
        }

        if (invited.Exists(static s => s.Role != ParticipantRole.Sign || s.Address is not null))
        {
            throw new DomainException(Texts.T("Людина без облікового запису може лише підписати документ."));
        }

        if (invited.DistinctBy(static s => s.Invitee!.Email).Count() != invited.Count
            || invited.DistinctBy(static s => (s.Invitee!.TaxNumber, s.Invitee.Edrpou)).Count() != invited.Count)
        {
            throw new DomainException(Texts.T("Кожного зовнішнього підписанта можна додати лише один раз: у кожного своя адреса пошти й свій ключ."));
        }
    }

    /// <summary>
    /// Whether an address names all it needs: a position its unit and role, a group itself.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool IsWhole(RouteAddress address)
        => address.SourceId != Guid.Empty && address.Kind switch
        {
            RouteSourceKind.Position => address.RoleId is not null,
            RouteSourceKind.Group => address.RoleId is null,
            _ => false,
        };
}
