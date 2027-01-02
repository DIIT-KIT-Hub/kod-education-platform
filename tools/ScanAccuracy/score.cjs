// Scores what the processing service read of the test scans against the text each holds.
//   node score.cjs <folder with in/ and out/> [--examples | -] [results folder: out, or the name of a try]
// An answer is a frame of the service (<name>.frame) or the plain text try.sh leaves (<name>.plain).
const fs = require("node:fs");
const path = require("node:path");

const [, , folder, flag, results = "out"] = process.argv;

/**
 * Brings a text to the form that is compared: what differs only in spacing or in the kind of a quotation mark, an apostrophe
 * or a dash is the same text to a reader and to the search.
 * @param {string} text The text.
 * @returns {string} The text to compare.
 */
function normalize(text) {
    return text
        .normalize("NFC")
        .replace(/[’ʼ‘`´]/g, "'")
        .replace(/[«»“”„"]/g, '"')
        .replace(/[–—−‒]/g, "-")
        .replace(/\s+/g, " ")
        .trim();
}

/**
 * The edit distance of two sequences.
 * @param {ArrayLike<string>} a The first.
 * @param {ArrayLike<string>} b The second.
 * @returns {number} The distance.
 */
function distance(a, b) {
    let previous = Array.from({ length: b.length + 1 }, (_, at) => at);
    for (let i = 1; i <= a.length; i++) {
        const row = [i];
        for (let j = 1; j <= b.length; j++) {
            row.push(Math.min(previous[j] + 1, row[j - 1] + 1, previous[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1)));
        }

        previous = row;
    }

    return previous[b.length];
}

/**
 * The words of a text as the search takes them: letters and digits in lower case.
 * @param {string} text The text.
 * @returns {string[]} The words.
 */
function words(text) {
    return (normalize(text).toLowerCase().match(/[\p{L}\p{N}]+(?:['-][\p{L}\p{N}]+)*/gu) ?? []);
}

/**
 * Reads the text of an answer's frame.
 * @param {Buffer} frame The frame.
 * @returns {string | null} The text, or null when it is no frame.
 */
function textOf(frame) {
    return frame.length >= 16 && frame.subarray(0, 4).toString("latin1") === "ODCT" ? frame.subarray(16).toString("utf8") : null;
}

const rows = [];
for (const line of fs.readFileSync(path.join(folder, results, "results.tsv"), "utf8").split("\n").filter(Boolean)) {
    const [name, status, seconds] = line.split("\t");
    const [document, condition] = name.replace(/\.(png|jpg|pdf)$/, "").split(".");
    const truth = fs.readFileSync(path.join(folder, "in", `${document}.${condition}.txt`), "utf8");
    const plain = path.join(folder, results, `${name}.plain`);
    const read = status !== "200" ? null : fs.existsSync(plain) ? fs.readFileSync(plain, "utf8") : textOf(fs.readFileSync(path.join(folder, results, `${name}.frame`)));
    if (read === null) {
        rows.push({ document, condition, status, seconds: Number(seconds), failed: true });
        continue;
    }

    const wanted = normalize(truth);
    const got = normalize(read);
    const wantedWords = words(truth);
    const gotWords = words(read);
    const found = new Set(gotWords);
    const distinct = [...new Set(wantedWords.filter((word) => word.length >= 3))];
    const numbers = [...new Set(wantedWords.filter((word) => /^\d{3,}$/.test(word)))];
    rows.push({
        document,
        condition,
        status,
        seconds: Number(seconds),
        characters: wanted.length,
        characterErrors: distance(wanted, got),
        words: wantedWords.length,
        wordErrors: distance(wantedWords, gotWords),
        distinct: distinct.length,
        distinctFound: distinct.filter((word) => found.has(word)).length,
        numbers: numbers.length,
        numbersFound: numbers.filter((word) => found.has(word)).length,
        missed: distinct.filter((word) => !found.has(word)),
        got: read,
    });
}

/**
 * Prints the sums of a group of rows.
 * @param {string} label The name of the group.
 * @param {typeof rows} group The rows.
 */
function line(label, group) {
    const read = group.filter((row) => !row.failed);
    const sum = (/** @type {string} */ key) => read.reduce((total, row) => total + row[key], 0);
    const share = (/** @type {number} */ part, /** @type {number} */ whole) => (whole ? ((100 * part) / whole).toFixed(1) : "-");
    console.log(
        [
            label.padEnd(18),
            String(read.length).padStart(2) + "/" + String(group.length).padEnd(2),
            ("CER " + share(sum("characterErrors"), sum("characters")) + "%").padEnd(11),
            ("WER " + share(sum("wordErrors"), sum("words")) + "%").padEnd(11),
            ("words found " + share(sum("distinctFound"), sum("distinct")) + "%").padEnd(19),
            ("numbers found " + share(sum("numbersFound"), sum("numbers")) + "%").padEnd(21),
            (read.reduce((total, row) => total + row.seconds, 0) / Math.max(1, read.length)).toFixed(1) + " s",
        ].join(" "),
    );
}

const conditions = [...new Set(rows.map((row) => row.condition))];
for (const condition of conditions) {
    line(condition, rows.filter((row) => row.condition === condition));
}

console.log("");
for (const document of [...new Set(rows.map((row) => row.document))]) {
    line(document, rows.filter((row) => row.document === document));
}

console.log("");
line("ALL", rows);
const failed = rows.filter((row) => row.failed);
if (failed.length) {
    console.log("not read: " + failed.map((row) => `${row.document}.${row.condition} (${row.status})`).join(", "));
}

if (flag === "--examples") {
    const misses = new Map();
    for (const row of rows.filter((item) => !item.failed)) {
        for (const word of row.missed) {
            misses.set(word, (misses.get(word) ?? 0) + 1);
        }
    }

    console.log("\nwords missed most often: " + [...misses].sort((a, b) => b[1] - a[1]).slice(0, 40).map(([word, count]) => `${word}×${count}`).join(", "));
    for (const pick of ["contract.clean-serif", "contract.photo", "act.noisy-jpeg"]) {
        const row = rows.find((item) => `${item.document}.${item.condition}` === pick && !item.failed);
        if (row) {
            console.log(`\n--- ${pick}\n${row.got.slice(0, 900)}`);
        }
    }
}
