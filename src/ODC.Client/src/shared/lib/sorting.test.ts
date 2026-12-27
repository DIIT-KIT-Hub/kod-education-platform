import { describe, expect, it } from "vitest";
import { compareValues, momentOf, sortRows } from "./sorting";

describe("compareValues", () => {
    it("orders texts by the Ukrainian alphabet, whatever the case", () => {
        const words = ["їжак", "Ґанок", "гора", "ірис", "Єнот", "ехо", "зима", "Ива"];
        expect([...words].sort(compareValues)).toEqual(["гора", "Ґанок", "ехо", "Єнот", "зима", "Ива", "ірис", "їжак"]);
    });

    it("reads the digits of a text as a number", () => {
        expect(["Наказ 10", "Наказ 9", "Наказ 100"].sort(compareValues)).toEqual(["Наказ 9", "Наказ 10", "Наказ 100"]);
    });

    it("orders numbers, flags and moments by their value", () => {
        expect(compareValues(9, 10)).toBeLessThan(0);
        expect(compareValues(false, true)).toBeLessThan(0);
        expect(compareValues(new Date("2026-12-27T10:00:00Z"), new Date("2026-12-27T09:00:00Z"))).toBeGreaterThan(0);
    });
});

describe("sortRows", () => {
    /** A row of the test list. */
    interface Row {
        /** The name. */
        readonly name: string;
        /** The size, when known. */
        readonly size: number | null;
    }

    const rows: readonly Row[] = [
        { name: "б", size: 20 },
        { name: "а", size: null },
        { name: "в", size: 5 },
        { name: "г", size: 20 },
    ];

    it("sorts ascending and descending without changing the list it was given", () => {
        expect(sortRows(rows, (row) => row.name, false).map((row) => row.name)).toEqual(["а", "б", "в", "г"]);
        expect(sortRows(rows, (row) => row.name, true).map((row) => row.name)).toEqual(["г", "в", "б", "а"]);
        expect(rows.map((row) => row.name)).toEqual(["б", "а", "в", "г"]);
    });

    it("keeps rows with nothing in the column last in both directions", () => {
        expect(sortRows(rows, (row) => row.size, false).map((row) => row.name)).toEqual(["в", "б", "г", "а"]);
        expect(sortRows(rows, (row) => row.size, true).map((row) => row.name)).toEqual(["б", "г", "в", "а"]);
    });

    it("keeps equal rows in the order the list came in", () => {
        expect(sortRows(rows, () => "однаково", true).map((row) => row.name)).toEqual(["б", "а", "в", "г"]);
    });

    it.each([undefined, "", Number.NaN, new Date("ніколи")])("takes %s for nothing", (nothing) => {
        const sorted = sortRows([{ value: nothing }, { value: 1 }], (row) => row.value, true);
        expect(sorted.map((row) => row.value)).toEqual([1, nothing]);
    });
});

describe("momentOf", () => {
    it("compares moments written with different offsets", () => {
        const earlier = momentOf("2026-12-27T12:00:00+02:00");
        const later = momentOf("2026-12-27T10:30:00+00:00");
        expect(earlier).not.toBeNull();
        expect(later).not.toBeNull();
        expect((earlier ?? 0) < (later ?? 0)).toBe(true);
    });

    it.each([null, undefined, "", "не дата"])("is nothing for %s", (value) => {
        expect(momentOf(value)).toBeNull();
    });
});
