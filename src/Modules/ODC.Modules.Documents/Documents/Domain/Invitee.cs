using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A person without an account whom an author asks to sign one document: how they are called, where the invitation goes,
/// and what the certificate of their key must carry — their taxpayer number, the code of their organization, or both; or, for
/// a key issued in the EU, the identifier of its certificate (<see cref="EuropeanIdentifier"/>), which stands in their place.
/// </summary>
/// <param name="Name">What the author calls them: a person or an organization.</param>
/// <param name="Email">The address of the invitation, normalized.</param>
/// <param name="TaxNumber">The taxpayer number (РНОКПП) the certificate must carry, if one is named.</param>
/// <param name="Edrpou">The code of the organization (ЄДРПОУ) the certificate must carry, if one is named.</param>
/// <param name="EuropeanIdentifier">
/// The identifier the certificate must carry when it was issued in the EU, or <see langword="null"/>: such a person signs in a
/// program of their own, and neither number is named then.
/// </param>
public sealed record Invitee(string Name, string Email, string? TaxNumber, string? Edrpou, string? EuropeanIdentifier = null)
{
    /// <summary>
    /// The longest name.
    /// </summary>
    public const int NameMaxLength = 300;

    /// <summary>
    /// How many people without an account one document asks.
    /// </summary>
    public const int MaxPerDocument = 10;

    /// <summary>
    /// Reads what an author typed.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="email">The e-mail address.</param>
    /// <param name="taxNumber">The taxpayer number, or nothing.</param>
    /// <param name="edrpou">The organization's code, or nothing.</param>
    /// <param name="europeanIdentifier">The identifier of a certificate issued in the EU, or nothing.</param>
    /// <returns>The person.</returns>
    /// <exception cref="DomainException">Something is missing or wrong.</exception>
    public static Invitee Read(string? name, string? email, string? taxNumber, string? edrpou, string? europeanIdentifier = null)
    {
        var known = Guard.Text(name, NameMaxLength, "Ім'я зовнішнього підписанта");
        var address = EmailAddress.Normalize(email) ?? throw new DomainException(EmailAddress.Refusal(email));
        var number = Platform.Shared.Domain.Users.TaxNumber.Normalize(taxNumber);
        var code = string.IsNullOrWhiteSpace(edrpou) ? null : EdrpouCode.Read(edrpou);
        if (Domain.EuropeanIdentifier.Read(europeanIdentifier) is { } identifier)
        {
            return number is null && code is null
                ? new Invitee(known, address, null, null, identifier)
                : throw new DomainException(Texts.T("Для підписанта з сертифікатом, виданим у ЄС, вкажіть лише ідентифікатор із сертифіката, без РНОКПП і коду ЄДРПОУ."));
        }

        if (number is null && code is null)
        {
            throw new DomainException(Texts.T("Вкажіть РНОКПП зовнішнього підписанта, код ЄДРПОУ його організації або обидва: за ними перевіряється його ключ."));
        }

        return new Invitee(known, address, number, code);
    }
}
