import { describe, expect, it } from "vitest";
import { bytes } from "@/test/pdf";
import { changesOnlyDates } from "./pdfMetadata";
import { PdfBudget, PdfStructureError, pdfLimits } from "./pdfStructure";

/** The namespaces of the metadata. */
const namespaces =
    'xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:dc="http://purl.org/dc/elements/1.1/" ' +
    'xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:stEvt="http://ns.adobe.com/xap/1.0/sType/ResourceEvent#"';

/**
 * XMP metadata with a title and the given properties.
 * @param title The title.
 * @param properties More properties of the description.
 * @param attributes More attributes of the description.
 * @returns The XML.
 */
const xmp = (title: string, properties = "", attributes = "") =>
    `<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF ${namespaces}>` +
    `<rdf:Description rdf:about=""${attributes}>\n  <dc:title><rdf:Alt><rdf:li xml:lang="x-default">${title}</rdf:li></rdf:Alt></dc:title>${properties}</rdf:Description>` +
    `</rdf:RDF></x:xmpmeta><?xpacket end="w"?>`;

/**
 * Compares two metadata texts.
 * @param was The signed version's.
 * @param now The update's.
 * @returns Whether only the changing properties differ.
 */
const compare = (was: string, now: string) => changesOnlyDates(bytes(was), bytes(now), new PdfBudget());

describe("changesOnlyDates", () => {
    it("lets the dates, tools, producer, instance and history change", () => {
        const signed = xmp("Pay 100", "<xmp:ModifyDate>2026-12-01</xmp:ModifyDate>", ' xmp:CreatorTool="Word"');
        expect(compare(signed, signed)).toBe(true);
        expect(compare(signed, xmp("Pay 100", "<xmp:ModifyDate>2026-12-06</xmp:ModifyDate>", ' xmp:CreatorTool="IIT"'))).toBe(true);
        const history =
            '<xmpMM:History><rdf:Seq><rdf:li rdf:parseType="Resource"><stEvt:action>saved</stEvt:action></rdf:li>' +
            '<rdf:li><rdf:Description stEvt:action="saved" stEvt:when="2026-12-06"/></rdf:li></rdf:Seq></xmpMM:History>';
        expect(compare(signed, xmp("Pay 100", `<xmp:ModifyDate>2026-12-06</xmp:ModifyDate>${history}`, ' xmp:CreatorTool="IIT"'))).toBe(
            true,
        );
        expect(
            compare(
                xmp("Pay 100"),
                xmp("Pay 100", '<xmp:CreatorTool><rdf:Alt><rdf:li xml:lang="x-default">IIT</rdf:li></rdf:Alt></xmp:CreatorTool>'),
            ),
        ).toBe(true);
    });

    it("reads entities and character references as a viewer does", () => {
        expect(compare(xmp("Pay &amp; 100"), xmp("Pay &#38; 100", "<xmp:MetadataDate>2026</xmp:MetadataDate>"))).toBe(true);
        expect(compare(xmp("Pay 100"), xmp("Pay &#x31;00", "<xmp:MetadataDate>2026</xmp:MetadataDate>"))).toBe(true);
        expect(compare(xmp("Pay 100"), xmp("Pay &unknown; 100"))).toBe(false);
    });

    it("refuses anything else, at any depth", () => {
        const date = (inside: string) => xmp("Pay 100", `<xmp:ModifyDate>2026-12-06${inside}</xmp:ModifyDate>`);
        expect(compare(xmp("Pay 100"), xmp("Pay 900")), "another title").toBe(false);
        expect(
            compare(xmp("Pay 100"), date('<dc:title><rdf:Alt><rdf:li xml:lang="x-default">Pay 900</rdf:li></rdf:Alt></dc:title>')),
            "a title in a date",
        ).toBe(false);
        expect(compare(xmp("Pay 100"), date('<rdf:Description dc:title="Pay 900"/>')), "a title as an attribute in a date").toBe(false);
        expect(compare(xmp("Pay 100"), date('<rdf:Description rdf:about=""/>')), "another attribute in a date").toBe(false);
        expect(compare(xmp("Pay 100"), xmp("Pay 100", "", ' dc:creator="Somebody"')), "another attribute").toBe(false);
        expect(compare(xmp("Pay 100"), xmp("Pay 100", "<dc:description>900</dc:description>")), "another property").toBe(false);
    });

    it("lets a property change only where properties stand (R3-V05)", () => {
        // A date or a tool written inside an unchanging property is part of it: its element and its attributes are
        // compared like the rest of the title.
        const title = (inside: string, attributes = "") =>
            `<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?><x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF ${namespaces}>` +
            `<rdf:Description rdf:about=""><dc:title${attributes}><rdf:Alt><rdf:li xml:lang="x-default">Pay 100${inside}</rdf:li></rdf:Alt></dc:title></rdf:Description>` +
            `</rdf:RDF></x:xmpmeta><?xpacket end="w"?>`;
        expect(compare(title(""), title(""))).toBe(true);
        expect(
            compare(title("<xmp:ModifyDate>1</xmp:ModifyDate>"), title("<xmp:ModifyDate>9</xmp:ModifyDate>")),
            "a date element in the title",
        ).toBe(false);
        expect(
            compare(title("", ' xmp:CreatorTool="Word"'), title("", ' xmp:CreatorTool="Pay 900"')),
            "a tool attribute of the title",
        ).toBe(false);
        expect(
            compare(title('<rdf:Description xmp:ModifyDate="1"/>'), title('<rdf:Description xmp:ModifyDate="9"/>')),
            "a date attribute of a description inside the title",
        ).toBe(false);

        // At the property position they still change freely.
        expect(compare(xmp("Pay 100", "", ' xmp:ModifyDate="1"'), xmp("Pay 100", "", ' xmp:ModifyDate="9"'))).toBe(true);
    });

    it("keeps metadata that is no readable XML byte for byte", () => {
        expect(compare("Pay 100", "Pay 100")).toBe(true);
        expect(compare("Pay 100", "Pay 900")).toBe(false);
        expect(compare(xmp("Pay 100"), `<!DOCTYPE x [<!ENTITY t "Pay 900">]>${xmp("&t;")}`), "a document type").toBe(false);
        expect(compare(xmp("Pay 100"), xmp("Pay 100").replace("</rdf:RDF>", "")), "an element left open").toBe(false);
        expect(compare(xmp("Pay 100"), xmp("Pay 100").replace("dc:title>", "zz:title>")), "an unbound prefix").toBe(false);
    });

    it("reads a tag of many attributes in time proportional to it, within the reading's deadline (R6-X01)", () => {
        // Twenty thousand attributes: a duplicate looked for among every attribute before took seconds.
        const many = Array.from({ length: 20_000 }, (_, i) => ` a${i}="1"`).join("");
        const signed = xmp("Pay 100", "<xmp:ModifyDate>2026-12-01</xmp:ModifyDate>", many);
        const again = xmp("Pay 100", "<xmp:ModifyDate>2026-12-06</xmp:ModifyDate>", many);
        expect(compare(signed, again)).toBe(true);
        expect(compare(signed, xmp("Pay 100", "", `${many} a0="2"`)), "an attribute twice").toBe(false);

        // Every attribute is a step of the reading: a clock past the deadline stops it inside the tag.
        let reads = 0;
        const late = new PdfBudget(pdfLimits, () => (reads++ === 0 ? 0 : Number.MAX_SAFE_INTEGER));
        expect(() => changesOnlyDates(bytes(signed), bytes(again), late)).toThrow(PdfStructureError);

        // A tag may hold no more attributes than a dictionary may hold items.
        const few = new PdfBudget({ ...pdfLimits, maxContainerItems: 3 });
        expect(changesOnlyDates(bytes(signed), bytes(again), few)).toBe(false);
    });
});
