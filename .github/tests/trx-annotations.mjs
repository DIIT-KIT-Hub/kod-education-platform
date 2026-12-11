// Turns the failed tests of TRX reports into GitHub annotations, so the run's summary names them (the job's log needs a
// signed-in reader; the annotations of a public repository do not). Prints nothing for a run without failures.
//
//   node .github/tests/trx-annotations.mjs <report.trx>...
import { readFileSync } from "node:fs";

/** How many failures are annotated (GitHub keeps at most 10 error annotations per step anyway). */
const maxAnnotations = 10;

/** How much of a failure's message an annotation keeps. */
const maxMessage = 1500;

/**
 * Decodes the XML entities of a text.
 * @param {string} text The text as written in the report.
 * @returns {string} The text.
 */
function decode(text) {
    return text
        .replace(/&lt;/g, "<")
        .replace(/&gt;/g, ">")
        .replace(/&quot;/g, '"')
        .replace(/&apos;/g, "'")
        .replace(/&#x([0-9a-f]+);/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16)))
        .replace(/&#(\d+);/g, (_, number) => String.fromCodePoint(Number(number)))
        .replace(/&amp;/g, "&");
}

/**
 * Escapes a value of a workflow command (its data, or a property when `property` is set).
 * @param {string} value The value.
 * @param {boolean} property Whether it is a property (title), which also escapes ":" and ",".
 * @returns {string} The escaped value.
 */
function escape(value, property) {
    const data = value.replace(/%/g, "%25").replace(/\r/g, "%0D").replace(/\n/g, "%0A");
    return property ? data.replace(/:/g, "%3A").replace(/,/g, "%2C") : data;
}

/**
 * The text of the first element with a name inside a piece of XML.
 * @param {string} xml The piece.
 * @param {string} name The element.
 * @returns {string} The decoded text, or an empty one.
 */
function textOf(xml, name) {
    const start = xml.indexOf(`<${name}>`);
    if (start === -1) {
        return "";
    }

    const end = xml.indexOf(`</${name}>`, start);
    return end === -1 ? "" : decode(xml.slice(start + name.length + 2, end));
}

const failures = [];
for (const file of process.argv.slice(2)) {
    let xml;
    try {
        xml = readFileSync(file, "utf8");
    } catch {
        console.log(`::warning title=No test report::${escape(file, false)} was not written`);
        continue;
    }

    // Every <UnitTestResult …> element: its attributes, then its body up to the closing tag (or none when it is empty).
    for (let at = xml.indexOf("<UnitTestResult "); at !== -1; at = xml.indexOf("<UnitTestResult ", at + 1)) {
        const headEnd = xml.indexOf(">", at);
        const head = xml.slice(at, headEnd + 1);
        if (!/\soutcome="Failed"/.test(head)) {
            continue;
        }

        const name = decode(/\stestName="([^"]*)"/.exec(head)?.[1] ?? "?");
        const close = head.endsWith("/>") ? headEnd : xml.indexOf("</UnitTestResult>", headEnd);
        const body = close === -1 ? "" : xml.slice(headEnd + 1, close);
        const message = textOf(body, "Message");
        const stack = textOf(body, "StackTrace").split("\n").slice(0, 6).join("\n");
        failures.push({ name, text: `${message}\n${stack}`.trim() });
    }
}

for (const failure of failures.slice(0, maxAnnotations)) {
    const text = failure.text.length > maxMessage ? `${failure.text.slice(0, maxMessage)}…` : failure.text;
    console.log(`::error title=${escape(`Failed: ${failure.name}`.slice(0, 250), true)}::${escape(text || "(no message)", false)}`);
}

if (failures.length > maxAnnotations) {
    console.log(`::error title=More failed tests::${failures.length - maxAnnotations} more failed tests (see the TRX reports)`);
}

console.log(`${failures.length} failed test(s) in ${process.argv.length - 2} report(s)`);
