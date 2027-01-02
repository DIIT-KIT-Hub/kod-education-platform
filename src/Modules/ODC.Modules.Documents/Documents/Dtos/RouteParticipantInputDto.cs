using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A place of a route as an author sends it: a person, a position (a unit and a role), a group, or a person without an
/// account, who is named and known by the numbers in the certificate of their key.
/// </summary>
public sealed class RouteParticipantInputDto
{
    /// <summary>
    /// Gets or sets the person's account; left out for a position and a group.
    /// </summary>
    [Display(Name = "Учасник маршруту")]
    public Guid? UserId { get; set; }

    /// <summary>
    /// Gets or sets whom the place is addressed to (a person when left out).
    /// </summary>
    [Display(Name = "Адресат етапу")]
    public RouteSourceKind? SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the unit of the position, or the group.
    /// </summary>
    [Display(Name = "Посада або група")]
    public Guid? SourceId { get; set; }

    /// <summary>
    /// Gets or sets the role of the position.
    /// </summary>
    [Display(Name = "Роль посади")]
    public Guid? RoleId { get; set; }

    /// <summary>
    /// Gets or sets what the route asks of them.
    /// </summary>
    [Display(Name = "Роль учасника")]
    [Required]
    public ParticipantRole? Role { get; set; }

    /// <summary>
    /// Gets or sets what a person without an account is called; left out for anybody else.
    /// </summary>
    [Display(Name = "Ім'я зовнішнього підписанта")]
    [MaxLength(Invitee.NameMaxLength)]
    public string? InvitedName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address the invitation goes to.
    /// </summary>
    [Display(Name = "Пошта зовнішнього підписанта")]
    [MaxLength(User.EmailMaxLength)]
    public string? InvitedEmail { get; set; }

    /// <summary>
    /// Gets or sets the taxpayer number (РНОКПП) their certificate must carry.
    /// </summary>
    [Display(Name = "РНОКПП")]
    [MaxLength(32)]
    public string? InvitedTaxNumber { get; set; }

    /// <summary>
    /// Gets or sets the code of the organization (ЄДРПОУ) their certificate must carry.
    /// </summary>
    [Display(Name = "Код ЄДРПОУ")]
    [MaxLength(32)]
    public string? InvitedEdrpou { get; set; }

    /// <summary>
    /// Gets or sets the identifier (<c>serialNumber</c> of the subject) their certificate issued in the EU must carry: such a
    /// person signs in a program of their own, and neither number above is named.
    /// </summary>
    [Display(Name = "Ідентифікатор із сертифіката")]
    [MaxLength(EuropeanIdentifier.MaxLength)]
    public string? InvitedEuropeanIdentifier { get; set; }

    /// <summary>
    /// Reads the place. A position or a group without all it needs is refused by the domain, and a person left out by the
    /// check of the participants.
    /// </summary>
    /// <returns>The place.</returns>
    /// <exception cref="ODC.SharedKernel.Domain.DomainException">What was typed of a person without an account is wrong
    /// (400).</exception>
    public RouteParticipant ToParticipant()
    {
        if (InvitedName is not null || InvitedEmail is not null)
        {
            return new RouteParticipant(Guid.Empty, Role!.Value, Invitee: Invitee.Read(InvitedName, InvitedEmail, InvitedTaxNumber, InvitedEdrpou, InvitedEuropeanIdentifier));
        }

        return SourceKind is { } kind and not RouteSourceKind.Person
            ? new RouteParticipant(Guid.Empty, Role!.Value, new RouteAddress(kind, SourceId ?? Guid.Empty, RoleId, string.Empty))
            : new RouteParticipant(UserId ?? Guid.Empty, Role!.Value);
    }
}
