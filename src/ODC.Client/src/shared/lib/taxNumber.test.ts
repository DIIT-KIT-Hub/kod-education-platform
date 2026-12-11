import { describe, expect, it } from "vitest";
import { hasTaxNumberCheckDigit } from "./taxNumber";

describe("hasTaxNumberCheckDigit", () => {
    it.each(["1234567899", "2222222225", "3333333332"])("accepts %s", (value) => {
        expect(hasTaxNumberCheckDigit(value)).toBe(true);
    });

    it.each(["1234567890", "2222222222", "1234567989", "12345", "12345678a9", ""])("refuses %s", (value) => {
        expect(hasTaxNumberCheckDigit(value)).toBe(false);
    });
});
