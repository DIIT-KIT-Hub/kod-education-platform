using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The people without an account on the route (<see cref="InvitedSigner"/>): they sign like anybody else, and nothing else is
/// asked of them.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// The people without an account the route asks to sign.
    /// </summary>
    private readonly List<InvitedSigner> _invited = [];

    /// <summary>
    /// Gets the people without an account the route asks to sign. They are read with every document: a route moved on
    /// without them would go past somebody it waits for.
    /// </summary>
    public IReadOnlyCollection<InvitedSigner> InvitedSigners => _invited;

    /// <summary>
    /// Finds a person without an account on the route.
    /// </summary>
    /// <param name="id">The step's identifier.</param>
    /// <returns>The step, or <see langword="null"/> when the identifier is none of them.</returns>
    public InvitedSigner? FindInvited(Guid id) => _invited.Find(i => i.Id == id);

    /// <summary>
    /// What an author hears who asks people without an account to sign a document with annexes.
    /// </summary>
    /// <returns>The message.</returns>
    internal static string NoInvitedInPackageMessage()
        => Texts.T("Документ із додатками не можна надіслати підписанту без облікового запису. Приберіть зовнішніх підписантів із маршруту або додатки з документа.");

    /// <summary>
    /// The people without an account the document waits for on a stage.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <returns>Their steps.</returns>
    private List<InvitedSigner> InvitedWaitingOn(int? stage) => _invited.FindAll(i => i.Stage == stage && i.Status == SignerStatus.Pending);

    /// <summary>
    /// Refuses to put people without an account on the route of a package: they are shown one document only.
    /// </summary>
    /// <param name="steps">The steps of the new route.</param>
    private void EnsureNoneInvitedToPackage(List<RouteStep> steps)
    {
        if (IsInPackage && steps.Exists(static s => s.Invitee is not null))
        {
            throw new DomainException(NoInvitedInPackageMessage());
        }
    }

    /// <summary>
    /// Asks the people without an account to sign, but for those whose signatures stand.
    /// </summary>
    private void AskInvited()
    {
        foreach (var invited in _invited)
        {
            if (_signatures.Find(s => s.InvitedSignerId == invited.Id) is { } signature)
            {
                invited.MarkSigned(signature.SignedAt);
            }
            else
            {
                invited.Reset();
            }
        }
    }

    /// <summary>
    /// Writes the people without an account of a new route. One the route named already keeps their step, and with it their
    /// signature.
    /// </summary>
    /// <param name="steps">The steps of the route.</param>
    private void LayInvited(List<RouteStep> steps)
    {
        var previous = _invited.ToList();
        _invited.Clear();
        foreach (var step in steps.Where(static s => s.Invitee is not null))
        {
            if (previous.Find(i => i.Invitee == step.Invitee) is { } known)
            {
                known.MoveTo(step);
                _invited.Add(known);
            }
            else
            {
                _invited.Add(new InvitedSigner(Id, step));
            }
        }
    }
}
