/**
 * What an update may change in a PDF's XMP metadata (the server's `PdfMetadata`, review R3-Q04, R3-V05): a signer's
 * tool writes it again with new dates, its own name, producer and instance and a history of saves; everything else must
 * stay as it was, so the update cannot make a viewer show other properties than the signed version. The comparison is
 * structural over the whole tree: every element and attribute outside those properties is compared at any depth, and
 * a property that may change may hold nothing but a value — text, the RDF containers of a value (`rdf:Seq`, `rdf:Bag`,
 * `rdf:Alt`, `rdf:li`, `rdf:Description`) and the fields of a history event (`stEvt:*`), with no attribute but a
 * language, `rdf:parseType` and those fields. A title nested inside a date, as an element or as an attribute of an
 * `rdf:Description`, was left out of the comparison before.
 *
 * A property is one only where XMP writes properties (review R3-V05, the nested case): an element right inside an
 * `rdf:Description` of `rdf:RDF`, or an attribute of such an `rdf:Description`. The same name anywhere else — a date
 * inside the value of `dc:title`, say — is compared like any element or attribute, so the whole value of a property
 * that may not change stays as it was.
 *
 * The worker has no DOM, so the XML is read by a small reader of its own, without recursion and within the reading's
 * budget: no DTD or entities but the predefined ones and character references (anything else is no readable XML, and
 * metadata that is no readable XML must stay byte for byte).
 */

import { type PdfBudget, sameBytes } from "./pdfStructure";

/** The namespace of RDF. */
const rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

/** The namespace of the fields of a history event (`xmpMM:History`). */
const resourceEvent = "http://ns.adobe.com/xap/1.0/sType/ResourceEvent#";

/** The namespace of namespace declarations. */
const xmlns = "http://www.w3.org/2000/xmlns/";

/** The namespace of `xml:lang`. */
const xml = "http://www.w3.org/XML/1998/namespace";

/** How deep the metadata's elements may nest (XMP nests a handful of levels). */
const maxDepth = 64;

/** The properties a signer's tool writes again, as `namespace|name`. */
const changing = new Set([
    "http://ns.adobe.com/xap/1.0/|ModifyDate",
    "http://ns.adobe.com/xap/1.0/|MetadataDate",
    "http://ns.adobe.com/xap/1.0/|CreateDate",
    "http://ns.adobe.com/xap/1.0/|CreatorTool",
    "http://ns.adobe.com/pdf/1.3/|Producer",
    "http://ns.adobe.com/xap/1.0/mm/|InstanceID",
    "http://ns.adobe.com/xap/1.0/mm/|History",
]);

/** The RDF elements a value may be written with. */
const rdfContainers = new Set(["Seq", "Bag", "Alt", "li", "Description"]);

/** The predefined entities of XML. */
const entities = new Map([
    ["lt", "<"],
    ["gt", ">"],
    ["amp", "&"],
    ["quot", '"'],
    ["apos", "'"],
]);

/** An attribute read: its namespace, local name and value. */
interface Attribute {
    /** Its namespace ("" for none). */
    readonly namespace: string;
    /** Its local name. */
    readonly local: string;
    /** Its value, entities decoded. */
    readonly value: string;
}

/** An open element: its qualified name, its expanded name and the namespaces it declares. */
interface Open {
    /** The qualified name as written. */
    readonly name: string;
    /** Its namespace ("" for none). */
    readonly namespace: string;
    /** Its local name. */
    readonly local: string;
    /** The prefixes it binds ("" for the default namespace). */
    readonly namespaces: Map<string, string>;
}

/**
 * Tells whether the new metadata differs from the old only in the properties a signer may write again. Metadata that
 * is no readable XML must stay byte for byte.
 * @param was The decoded metadata of the signed version.
 * @param now The decoded metadata of the update.
 * @param budget The budget of the reading.
 * @returns Whether only those properties changed.
 */
export function changesOnlyDates(was: Uint8Array, now: Uint8Array, budget: PdfBudget): boolean {
    if (sameBytes(was, now)) {
        return true;
    }

    const before = tokens(was, budget);
    const after = tokens(now, budget);
    return before !== null && after !== null && before.length === after.length && before.every((token, i) => token === after[i]);
}

/**
 * Reads the metadata as tokens: each element with its attributes (sorted, namespace declarations and the changing
 * properties left out), each text that is not only white space, each end of an element; the properties a signer may
 * change are left out whole once they hold nothing but a value.
 * @param bytes The decoded metadata.
 * @param budget The budget of the reading.
 * @returns The tokens, or null when it is no readable XML or a changing property holds more than a value.
 */
function tokens(bytes: Uint8Array, budget: PdfBudget): string[] | null {
    let text: string;
    try {
        text = new TextDecoder("utf-8", { fatal: true }).decode(bytes);
    } catch {
        return null;
    }

    const found: string[] = [];
    const open: Open[] = [];

    // The depth of the changing property being skipped, or -1; whether the root element was read.
    let skipping = -1;
    let rooted = false;
    let at = 0;
    while (at < text.length) {
        budget.step();
        if (found.length > budget.limits.maxContainerItems) {
            return null;
        }

        if (text[at] !== "<") {
            const next = text.indexOf("<", at);
            const end = next < 0 ? text.length : next;
            const value = decodeEntities(text.slice(at, end));
            if (value === null) {
                return null;
            }

            if (open.length === 0 && !isWhiteSpace(value)) {
                // Text outside the root element: no XML.
                return null;
            }

            if (skipping < 0 && !isWhiteSpace(value)) {
                found.push(`#${value}`);
            }

            at = end;
            continue;
        }

        if (text.startsWith("<?", at)) {
            const end = text.indexOf("?>", at + 2);
            if (end < 0) {
                return null;
            }

            at = end + 2;
            continue;
        }

        if (text.startsWith("<!--", at)) {
            const end = text.indexOf("-->", at + 4);
            if (end < 0) {
                return null;
            }

            at = end + 3;
            continue;
        }

        if (text.startsWith("<![CDATA[", at)) {
            const end = text.indexOf("]]>", at + 9);
            if (end < 0 || open.length === 0) {
                return null;
            }

            const value = text.slice(at + 9, end);
            if (skipping < 0 && !isWhiteSpace(value)) {
                found.push(`#${value}`);
            }

            at = end + 3;
            continue;
        }

        if (text.startsWith("<!", at)) {
            // A document type declaration (entities, DTDs) is refused.
            return null;
        }

        const close = text.indexOf(">", at);
        if (close < 0) {
            return null;
        }

        if (text[at + 1] === "/") {
            const name = text.slice(at + 2, close).trim();
            const top = open.pop();
            if (top?.name !== name) {
                return null;
            }

            if (skipping === open.length) {
                skipping = -1;
            } else if (skipping < 0) {
                found.push(">");
            }

            at = close + 1;
            continue;
        }

        const element = readElement(text, at + 1, open, budget);
        if (element === null || open.length >= maxDepth || (open.length === 0 && rooted)) {
            return null;
        }

        rooted = true;

        const { name, namespace, local, attributes, end, empty } = element;
        at = end;
        if (skipping >= 0) {
            // Inside a changing property: only the parts of a value.
            const partOfValue = namespace === resourceEvent || (namespace === rdf && rdfContainers.has(local));
            if (!partOfValue || !holdsOnlyValueAttributes(attributes)) {
                return null;
            }
        } else if (isProperty(open) && changing.has(`${namespace}|${local}`)) {
            if (!holdsOnlyValueAttributes(attributes)) {
                return null;
            }

            if (!empty) {
                skipping = open.length;
            }
        } else {
            // Changing attributes are properties only on an rdf:Description of rdf:RDF.
            const described = namespace === rdf && local === "Description" && isElement(open.at(-1), rdf, "RDF");
            const kept = attributes
                .filter((a) => a.namespace !== xmlns && !(described && changing.has(`${a.namespace}|${a.local}`)))
                .map((a) => `${a.namespace}|${a.local}=${a.value}`)
                .sort();
            found.push(`<${namespace}|${local} ${kept.join(" ")}`);
            if (empty) {
                found.push(">");
            }
        }

        if (!empty) {
            open.push({ name, namespace, local, namespaces: element.namespaces });
        }
    }

    return open.length === 0 && rooted ? found : null;
}

/**
 * Tells whether an element opened inside these elements is a property of the metadata: right inside an
 * `rdf:Description` of `rdf:RDF` (review R3-V05, the server's `PdfMetadata.IsPropertyOf`).
 * @param open The elements open around it, outermost first.
 * @returns Whether it is.
 */
function isProperty(open: readonly Open[]): boolean {
    return isElement(open.at(-1), rdf, "Description") && isElement(open.at(-2), rdf, "RDF");
}

/**
 * Tells whether an open element has an expanded name.
 * @param element The element, or undefined.
 * @param namespace The namespace.
 * @param local The local name.
 * @returns Whether it has.
 */
function isElement(element: Open | undefined, namespace: string, local: string): boolean {
    return element?.namespace === namespace && element.local === local;
}

/**
 * Reads a start tag after its `<`: the name, the attributes with their namespaces resolved, whether it is empty. It
 * takes time in proportion to the tag (review R6-X01: a duplicate was looked for among every attribute read before,
 * so a tag of ten thousand attributes took seconds), and every attribute counts as a step of the reading, so a long
 * tag ends at the reading's deadline like the rest of it.
 * @param text The XML.
 * @param from Where the name starts.
 * @param open The open elements (for the namespaces in scope).
 * @param budget The budget of the reading.
 * @returns The element, or null when it is no well-formed start tag, holds more attributes than a dictionary may hold
 * items, or names an unbound prefix.
 */
function readElement(
    text: string,
    from: number,
    open: readonly Open[],
    budget: PdfBudget,
): {
    readonly name: string;
    readonly namespace: string;
    readonly local: string;
    readonly attributes: Attribute[];
    readonly namespaces: Map<string, string>;
    readonly end: number;
    readonly empty: boolean;
} | null {
    let at = from;
    const name = readName(text, at);
    if (name === "") {
        return null;
    }

    at += name.length;
    const raw: [string, string][] = [];
    const names = new Set<string>();
    for (;;) {
        budget.step();
        const start = at;
        while (at < text.length && isWhiteSpace(text[at] ?? "")) {
            at++;
        }

        if (text.startsWith("/>", at) || text[at] === ">") {
            break;
        }

        const attribute = readName(text, at);
        if (attribute === "" || at === start) {
            return null;
        }

        at += attribute.length;
        while (isWhiteSpace(text[at] ?? "")) {
            at++;
        }

        if (text[at] !== "=") {
            return null;
        }

        at++;
        while (isWhiteSpace(text[at] ?? "")) {
            at++;
        }

        const quote = text[at];
        const end = quote === '"' || quote === "'" ? text.indexOf(quote, at + 1) : -1;
        const value = end < 0 ? null : decodeEntities(text.slice(at + 1, end));
        if (value === null || names.has(attribute) || names.size >= budget.limits.maxContainerItems) {
            return null;
        }

        names.add(attribute);
        raw.push([attribute, value]);
        at = end + 1;
    }

    const empty = text[at] === "/";
    const end = at + (empty ? 2 : 1);

    // The namespaces this element declares come first: they apply to its own name and attributes.
    const namespaces = new Map<string, string>();
    for (const [attribute, value] of raw) {
        if (attribute === "xmlns") {
            namespaces.set("", value);
        } else if (attribute.startsWith("xmlns:")) {
            namespaces.set(attribute.slice(6), value);
        }
    }

    // The scopes in force, innermost first, gathered once for the element (not once per attribute).
    const scopes = [namespaces, ...open.map((o) => o.namespaces).reverse()];
    const resolve = (prefix: string): string | null => {
        if (prefix === "xml") {
            return xml;
        }

        if (prefix === "xmlns") {
            return xmlns;
        }

        for (const scope of scopes) {
            const bound = scope.get(prefix);
            if (bound !== undefined) {
                return bound;
            }
        }

        return prefix === "" ? "" : null;
    };

    const [prefix, local] = split(name);
    const namespace = resolve(prefix);
    if (namespace === null) {
        return null;
    }

    const attributes: Attribute[] = [];
    for (const [attribute, value] of raw) {
        if (attribute === "xmlns") {
            attributes.push({ namespace: xmlns, local: "xmlns", value });
            continue;
        }

        const [attributePrefix, attributeLocal] = split(attribute);
        const attributeNamespace = attributePrefix === "" ? "" : resolve(attributePrefix);
        if (attributeNamespace === null) {
            return null;
        }

        attributes.push({ namespace: attributeNamespace, local: attributeLocal, value });
    }

    return { name, namespace, local, attributes, namespaces, end, empty };
}

/**
 * Tells whether an element of a changing property has only the attributes of a value: namespace declarations, a
 * language, `rdf:parseType` and the fields of a history event.
 * @param attributes The attributes.
 * @returns Whether it has.
 */
function holdsOnlyValueAttributes(attributes: readonly Attribute[]): boolean {
    return attributes.every(
        (a) =>
            a.namespace === xmlns ||
            a.namespace === xml ||
            a.namespace === resourceEvent ||
            (a.namespace === rdf && a.local === "parseType"),
    );
}

/**
 * Reads an XML name (letters, digits, `-`, `_`, `.`, `:` and anything beyond ASCII).
 * @param text The XML.
 * @param at Where it starts.
 * @returns The name, empty when none stands there.
 */
function readName(text: string, at: number): string {
    let end = at;
    while (end < text.length && /[\w.:\-·À-￿]/u.test(text[end] ?? "")) {
        end++;
    }

    return text.slice(at, end);
}

/**
 * Splits a qualified name into its prefix and local name.
 * @param name The name.
 * @returns The prefix ("" for none) and the local name.
 */
function split(name: string): [string, string] {
    const colon = name.indexOf(":");
    return colon < 0 ? ["", name] : [name.slice(0, colon), name.slice(colon + 1)];
}

/**
 * Tells whether a text is only XML white space.
 * @param value The text.
 * @returns Whether it is.
 */
function isWhiteSpace(value: string): boolean {
    return /^[ \t\r\n]*$/u.test(value);
}

/**
 * Decodes the predefined entities and character references of a text.
 * @param value The text as written.
 * @returns The text, or null for another entity or a broken reference.
 */
function decodeEntities(value: string): string | null {
    if (!value.includes("&")) {
        return value;
    }

    let broken = false;
    const decoded = value.replace(/&([^;]*);?/gu, (whole, name: string) => {
        if (!whole.endsWith(";")) {
            broken = true;
            return "";
        }

        const known = entities.get(name);
        if (known !== undefined) {
            return known;
        }

        const code = /^#x[0-9a-f]+$/iu.test(name)
            ? Number.parseInt(name.slice(2), 16)
            : /^#[0-9]+$/u.test(name)
              ? Number.parseInt(name.slice(1), 10)
              : Number.NaN;
        if (!Number.isInteger(code) || code <= 0 || code > 0x10ffff) {
            broken = true;
            return "";
        }

        return String.fromCodePoint(code);
    });
    return broken ? null : decoded;
}
