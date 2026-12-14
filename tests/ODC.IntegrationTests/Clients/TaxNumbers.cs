using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// The binding of a person's taxpayer number to their account (review R2-V01): nobody signs a document or keeps a file
/// of the signing tool before they signed the cabinet's challenge with a key carrying their number.
/// </summary>
public static class TaxNumbers
{
    /// <summary>
    /// The weights of the first nine digits in the check digit (as <c>TaxNumber</c> checks it).
    /// </summary>
    private static readonly int[] Weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];

    /// <summary>
    /// The last number handed out by <see cref="Next"/>.
    /// </summary>
    private static int _last;

    /// <summary>
    /// A valid taxpayer number nobody of the run has: they start with 5, so they never meet the demo accounts' numbers
    /// (1234567899, 3000…) or one another — counted, never drawn at random (review R7-W08: a run is the same every time).
    /// </summary>
    /// <returns>Ten digits.</returns>
    public static string Next()
    {
        var digits = (500_000_000 + Interlocked.Increment(ref _last)).ToString("D9", CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            sum += Weights[i] * (digits[i] - '0');
        }

        return digits + ((((sum % 11) + 11) % 11) % 10).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Confirms the number of the signed-in person with a key, unless it is confirmed already (the host is shared by the
    /// tests of the collection).
    /// </summary>
    /// <param name="person">The person's client.</param>
    /// <param name="key">A qualified key whose certificate carries the person's number.</param>
    /// <param name="at">The signing time.</param>
    /// <returns>A task.</returns>
    public static async Task ConfirmAsync(ApiClient person, X509Certificate2 key, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(person);
        var challenge = await person.PostAsync<TaxNumberChallengeDto>("/api/v1/signing/tax-number/challenge", null);
        if (challenge.Confirmed)
        {
            return;
        }

        var signature = TestAuthority.SignEnveloped(key, Convert.FromBase64String(challenge.Data!), at);
        using var response = await person.PostAsync("/api/v1/signing/tax-number/confirmation", new ConfirmTaxNumberRequestDto(challenge.Challenge!, Convert.ToBase64String(signature)));
        await ApiClient.ExpectAsync(response, HttpStatusCode.NoContent);
    }
}
