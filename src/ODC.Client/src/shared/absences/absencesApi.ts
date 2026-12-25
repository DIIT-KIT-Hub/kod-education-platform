import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { AbsenceRequestDto } from "@/shared/api/schema";

/** The longest note (matches MemberAbsence.NoteMaxLength). */
export const maxNoteLength = 300;

/** The longest absence, and how far ahead it may begin, in days (matches MemberAbsence.MaxDays). */
export const maxAbsenceDays = 366;

/**
 * The absences of a person that last or are planned, and those of others in which they stand in.
 * @param memberId The person.
 * @returns The query.
 */
export function absencesQuery(memberId: string) {
    return queryOptions({
        queryKey: ["absences", memberId],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/members/{memberId}/absences", { signal, params: { path: { memberId } } })),
        // Somebody the administrator does not manage: the card is left out.
        meta: { loadErrors: "refusal-is-content" },
    });
}

/**
 * Finds who may stand in for a person.
 * @param memberId The person.
 * @param term A part of the name or e-mail (at least two characters).
 * @returns The query.
 */
export function substitutesQuery(memberId: string, term: string) {
    return queryOptions({
        queryKey: ["absences", memberId, "substitutes", term],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/members/{memberId}/absences/substitutes", { signal, params: { path: { memberId }, query: { term } } }),
            ),
        enabled: term.length >= 2,
        staleTime: 60_000,
    });
}

/**
 * The changes of the absences.
 */
export const absencesApi = {
    record: (memberId: string, body: AbsenceRequestDto) =>
        unwrap(api.POST("/api/v1/members/{memberId}/absences", { params: { path: { memberId } }, body })),
    end: (memberId: string, id: string) =>
        unwrap(api.DELETE("/api/v1/members/{memberId}/absences/{id}", { params: { path: { memberId, id } } })),
};
