using ODC.Modules.Documents.Substitution.Commands.EndAbsence;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Documents.Substitution.Queries.ListAbsences;
using ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Substitution.Endpoints;

/// <summary>
/// The absences of the members of the organization.
/// </summary>
internal static class AbsencesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/members/{memberId}/absences</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAbsences(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/members/{{memberId:guid}}/absences")
            .WithTags("Absences")
            .MapEndpoint<ListAbsencesEndpoint>()
            .MapEndpoint<SearchSubstitutesEndpoint>()
            .MapEndpoint<RecordAbsenceEndpoint>()
            .MapEndpoint<EndAbsenceEndpoint>();
}
