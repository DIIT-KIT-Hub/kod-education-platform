using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What of a job is sealed or encrypted with Data Protection, a purpose per organization: the application role of an
/// organization writes the rows, but only the cabinet makes an order, a confirmation or a prepared file that opens.
/// </summary>
/// <param name="protection">Data Protection.</param>
internal sealed class JobSeals(IDataProtectionProvider protection)
{
    /// <summary>
    /// The purpose of the orders.
    /// </summary>
    private const string OrderPurpose = "ODC.Jobs.Order.v1";

    /// <summary>
    /// The purpose of the confirmations.
    /// </summary>
    private const string ConfirmationPurpose = "ODC.Jobs.Confirmation.v1";

    /// <summary>
    /// The purpose of the seals of prepared files.
    /// </summary>
    private const string ResultPurpose = "ODC.Jobs.Result.v1";

    /// <summary>
    /// The purpose of the encrypted parameters.
    /// </summary>
    private const string ParametersPurpose = "ODC.Jobs.Parameters.v1";

    /// <summary>
    /// The purpose of the encrypted reports.
    /// </summary>
    private const string ReportPurpose = "ODC.Jobs.Report.v1";

    /// <summary>
    /// The purpose of the seals of the requests.
    /// </summary>
    private const string RequestPurpose = "ODC.Jobs.Request.v1";

    /// <summary>
    /// The SHA-256 of a text, as the seals name it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The digest in hexadecimal.</returns>
    public static string HashOf(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>
    /// Seals an order.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <returns>The seal.</returns>
    public string Seal(JobOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Protect(OrderPurpose, order.OrganizationId, order.JobId, JsonSerializer.Serialize(order));
    }

    /// <summary>
    /// Seals a confirmation.
    /// </summary>
    /// <param name="organizationId">The organization of the job.</param>
    /// <param name="confirmation">The confirmation.</param>
    /// <returns>The seal.</returns>
    public string Seal(Guid organizationId, JobConfirmation confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        return Protect(ConfirmationPurpose, organizationId, confirmation.JobId, JsonSerializer.Serialize(confirmation));
    }

    /// <summary>
    /// Seals a prepared file.
    /// </summary>
    /// <param name="organizationId">The organization of the job.</param>
    /// <param name="file">The file.</param>
    /// <returns>The seal.</returns>
    public string Seal(Guid organizationId, PreparedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Protect(ResultPurpose, organizationId, file.JobId, JsonSerializer.Serialize(file));
    }

    /// <summary>
    /// Seals what a request with a key asked for: a digest of it, which outlives the order. Not in the clear: a search is short
    /// enough to be guessed.
    /// </summary>
    /// <param name="organizationId">The organization of the job.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="request">What was asked for.</param>
    /// <returns>The seal.</returns>
    public string SealRequest(Guid organizationId, Guid jobId, string request) => Protect(RequestPurpose, organizationId, jobId, HashOf(request));

    /// <summary>
    /// Whether a job was ordered by a request that asked for the same.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="request">What is asked for now.</param>
    /// <returns>Whether it was; also of a job that keeps no such seal (an earlier version ordered it).</returns>
    public bool IsRequestOf(Guid organizationId, BackgroundJob job, string request)
        => job.RequestSeal is null || string.Equals(Unprotect(RequestPurpose, organizationId, job.Id, job.RequestSeal), HashOf(request), StringComparison.Ordinal);

    /// <summary>
    /// Opens the order of a job.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The order, or <see langword="null"/> when the cabinet did not make it for this very job.</returns>
    public JobOrder? OpenOrder(Guid organizationId, BackgroundJob job) => Open<JobOrder>(OrderPurpose, organizationId, job.Id, job.OrderSeal);

    /// <summary>
    /// Opens the confirmation of an import.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The confirmation, or <see langword="null"/>.</returns>
    public JobConfirmation? OpenConfirmation(Guid organizationId, BackgroundJob job)
        => Open<JobConfirmation>(ConfirmationPurpose, organizationId, job.Id, job.ConfirmationSeal);

    /// <summary>
    /// Opens the seal of the prepared file of a job.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    public PreparedFile? OpenResult(Guid organizationId, BackgroundJob job) => Open<PreparedFile>(ResultPurpose, organizationId, job.Id, job.ResultSeal);

    /// <summary>
    /// Encrypts the parameters of a job.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>What is kept.</returns>
    public string ProtectParameters(Guid organizationId, Guid jobId, string parameters) => Protect(ParametersPurpose, organizationId, jobId, parameters);

    /// <summary>
    /// Reads the parameters of a job.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The parameters, or <see langword="null"/> when they do not read.</returns>
    public string? ReadParameters(Guid organizationId, BackgroundJob job) => Unprotect(ParametersPurpose, organizationId, job.Id, job.Parameters);

    /// <summary>
    /// Encrypts a report.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="report">The report as JSON.</param>
    /// <returns>What is kept.</returns>
    public string ProtectReport(Guid organizationId, Guid jobId, string report) => Protect(ReportPurpose, organizationId, jobId, report);

    /// <summary>
    /// Reads the report of a job.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The report as JSON, or <see langword="null"/> when there is none or it does not read.</returns>
    public string? ReadReport(Guid organizationId, BackgroundJob job) => Unprotect(ReportPurpose, organizationId, job.Id, job.Report);

    /// <summary>
    /// Encrypts a text of a job.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job: what was sealed for one opens for no other.</param>
    /// <param name="text">The text.</param>
    /// <returns>The protected text.</returns>
    private string Protect(string purpose, Guid organizationId, Guid jobId, string text) => ProtectorOf(purpose, organizationId, jobId).Protect(text);

    /// <summary>
    /// Decrypts a text of a job.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="text">The protected text.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private string? Unprotect(string purpose, Guid organizationId, Guid jobId, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            return ProtectorOf(purpose, organizationId, jobId).Unprotect(text);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens a seal.
    /// </summary>
    /// <typeparam name="T">What was sealed.</typeparam>
    /// <param name="purpose">The purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="seal">The seal.</param>
    /// <returns>What was sealed, or <see langword="null"/>.</returns>
    private T? Open<T>(string purpose, Guid organizationId, Guid jobId, string? seal)
        where T : class
    {
        try
        {
            return Unprotect(purpose, organizationId, jobId, seal) is { } json ? JsonSerializer.Deserialize<T>(json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The protector of a purpose, an organization and a job.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <returns>The protector.</returns>
    private IDataProtector ProtectorOf(string purpose, Guid organizationId, Guid jobId)
        => protection.CreateProtector(purpose, OrganizationSecrets.OwnerOf(organizationId), OrganizationSecrets.OwnerOf(jobId));
}
