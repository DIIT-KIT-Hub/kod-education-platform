using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Commands.EndAbsence;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Queries.ListAbsences;
using ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Substitution;

/// <summary>
/// The absences: who records them, who may stand in, and which ones exclude each other.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class AbsenceTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Today in Kyiv time on the clock of the world.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public async Task A_person_records_and_ends_an_absence_of_their_own()
    {
        var id = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, 5, "Відпустка")).Ok();

        var mine = (await World.As(World.SignerA).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Ok();
        var absence = Assert.Single(mine.Absences);
        Assert.Equal((id, World.SignerA2.Id, "Відпустка", true), (absence.Id, absence.Substitute.Id, absence.Note, absence.IsCurrent));
        var theirs = (await World.As(World.SignerA2).SendAsync(new ListAbsencesQuery(World.SignerA2.Id))).Ok();
        Assert.Null(Assert.Single(theirs.StandsInFor).Note);

        Assert.True((await World.As(World.SignerA).SendAsync(new EndAbsenceCommand(World.SignerA.Id, id))).IsSuccess);
        Assert.Empty((await World.As(World.SignerA).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Ok().Absences);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new EndAbsenceCommand(World.SignerA.Id, id))).Failure());
        Assert.Contains(AuditActions.AbsenceRecorded, World.Audit.Actions());
        Assert.Contains(AuditActions.AbsenceEnded, World.Audit.Actions());
    }

    [Fact]
    public async Task Absences_neither_overlap_nor_chain()
    {
        Assert.True((await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 2, 5)).IsSuccess);

        Assert.Equal(AbsenceDesk.OverlapCode, (await RecordAsync(World.SignerA, World.SignerA, World.SignerS, 5, 9)).Error!.Code);
        Assert.Equal(AbsenceDesk.SubstituteAbsentCode, (await RecordAsync(World.AuthorA, World.AuthorA, World.SignerA, 4, 4)).Error!.Code);
        Assert.Equal(AbsenceDesk.SubstituteOfOthersCode, (await RecordAsync(World.SignerA2, World.SignerA2, World.AuthorA, 0, 2)).Error!.Code);

        // The day after is free again, for everybody.
        Assert.True((await RecordAsync(World.SignerA, World.SignerA, World.SignerS, 6, 9)).IsSuccess);
        Assert.True((await RecordAsync(World.SignerA2, World.SignerA2, World.AuthorA, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task The_days_must_make_sense()
    {
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, -1, 3)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 3, 2)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, MemberAbsence.MaxDays)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, MemberAbsence.MaxDays + 1, MemberAbsence.MaxDays + 1)).Failure());
    }

    [Fact]
    public async Task A_substitute_holds_what_the_absent_person_may_be_asked_for()
    {
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.ReaderA, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.OutsiderA, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA, 0, 1)).Failure());

        var found = (await World.As(World.SignerA).SendAsync(new SearchSubstitutesQuery(World.SignerA.Id, "Ів"))).Ok();
        Assert.Empty(found);
        Assert.Equal(World.SignerA2.Id, Assert.Single((await World.As(World.SignerA).SendAsync(new SearchSubstitutesQuery(World.SignerA.Id, "Василенко"))).Ok()).Id);

        // A reader is never asked for a signature, so another reader is enough.
        Assert.True((await RecordAsync(World.ReaderA, World.ReaderA, World.UnitViewerHr, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task Only_whoever_manages_the_person_records_for_them_and_never_names_themselves()
    {
        var administrator = Administrator();

        Assert.Equal(ErrorType.NotFound, (await RecordAsync(World.SignerA2, World.SignerA, World.SignerA2, 0, 1)).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await RecordAsync(administrator, World.SignerB, World.SignerA2, 0, 1)).Failure());
        Assert.Equal(ErrorType.NotFound, (await RecordAsync(administrator, Guid.NewGuid(), World.SignerA2.Id, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(administrator, World.SignerA, administrator, 0, 1)).Failure());
        Assert.True((await RecordAsync(administrator, World.SignerA, World.SignerA2, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task A_guest_has_no_absences_here()
    {
        var guest = World.As(World.SignerA, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);

        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new RecordAbsenceCommand(World.SignerA.Id, World.SignerA2.Id, Today, Today, null))).Failure());
    }

    [Fact]
    public async Task The_notes_about_an_erased_person_go_and_the_absences_stay()
    {
        var token = TestContext.Current.CancellationToken;
        var own = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, 1, "Лікарняний")).Ok();
        var stoodIn = (await RecordAsync(World.ReaderA, World.ReaderA, World.SignerA, 10, 11, "Замість мене колега")).Ok();
        var other = (await RecordAsync(World.ReaderA, World.ReaderA, World.UnitViewerHr, 20, 21, "Відпустка")).Ok();

        await new AbsenceTraces().ForgetAsync(World.Db, [World.SignerA.Id], token);
        await World.Db.SaveChangesAsync(token);

        var notes = await World.Db.Set<MemberAbsence>().AsNoTracking().ToDictionaryAsync(static a => a.Id, static a => a.Note, token);
        Assert.Equal((3, "Відпустка"), (notes.Count, notes[other]));
        Assert.Null(notes[own]);
        Assert.Null(notes[stoodIn]);
    }

    private User Administrator()
    {
        var role = new Role("people", "Кадри", null, isSystem: false);
        role.SetPermissions([Permissions.Users.View, Permissions.Users.Manage, Permissions.Documents.View, Permissions.Documents.Sign]);
        World.World.Master.Roles.Add(role);
        World.World.Master.SaveChanges();
        return World.Person("people.a@example.com", "Мельник", "Марія", World.World.A, role);
    }

    private Task<Result<Guid>> RecordAsync(User actor, User member, User substitute, int from, int to, string? note = null)
        => RecordAsync(actor, member.Id, substitute.Id, from, to, note);

    private Task<Result<Guid>> RecordAsync(User actor, Guid memberId, Guid substituteId, int from, int to, string? note = null)
        => World.As(actor).SendAsync(new RecordAbsenceCommand(memberId, substituteId, Today.AddDays(from), Today.AddDays(to), note));
}
