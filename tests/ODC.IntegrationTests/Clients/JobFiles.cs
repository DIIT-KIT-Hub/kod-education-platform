using System.Net;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// The exports and imports the background work of the application does: a test orders one, waits and takes the file.
/// </summary>
public static class JobFiles
{
    /// <summary>
    /// How long a test waits for a job.
    /// </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Orders an export, waits until it is ready and downloads it.
    /// </summary>
    /// <param name="client">The person.</param>
    /// <param name="address">The address of the export.</param>
    /// <param name="body">The filters.</param>
    /// <returns>The file.</returns>
    public static async Task<byte[]> ExportAsync(ApiClient client, string address, object body)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var ordered = await client.PostAsync(address, body);
        await ApiClient.ExpectAsync(ordered, HttpStatusCode.Accepted);
        var job = (await ordered.Content.ReadFromJsonAsync<JobDto>(ApiClient.Json, Token))!;
        var place = address[..address.IndexOf("/api/", StringComparison.Ordinal)];
        await WaitForAsync(client, job.Id, JobState.Succeeded, place);
        return await DownloadAsync(client, job.Id, place);
    }

    /// <summary>
    /// Downloads a prepared file.
    /// </summary>
    /// <param name="client">The owner.</param>
    /// <param name="id">The job.</param>
    /// <param name="place">The organization's part of the address (the person's own one when empty).</param>
    /// <returns>The file.</returns>
    public static async Task<byte[]> DownloadAsync(ApiClient client, Guid id, string place = "")
    {
        ArgumentNullException.ThrowIfNull(client);
        using var download = await client.GetAsync($"{place}/api/v1/jobs/{id}/file");
        await ApiClient.ExpectAsync(download, HttpStatusCode.OK);
        return await download.Content.ReadAsByteArrayAsync(Token);
    }

    /// <summary>
    /// Waits for a job to reach a state, asking once a second so that the limit of requests is never met; a job that ended
    /// otherwise fails at once.
    /// </summary>
    /// <param name="client">The owner.</param>
    /// <param name="id">The job.</param>
    /// <param name="state">The state awaited.</param>
    /// <param name="place">The organization's part of the address (the person's own one when empty).</param>
    /// <returns>The job in that state.</returns>
    public static Task<JobDto> WaitForAsync(ApiClient client, Guid id, JobState state, string place = "") => Eventually.GetAsync(
        async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), Token);
            var job = await client.GetAsync<JobDto>($"{place}/api/v1/jobs/{id}");
            Assert.False(job.State is JobState.Failed or JobState.Cancelled or JobState.Expired, $"The job ended as {job.State}: {job.Error}");
            return job.State == state ? job : null;
        },
        Patience,
        $"Job {id} is {state}");
}
