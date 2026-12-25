using ODC.Modules.Documents.Documents.External.Domain;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// The code of an invitation as people type it, and the life of the invitation behind it.
/// </summary>
public sealed class InvitationCodeTests
{
    /// <summary>
    /// The moment the invitations are made.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The day of <see cref="Now"/>.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public void A_code_is_read_as_it_was_written_and_as_people_type_it()
    {
        var code = new InvitationCode("MY-ORG", InvitationCode.Create());
        var written = code.ToString();

        Assert.Equal(code, InvitationCode.Read(written));
        Assert.Equal(code, InvitationCode.Read($"  {written.ToLowerInvariant()} "));
        Assert.Equal(code, InvitationCode.Read(written.Replace("MY-ORG-", "MY-ORG- ", StringComparison.Ordinal)));
        Assert.Equal(new InvitationCode("ORG", "0123456789ABCDEFGHJK11111"), InvitationCode.Read("ORG-O1234-56789-ABCDE-FGHJK-iLl1I"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ORG")]
    [InlineData("ORG-01234-56789-ABCDE-FGHJK")]
    [InlineData("01234-56789-ABCDE-FGHJK-MNPQR")]
    [InlineData("ORG-01234-56789-ABCDE-FGHJK-MNPQU")]
    public void Anything_else_is_no_code(string? text) => Assert.Null(InvitationCode.Read(text));

    [Fact]
    public void Two_codes_are_never_alike_and_nothing_has_the_hash_of_nothing()
    {
        var codes = Enumerable.Range(0, 100).Select(static _ => InvitationCode.Create()).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(100, codes.Count);
        Assert.All(codes, static c => Assert.Equal(InvitationCode.SecretLength, c.Length));
        Assert.False(Invitation().HasCode(InvitationCode.HashOfNothing));
    }

    [Fact]
    public void A_new_letter_kills_the_former_code_and_forgets_the_proof()
    {
        var invitation = Invitation();
        invitation.LetterQueued(Now);
        invitation.Identify("КНЕДП", "01", Now);
        Assert.Equal(ExternalInvitationState.Identified, invitation.State);

        invitation.Renew((InvitationCode.HashOf("SECOND"), "sealed"), Now.AddDays(14), Today);

        Assert.False(invitation.HasCode(InvitationCode.HashOf("FIRST")));
        Assert.True(invitation.HasCode(InvitationCode.HashOf("SECOND")));
        Assert.Equal(ExternalInvitationState.Pending, invitation.State);
        Assert.False(invitation.IsProvenWith("КНЕДП", "01"));
    }

    [Fact]
    public void Three_letters_a_day_and_more_the_next_one()
    {
        var invitation = Invitation();
        for (var letter = 1; letter < ExternalInvitation.MaxLettersPerDay; letter++)
        {
            Assert.True(invitation.MaySend(Today));
            invitation.Renew((InvitationCode.HashOf($"{letter}"), "sealed"), Now.AddDays(14), Today);
        }

        Assert.False(invitation.MaySend(Today));
        Assert.True(invitation.MaySend(Today.AddDays(1)));
    }

    [Fact]
    public void Twenty_keys_of_other_people_end_it()
    {
        var invitation = Invitation();
        for (var failure = 1; failure < ExternalInvitation.MaxFailedProofs; failure++)
        {
            Assert.False(invitation.CountFailedProof(Now));
        }

        Assert.True(invitation.CountFailedProof(Now));
        Assert.Equal(ExternalInvitationState.Revoked, invitation.State);
        Assert.False(invitation.IsLive);
    }

    /// <summary>
    /// An invitation with the code «FIRST».
    /// </summary>
    /// <returns>The invitation.</returns>
    private static ExternalInvitation Invitation()
        => new(Guid.NewGuid(), Guid.NewGuid(), Now, Guid.NewGuid(), (InvitationCode.HashOf("FIRST"), "sealed"), Now, Now.AddDays(14), Today);
}
