import type { Schemas } from "@/test/factories";

/**
 * A long-term copy that was prolonged once.
 * @param overrides Changed fields.
 * @returns The copy.
 */
export function makeLongTermCopy(overrides: Partial<Schemas["LongTermCopyDto"]> = {}): Schemas["LongTermCopyDto"] {
    return {
        signatureId: "sig-1",
        format: "PAdES",
        originalSha256: "a".repeat(64),
        sha256: "b".repeat(64),
        size: 2048,
        stampCount: 2,
        lastStampedAt: "2026-12-20T10:00:00Z",
        authority: "КНЕДП Служба часу",
        verifiableUntil: "2028-12-20T10:00:00Z",
        renewAt: "2028-06-20T10:00:00Z",
        failure: null,
        failedAt: null,
        isDamaged: false,
        isAvailable: true,
        ...overrides,
    };
}
