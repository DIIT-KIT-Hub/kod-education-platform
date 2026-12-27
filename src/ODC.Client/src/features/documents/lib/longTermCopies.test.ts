import { describe, expect, it } from "vitest";
import type { LongTermCopyAbsence, LongTermCopyFailure } from "@/shared/api/schema";
import { makeLongTermCopy } from "@/features/documents/testing/longTermCopies";
import { copyAbsenceTexts, copyFailureTexts, showsCopies } from "./longTermCopies";

/** Every reason of the API why there is no copy. */
const absences: readonly LongTermCopyAbsence[] = [
    "Off",
    "NotSigned",
    "Imported",
    "FormatNotSupported",
    "CaseNotClosed",
    "CaseInDestruction",
    "RetentionUndecided",
    "Pending",
];

/** Every failure of the API. */
const failures: readonly LongTermCopyFailure[] = [
    "AuthorityUnavailable",
    "AuthorityNotAllowed",
    "AuthorityRefused",
    "StampInvalid",
    "AuthorityUntrusted",
    "StatusUnknown",
    "CertificateRevoked",
    "DataMissing",
    "Lapsed",
    "OriginalDamaged",
    "Unreadable",
    "Encrypted",
    "TooLarge",
    "LimitReached",
    "CheckFailed",
    "NotNeeded",
];

/** What the cabinet never promises of a copy. */
const promises = /назавжди|гарант|вічн|кваліфікован|B-LTA|ЄС/iu;

describe("the texts of the long-term copies", () => {
    it.each(absences)("explains the absence %s", (absence) => {
        expect(copyAbsenceTexts[absence].message).toMatch(/\.$/u);
        expect(copyAbsenceTexts[absence].message).not.toMatch(promises);
    });

    it.each(failures)("explains the failure %s", (failure) => {
        expect(copyFailureTexts[failure].message).toMatch(/\.$/u);
        expect(copyFailureTexts[failure].message).not.toMatch(promises);
    });

    it("shows nothing without an answer, while the service is off and to whom the server tells nothing", () => {
        expect(showsCopies(undefined)).toBe(false);
        expect(showsCopies({ absence: "Off", copies: [] })).toBe(false);
        expect(showsCopies({ absence: null, copies: [] })).toBe(false);
        expect(showsCopies({ absence: "Pending", copies: [] })).toBe(true);
        expect(showsCopies({ absence: null, copies: [makeLongTermCopy()] })).toBe(true);
    });
});
