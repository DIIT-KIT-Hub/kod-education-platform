using System.Net;
using System.Text.Json;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// What a browser with device-bound sessions (W3C Device Bound Session Credentials) sends by itself.
/// </summary>
internal static class DeviceSessions
{
    /// <summary>
    /// Sends the proof of a new key, as the browser does after a sign-in that offered the binding.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="proof">The proof, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> RegisterAsync(ApiClient client, string? proof)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, DeviceHeaders.RegistrationPath);
        if (proof is not null)
        {
            request.Headers.Add(DeviceHeaders.Response, $"\"{proof}\"");
        }

        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Renews a sign-in, as the browser does when the access cookie is over.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="id">The session it names, or <see langword="null"/> for none.</param>
    /// <param name="proof">The proof, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> RenewAsync(ApiClient client, Guid? id, string? proof)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, DeviceHeaders.RefreshPath);
        if (id is { } session)
        {
            request.Headers.Add(DeviceHeaders.SessionId, $"\"{session:D}\"");
        }

        if (proof is not null)
        {
            request.Headers.Add(DeviceHeaders.Response, $"\"{proof}\"");
        }

        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads the challenge an answer brings for the next renewal.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="id">The session it must be for.</param>
    /// <returns>The challenge.</returns>
    public static string ChallengeOf(HttpResponseMessage response, Guid id)
    {
        ArgumentNullException.ThrowIfNull(response);
        var parts = Assert.Single(response.Headers.GetValues(DeviceHeaders.Challenge)).Split(';');
        Assert.Equal($"id=\"{id:D}\"", parts[1]);
        return parts[0].Trim('"');
    }

    /// <summary>
    /// Binds a sign-in to a device and renews it once with the key: from then on nothing else renews it.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="device">Its device.</param>
    /// <param name="offered">The challenge of the offer.</param>
    /// <returns>The sign-in and the challenge of its next renewal.</returns>
    public static async Task<(Guid Id, string Challenge)> BindAndConfirmAsync(ApiClient client, SoftwareDevice device, string offered)
    {
        ArgumentNullException.ThrowIfNull(device);
        using var bound = await RegisterAsync(client, device.Prove(offered, withKey: true));
        await ApiClient.ExpectAsync(bound, HttpStatusCode.OK);
        using var instructions = JsonDocument.Parse(await bound.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = instructions.RootElement.GetProperty("session_identifier").GetGuid();
        using var renewed = await RenewAsync(client, id, device.Prove(ChallengeOf(bound, id), withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
        return (id, ChallengeOf(renewed, id));
    }
}
