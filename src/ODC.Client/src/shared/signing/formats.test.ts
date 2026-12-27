import { describe, expect, it } from "vitest";
import {
    algorithms,
    asLevel,
    availableFormats,
    breaksChain,
    defaultLevel,
    defaultRouteFormat,
    effectivePackaging,
    formats,
    isXmlFile,
    levelName,
    levels,
    levelsOf,
    packagings,
    packagingProblem,
    packagingsOf,
    preferredFormat,
    routeFormats,
    signatureFileName,
    signatureKind,
    signatureName,
} from "./formats";

/**
 * The Ukrainian source of a descriptor (the catalog keys are the texts themselves).
 * @param descriptor The descriptor.
 * @param descriptor.message Its source text.
 * @returns The text.
 */
const source = (descriptor: { readonly message?: string | undefined }) => descriptor.message;

describe("the options of a qualified signature", () => {
    it("offers every format with its description, ASiC-E recommended", () => {
        expect(formats.map((format) => format.id)).toEqual(["XAdES", "PAdES", "CAdES", "AsicE", "AsicS"]);
        expect(formats.map((format) => source(format.label))).toEqual([
            "XAdES. Дані та підпис зберігаються в XML-файлі (*.xml)",
            "PAdES. Дані та підпис зберігаються в PDF-файлі (*.pdf)",
            "CAdES. Дані та підпис зберігаються в CMS-файлі (*.p7s)",
            "ASiC-E. Дані та підпис зберігаються в архіві (розширений формат)",
            "ASiC-S. Дані та підпис зберігаються в архіві (простий формат)",
        ]);
        expect(formats.filter((format) => format.recommended).map((format) => format.id)).toEqual(["AsicE"]);
    });

    it("offers the algorithms and the types of signature with their names", () => {
        expect(algorithms.map((item) => [item.id, source(item.title)])).toEqual([
            ["DSTU7564", "ДСТУ 4145 з ДСТУ 7564"],
            ["GOST34311", "ДСТУ 4145 з ГОСТ 34.311"],
        ]);
        expect(packagings.map((item) => [item.id, source(item.title)])).toEqual([
            ["Detached", "Підпис та дані в окремих файлах (detached)"],
            ["Enveloped", "Підпис та дані в одному файлі (enveloped)"],
        ]);
    });

    it("offers every level of each kind, highest first", () => {
        expect(levels.CAdES.map((item) => [item.id, source(item.title)])).toEqual([
            ["XL-CSK", "CAdES-X Long — довгостроковий, з повними даними надавача для перевірки"],
            ["XL", "CAdES-X Long — довгостроковий, з повними даними для перевірки"],
            ["C", "CAdES-C — додається посилання на повні дані для перевірки"],
            ["T", "CAdES-T — додається позначка часу"],
            ["BES", "CAdES-BES — базова перевірка достовірності й цілісності даних"],
        ]);
        expect(levels.XAdES.map((item) => [item.id, source(item.title)])).toEqual([
            ["B-LTA", "XAdES-B-LTA — підпис для тривалого (архівного) зберігання"],
            ["B-LT", "XAdES-B-LT — додаються повні дані для перевірки"],
            ["B-T", "XAdES-B-T — додається позначка часу"],
            ["B-B", "XAdES-B-B — базова перевірка достовірності й цілісності даних"],
        ]);
        expect(levels.PAdES.map((item) => [item.id, source(item.title)])).toEqual([
            ["B-LTA", "PAdES-B-LTA — підпис для тривалого (архівного) зберігання"],
            ["B-LT", "PAdES-B-LT — додаються повні дані для перевірки"],
            ["B-T", "PAdES-B-T — додається позначка часу"],
            ["B-B", "PAdES-B-B — базова перевірка достовірності й цілісності даних"],
        ]);
    });

    it.each([
        ["CAdES", null, ["XL-CSK", "XL", "C", "T", "BES"]],
        ["XAdES", null, ["B-LTA", "B-LT", "B-T", "B-B"]],
        ["PAdES", null, ["B-LTA", "B-LT", "B-T", "B-B"]],
        ["AsicE", "B-LT", ["B-LTA", "B-LT", "B-T", "B-B"]],
        ["AsicE", "T", ["XL-CSK", "XL", "C", "T", "BES"]],
        ["AsicS", "XL-CSK", ["XL-CSK", "XL", "C", "T", "BES"]],
        ["AsicS", "B-B", ["B-LTA", "B-LT", "B-T", "B-B"]],
    ] as const)("%s with %s offers the levels %j", (format, level, expected) => {
        expect(levelsOf(format, level).map((item) => item.id)).toEqual(expected);
    });

    it("takes the kind of signature inside ASiC from the level", () => {
        expect(signatureKind("AsicS", "XL-CSK")).toBe("CAdES");
        expect(signatureKind("AsicE", "B-LTA")).toBe("XAdES");
        expect(signatureKind("PAdES", "B-LT")).toBe("PAdES");
        expect(signatureKind("CAdES", "B-LT")).toBe("CAdES");
    });
});

describe("levels", () => {
    it.each([
        ["CAdES", "XL-CSK"],
        ["AsicS", "XL-CSK"],
        ["XAdES", "B-LT"],
        ["PAdES", "B-LT"],
        ["AsicE", "B-LT"],
    ] as const)("%s defaults to %s", (format, expected) => {
        expect(defaultLevel(format)).toBe(expected);
        expect(asLevel(format, null)).toBe(expected);
    });

    it("keeps a level that fits the format and falls back to the format's default otherwise", () => {
        expect(asLevel("CAdES", "T")).toBe("T");
        expect(asLevel("CAdES", "B-LT")).toBe("XL-CSK");
        expect(asLevel("PAdES", "XL")).toBe("B-LT");
        expect(asLevel("PAdES", "B-LTA")).toBe("B-LTA");
        expect(asLevel("AsicE", "BES")).toBe("BES");
        expect(asLevel("AsicS", "B-T")).toBe("B-T");
        expect(asLevel("AsicE", "constructor")).toBe("B-LT");
    });

    it("names the levels briefly", () => {
        expect(levelName("CAdES", "XL-CSK")).toBe("CAdES-X Long (повні дані надавача)");
        expect(levelName("CAdES", "XL")).toBe("CAdES-X Long");
        expect(levelName("CAdES", "C")).toBe("CAdES-C");
        expect(levelName("AsicS", "T")).toBe("CAdES-T");
        expect(levelName("CAdES", "BES")).toBe("CAdES-BES");
        expect(levelName("XAdES", "B-LT")).toBe("XAdES-B-LT");
        expect(levelName("AsicE", "B-B")).toBe("XAdES-B-B");
        expect(levelName("PAdES", "B-LTA")).toBe("PAdES-B-LTA");
        expect(levelName("CAdES", "B-LT")).toBe("B-LT");
        expect(levelName("PAdES", "X")).toBe("X");
        expect(levelName("PAdES", null)).toBe("");
    });

    it("names a signature by its level, a container by both", () => {
        expect(signatureName("CAdES", "T")).toBe("CAdES-T");
        expect(signatureName("PAdES", "B-LT")).toBe("PAdES-B-LT");
        expect(signatureName("AsicE", "B-LT")).toBe("ASiC-E XAdES-B-LT");
        expect(signatureName("AsicS", "XL")).toBe("ASiC-S CAdES-X Long");
        expect(signatureName("CAdES", "B-LT")).toBe("CAdES B-LT");
        expect(signatureName("CAdES", "E-A")).toBe("CAdES з архівною позначкою часу");
        expect(signatureName("PAdES", null)).toBe("PAdES");
    });
});

describe("the chain of a route", () => {
    it("annuls the signatures for another format, packaging or kind of signature inside ASiC", () => {
        expect(
            breaksChain(
                { format: "CAdES", packaging: "Detached", level: "XL" },
                { format: "PAdES", packaging: "Enveloped", level: "B-LT" },
            ),
        ).toBe(true);
        expect(
            breaksChain({ format: "CAdES", packaging: "Detached", level: "XL" }, { format: "CAdES", packaging: "Enveloped", level: "XL" }),
        ).toBe(true);
        expect(
            breaksChain(
                { format: "AsicE", packaging: "Enveloped", level: "B-LT" },
                { format: "AsicE", packaging: "Enveloped", level: "XL-CSK" },
            ),
        ).toBe(true);
    });

    it("annuls them when the document begins to go to the EU, and keeps them afterwards", () => {
        const usual = { format: "PAdES", packaging: "Enveloped", level: "B-LT" } as const;
        expect(breaksChain(usual, { ...usual, international: true })).toBe(true);
        expect(breaksChain({ ...usual, international: true }, { ...usual, level: "B-LTA", international: true })).toBe(false);
        expect(breaksChain({ ...usual, international: true }, usual)).toBe(false);
    });

    it("keeps them for another level of the same kind", () => {
        expect(
            breaksChain({ format: "CAdES", packaging: "Detached", level: "XL" }, { format: "CAdES", packaging: "Detached", level: "T" }),
        ).toBe(false);
        expect(
            breaksChain(
                { format: "AsicS", packaging: "Enveloped", level: "XL-CSK" },
                { format: "AsicS", packaging: "Enveloped", level: "BES" },
            ),
        ).toBe(false);
        expect(
            breaksChain(
                { format: "PAdES", packaging: "Enveloped", level: "B-LT" },
                { format: "PAdES", packaging: "Enveloped", level: "B-LTA" },
            ),
        ).toBe(false);
    });
});

describe("a route for recipients in the EU", () => {
    it("takes PAdES and ASiC-E alone, whatever the route had", () => {
        expect(routeFormats(true, "XAdES", true)).toEqual(["PAdES", "AsicE"]);
        expect(routeFormats(false, "CAdES", true)).toEqual(["AsicE"]);
        expect([defaultRouteFormat(true, true), defaultRouteFormat(false, true), defaultRouteFormat(false)]).toEqual([
            "PAdES",
            "AsicE",
            "CAdES",
        ]);
    });

    it("takes only the levels with the data for long-term validation", () => {
        expect(levelsOf("PAdES", "B-LT", true).map((item) => item.id)).toEqual(["B-LTA", "B-LT"]);
        expect(asLevel("AsicE", "B-LTA", true)).toBe("B-LTA");
        expect(asLevel("AsicE", "XL-CSK", true)).toBe("B-LT");
        expect(asLevel("PAdES", "B-T", true)).toBe("B-LT");
    });
});

describe("availableFormats", () => {
    it("offers PAdES only for PDF files", () => {
        expect(availableFormats(["order.pdf"], null)).toEqual(["XAdES", "PAdES", "CAdES", "AsicE", "AsicS"]);
        expect(availableFormats(["order.docx"], null)).toEqual(["XAdES", "CAdES", "AsicE", "AsicS"]);
    });

    it("offers only multi-file formats for several files", () => {
        expect(availableFormats(["a.pdf", "b.pdf"], null)).toEqual(["XAdES", "AsicE"]);
    });

    it("keeps the format of the first signature", () => {
        expect(availableFormats(["order.pdf"], { format: "CAdES", packaging: "Enveloped", level: "XL-CSK" })).toEqual(["CAdES"]);
    });

    it("offers a route the cumulative formats only: no XAdES nor ASiC-S, which the library appends nothing to", () => {
        expect(routeFormats(true)).toEqual(["PAdES", "CAdES", "AsicE"]);
        expect(routeFormats(false)).toEqual(["CAdES", "AsicE"]);
        expect(routeFormats(false, "PAdES")).toEqual(["CAdES", "AsicE"]);
    });

    it("keeps the XAdES or ASiC-S an earlier version set for a route", () => {
        expect(routeFormats(false, "AsicS")).toEqual(["CAdES", "AsicE", "AsicS"]);
        expect(routeFormats(true, "XAdES")).toEqual(["XAdES", "PAdES", "CAdES", "AsicE"]);
    });

    it("prefers the chosen format, else the recommended ASiC-E", () => {
        expect(preferredFormat("PAdES", ["XAdES", "PAdES", "CAdES", "AsicE", "AsicS"])).toBe("PAdES");
        expect(preferredFormat("PAdES", ["XAdES", "CAdES", "AsicE", "AsicS"])).toBe("AsicE");
        expect(preferredFormat("AsicE", ["CAdES"])).toBe("CAdES");
    });
});

describe("signature file names", () => {
    it.each([
        ["CAdES", ["order.pdf"], "order.pdf.p7s"],
        ["PAdES", ["order.pdf"], "order.pdf"],
        ["XAdES", ["a.txt", "b.txt"], "signature.xml"],
        ["AsicS", ["order.docx"], "order.docx.asics"],
        ["AsicE", ["a.txt", "b.txt"], "a.asice"],
    ] as const)("%s of %j is %s", (format, names, expected) => {
        expect(signatureFileName(format, names)).toBe(expected);
    });

    it("signs containers enveloped whatever was chosen", () => {
        expect(effectivePackaging("AsicE", "Detached")).toBe("Enveloped");
        expect(effectivePackaging("PAdES", "Detached")).toBe("Enveloped");
        expect(effectivePackaging("CAdES", "Detached")).toBe("Detached");
        expect(effectivePackaging("CAdES", "Enveloped")).toBe("Enveloped");
    });
});

describe("XAdES enveloped", () => {
    it("is always offered, as Дія offers it, beside detached", () => {
        expect(packagingsOf("XAdES").map((item) => item.id)).toEqual(["Detached", "Enveloped"]);
        expect(packagingsOf("CAdES").map((item) => item.id)).toEqual(["Detached", "Enveloped"]);
        expect(packagingsOf("PAdES")).toEqual([]);
        expect(packagingsOf("AsicS")).toEqual([]);
        expect(packagingsOf("AsicE")).toEqual([]);
    });

    it("keeps the chosen packaging: nothing turns detached behind the user's back", () => {
        expect(effectivePackaging("XAdES", "Enveloped")).toBe("Enveloped");
        expect(effectivePackaging("XAdES", "Detached")).toBe("Detached");
    });

    it("signs one XML file only, and says why otherwise", () => {
        expect(packagingProblem("XAdES", "Enveloped", 1, true)).toBeNull();
        expect(packagingProblem("XAdES", "Enveloped", 0, false)).toBeNull();
        expect(packagingProblem("XAdES", "Detached", 3, false)).toBeNull();
        expect(packagingProblem("CAdES", "Enveloped", 1, false)).toBeNull();
        expect(packagingProblem("XAdES", "Enveloped", 1, false)?.message).toContain("Оберіть файл XML");
        expect(packagingProblem("XAdES", "Enveloped", 2, false)?.message).toContain("Кілька файлів");
    });

    it.each([
        ["order.xml", undefined, true],
        ["ORDER.XML", "", true],
        ["order", "application/xml", true],
        ["order", "text/xml; charset=utf-8", true],
        ["feed", "application/atom+xml", true],
        ["order.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", false],
        ["order.xml.pdf", "application/pdf", false],
        ["order.txt", null, false],
    ] as const)("%s (%s) is XML: %s", (name, contentType, expected) => {
        expect(isXmlFile(name, contentType)).toBe(expected);
    });
});
