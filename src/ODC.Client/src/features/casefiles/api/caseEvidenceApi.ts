import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { CaseEvidenceCheckDto } from "@/shared/api/schema";
import { caseFileKeys } from "./caseFilesApi";

/**
 * The evidence record of a closed case.
 * @param id The case.
 * @returns The query.
 */
export function caseEvidenceQuery(id: string) {
    return queryOptions({
        queryKey: [...caseFileKeys.all, "evidence", id] as const,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/case-files/{id}/evidence", { signal, params: { path: { id } } })),
    });
}

/**
 * Verifies the evidence record of a case against the files the cabinet keeps.
 * @param id The case.
 * @returns What was found.
 */
export function verifyCaseEvidence(id: string): Promise<CaseEvidenceCheckDto> {
    return unwrap(api.POST("/api/v1/case-files/{id}/evidence/verification", { params: { path: { id } } }));
}
