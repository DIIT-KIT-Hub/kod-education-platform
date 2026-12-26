import { ApiError } from "@/shared/api/problem";

/**
 * Whether the server refused a change because what it was made from has changed since: somebody saved a newer version.
 * @param failure What the request failed with.
 * @returns True for such a refusal alone.
 */
export function isStaleChange(failure: unknown): boolean {
    return failure instanceof ApiError && failure.status === 409 && failure.code === "concurrency";
}
