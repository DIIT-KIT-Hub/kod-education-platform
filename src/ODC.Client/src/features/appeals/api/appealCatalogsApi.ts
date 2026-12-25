import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { AppealTopicRequestDto, NonWorkingDayRequestDto } from "@/shared/api/schema";

/**
 * The topics of citizens' appeals, the inactive ones too.
 */
export const appealTopicsQuery = queryOptions({
    queryKey: ["appeals", "topics"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/appeal-topics", { signal })),
});

/**
 * The non-working days beside the weekends, the latest first.
 */
export const nonWorkingDaysQuery = queryOptions({
    queryKey: ["appeals", "non-working-days"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/non-working-days", { signal })),
});

/**
 * The changes of the topics.
 */
export const appealTopicsApi = {
    create: (body: AppealTopicRequestDto) => unwrap(api.POST("/api/v1/appeal-topics", { body })),
    update: (id: string, body: AppealTopicRequestDto) =>
        unwrap(api.PUT("/api/v1/appeal-topics/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/appeal-topics/{id}", { params: { path: { id } } })),
};

/**
 * The changes of the non-working days.
 */
export const nonWorkingDaysApi = {
    create: (body: NonWorkingDayRequestDto) => unwrap(api.POST("/api/v1/non-working-days", { body })),
    update: (id: string, body: NonWorkingDayRequestDto) =>
        unwrap(api.PUT("/api/v1/non-working-days/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/non-working-days/{id}", { params: { path: { id } } })),
};
