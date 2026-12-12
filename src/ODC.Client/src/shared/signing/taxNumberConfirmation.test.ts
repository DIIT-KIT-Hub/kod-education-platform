import { describe, expect, it } from "vitest";
import { statementText, TaxNumberStatementUnreadable } from "./taxNumberConfirmation";

describe("statementText", () => {
    it("shows the statement exactly as its bytes are signed (review R2-W02)", () => {
        const text = "Заява про підтвердження РНОКПП\n\nКабінет: ODC, https://odc.example\nЧас (UTC): 2026-12-01T10:00:00Z\n";

        expect(statementText(new TextEncoder().encode(text))).toBe(text);
    });

    it("keeps a byte-order mark instead of hiding it", () => {
        const bytes = new Uint8Array([0xef, 0xbb, 0xbf, ...new TextEncoder().encode("Заява")]);

        expect(statementText(bytes)).toBe("﻿Заява");
    });

    it("refuses bytes that no text shows", () => {
        expect(() => statementText(new Uint8Array([0xff, 0xfe, 0x41]))).toThrow(TaxNumberStatementUnreadable);
        // An overlong encoding of "/" decodes to nothing a person could read as those bytes.
        expect(() => statementText(new Uint8Array([0xc0, 0xaf]))).toThrow(TaxNumberStatementUnreadable);
    });
});
