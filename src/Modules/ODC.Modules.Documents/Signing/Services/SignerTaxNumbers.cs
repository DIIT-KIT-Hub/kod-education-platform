using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The taxpayer number (РНОКПП) a person signs under. A signature is the signer's only when the certificate carries the
/// number an administrator entered in the account (<see cref="DocumentSignatureVerifier"/>); without one nobody signs
/// (a name alone would let a namesake's key pass, review C1), and the person learns it before reading their key.
/// </summary>
/// <param name="master">The master database (the accounts).</param>
internal sealed class SignerTaxNumbers(MasterDbContext master)
{
    /// <summary>
    /// The error code of "the account has no taxpayer number" (the signing window shows the message in its step).
    /// </summary>
    public const string RequiredCode = "tax_number_required";

    /// <summary>
    /// Reads the taxpayer number of the account, refusing the signature when there is none.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or <see cref="RequiredCode"/>.</returns>
    public async Task<Result<string>> RequireAsync(Guid userId, CancellationToken cancellationToken)
    {
        var taxNumber = await master.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(static u => u.TaxNumber)
            .FirstOrDefaultAsync(cancellationToken);
        if (taxNumber is { Length: > 0 })
        {
            return taxNumber;
        }

        return new Error(
            RequiredCode,
            Texts.T("У Вашому обліковому записі не вказано РНОКПП, тому підписати не можна: сервер приймає лише підпис ключем, у сертифікаті якого Ваш РНОКПП. Попросіть адміністратора кабінету внести його у Вашу картку працівника."),
            ErrorType.Forbidden);
    }
}
