namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The registry holds no key of an organization's files (audit DB-01). Every organization gets one as it is registered,
/// so a missing one was lost — the row was changed past the cabinet, or the master database was restored without it —, and
/// a new key would leave its documents, chats and backups unreadable without a word. None is created: the organization
/// stays unavailable with this explanation (docs/ORGANIZATION-DATABASES.md).
/// </summary>
public sealed class OrganizationKeyMissingException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationKeyMissingException"/> class.
    /// </summary>
    public OrganizationKeyMissingException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationKeyMissingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public OrganizationKeyMissingException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationKeyMissingException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public OrganizationKeyMissingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationKeyMissingException"/> class.
    /// </summary>
    /// <param name="code">The organization's code.</param>
    /// <param name="id">The organization.</param>
    public OrganizationKeyMissingException(string code, Guid id)
        : base($"The registry holds no key of the files of the organization {code} (organizations.file_key is empty). A new key would make every file and backup of it unreadable, so none is created. "
            + $"Put the key back as the master's owner: UPDATE organizations SET file_key = '<fileKey>' WHERE id = '{id}', with fileKey from the manifest.json of any backup of this organization or from a backup of the master database "
            + "(the key is encrypted there with the same Data Protection keys), then start again (docs/ORGANIZATION-DATABASES.md).")
    {
    }
}
