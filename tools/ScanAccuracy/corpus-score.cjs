// Scores a corpus run (<out> of TextCorpusTests, corpus-lists.cjs and corpus-run.sh):
//   1. what the cabinet's extraction made of every file;
//   2. the cabinet's own PDF reader beside Poppler's text of the same file;
//   3. the recognizer on pages whose text is known (check.tsv): words found, and the known misreadings counted;
//   4. the recognizer on real scans: answers, time, and how many of its words are words of the corpus' own vocabulary.
// It prints a summary and writes <out>/score.json and the lists of the files worth opening (<out>/worst-*.tsv).
//   node corpus-score.cjs <out>
const fs = require("node:fs");
const path = require("node:path");

const out = process.argv[2];

/**
 * Makes the kinds of quotation marks, apostrophes, dashes and spaces alike and the letters lower-case.
 * @param {string} text The text.
 * @returns {string} The text to compare.
 */
function normalize(text) {
    return text
        .normalize("NFC")
        .replace(/[\u2018\u2019\u02BC\u0060\u00B4]/g, "'")
        .replace(/[\u00AB\u00BB\u201C\u201D\u201E]/g, '"')
        .replace(/[\u2010-\u2015\u2212]/g, "-")
        .replace(/\u00AD/g, "")
        .replace(/\s+/g, " ")
        .toLowerCase();
}

/**
 * The words of a text: runs of letters (an apostrophe inside counts) of three characters and more.
 * @param {string} text The text.
 * @returns {string[]} The words, lower-case.
 */
function words(text) {
    return normalize(text).match(/\p{L}[\p{L}']{2,}/gu) ?? [];
}

/**
 * Reads a recognition's frame: of the protocol's second version, which names the page to go on with, or of the first.
 * @param {string} file The frame's file.
 * @returns {{ text: string, pages: number, isTruncated: boolean, next: number } | null} The text, the pages read, whether
 * something of them was left out and the page another request goes on with (0: none); null when it is no frame.
 */
function readFrame(file) {
    if (!fs.existsSync(file)) {
        return null;
    }

    const frame = fs.readFileSync(file);
    if (frame.length < 16 || frame.subarray(0, 4).toString("latin1") !== "ODCT") {
        return null;
    }

    const header = frame.readUInt32BE(4) >= 2 ? 20 : 16;
    return frame.length < header
        ? null
        : { text: frame.subarray(header).toString("utf8"), pages: frame.readInt32BE(8), isTruncated: frame.readInt32BE(12) === 1, next: header === 20 ? frame.readInt32BE(16) : 0 };
}

/** The letters the cabinet's search takes for one another (SearchFolding). */
const foldFrom = "abcehikmoptxyґ";
const foldTo = "авсенікмортхуг";

/**
 * Folds a word as the cabinet's search does.
 * @param {string} word The word, lower-case.
 * @returns {string} The word the search sees.
 */
function fold(word) {
    let result = "";
    for (const letter of word) {
        const at = foldFrom.indexOf(letter);
        result += at < 0 ? letter : foldTo[at];
    }

    return result;
}

/** The Latin letters that look like Cyrillic ones, each case by itself, and those they look like (RecognizedWords). */
const latinTwins = "ABCEHIKMOPTXYaceikopxy";
const cyrillicTwins = "АВСЕНІКМОРТХУасеікорху";

/**
 * Mends a recognized text as the cabinet does before it keeps it (RecognizedWords.Mend).
 * @param {string} text The text as the recognizer read it.
 * @returns {string} The text with the number signs and the words of two scripts mended.
 */
function mend(text) {
    return text
        .replace(/(?<![\p{L}\p{Nd}])(?:N[eoо°º]|[МХ][ое]|[MX][oe])\.?[ ]?(?=\d)/gu, "№ ")
        .replace(/\p{L}+/gu, word => /[\u0400-\u04FF]/.test(word) && /[ABCEHIKMOPTXYaceikopxy]/.test(word) && !/[^\u0400-\u04FFABCEHIKMOPTXYaceikopxy]/.test(word)
            ? [...word].map(letter => { const at = latinTwins.indexOf(letter); return at < 0 ? letter : cyrillicTwins[at]; }).join("")
            : word);
}

/**
 * Reads a work list.
 * @param {string} name The list's file.
 * @returns {{ name: string, path: string }[]} Its lines.
 */
function list(name) {
    const file = path.join(out, name);
    return !fs.existsSync(file)
        ? []
        : fs.readFileSync(file, "utf8").split("\n").filter(Boolean).map(line => {
            const [id, relative] = line.split("\t");
            return { name: id, path: relative };
        });
}

/**
 * Reads a text file when it is there.
 * @param {string} file The file.
 * @returns {string | null} Its text.
 */
function read(file) {
    return fs.existsSync(file) ? fs.readFileSync(file, "utf8") : null;
}

/**
 * Counts by a key.
 * @template T
 * @param {T[]} items The items.
 * @param {(item: T) => string} key The key of an item.
 * @returns {Record<string, number>} The counts, the most frequent first.
 */
function countBy(items, key) {
    const counts = {};
    for (const item of items) {
        const k = key(item);
        counts[k] = (counts[k] ?? 0) + 1;
    }

    return Object.fromEntries(Object.entries(counts).sort((a, b) => b[1] - a[1]));
}

/**
 * A percentile of numbers.
 * @param {number[]} values The numbers.
 * @param {number} p The percentile, 0 to 1.
 * @returns {number} The value.
 */
function percentile(values, p) {
    const sorted = [...values].sort((a, b) => a - b);
    return sorted.length === 0 ? 0 : sorted[Math.min(sorted.length - 1, Math.floor(p * sorted.length))];
}

const percent = (part, whole) => (whole === 0 ? "—" : `${((100 * part) / whole).toFixed(1)} %`);

/** Latin letters that look like Cyrillic ones, and the Cyrillic letter each looks like. */
const lookalikes = { a: "а", b: "в", c: "с", e: "е", h: "н", i: "і", k: "к", m: "м", o: "о", p: "р", t: "т", x: "х", y: "у" };

/**
 * A word written in Latin letters that all look like Cyrillic ones, as Cyrillic.
 * @param {string} word The word, lower-case.
 * @returns {string | null} The Cyrillic spelling, or null when a letter has none.
 */
function asCyrillic(word) {
    let result = "";
    for (const letter of word) {
        const twin = lookalikes[letter] ?? (/\p{Script=Cyrillic}|'/u.test(letter) ? letter : null);
        if (twin === null) {
            return null;
        }

        result += twin;
    }

    return result;
}

const rows = fs.readFileSync(path.join(out, "extraction.jsonl"), "utf8").split("\n").filter(Boolean).map(line => JSON.parse(line));
const byName = new Map(rows.map(row => [row.name, row]));
const score = {};

// 1. The extraction.
score.extraction = {
    files: rows.length,
    megabytes: Math.round(rows.reduce((sum, row) => sum + row.bytes, 0) / 1048576),
    hosts: new Set(rows.map(row => row.path.split("/")[0])).size,
    states: countBy(rows, row => row.state + (row.failure ? `: ${row.failure}` : "")),
    scans: rows.filter(row => row.isScan).length,
    sparse: rows.filter(row => row.isSparse).length,
    truncated: rows.filter(row => row.isTruncated).length,
    exceptions: countBy(rows.filter(row => row.exception), row => `${row.exception.slice(0, 120)} @ ${(row.at ?? "").slice(0, 140)}`),
    millisecondsMedian: percentile(rows.map(row => row.milliseconds), 0.5),
    millisecondsP99: percentile(rows.map(row => row.milliseconds), 0.99),
    slowest: rows.filter(row => row.milliseconds >= 5000).length,
};

// The vocabulary of the corpus: words Poppler read in at least three files.
const inFiles = new Map();
const texts = list("texts.tsv");
const references = new Map();
for (const item of texts) {
    const reference = read(path.join(out, "reference", `${item.name}.txt`));
    if (reference === null) {
        continue;
    }

    const distinct = new Set(words(reference));
    references.set(item.name, distinct);
    for (const word of distinct) {
        inFiles.set(word, (inFiles.get(word) ?? 0) + 1);
    }
}

const vocabulary = new Set([...inFiles].filter(([, count]) => count >= 3).map(([word]) => word));

// 2. Our reader beside Poppler.
const reader = { compared: 0, found: [], missedLayer: [], poor: [], garbled: [], strange: [], onlyOurs: 0, privateUse: 0, replacement: 0 };
for (const item of texts) {
    const reference = references.get(item.name);
    const row = byName.get(item.name);
    if (!reference || !row) {
        continue;
    }

    const ours = read(path.join(out, "texts", `${item.name}.txt`)) ?? "";
    const own = new Set(words(ours));
    if (/[\uE000-\uF8FF]/u.test(ours)) {
        reader.privateUse++;
    }

    if (ours.includes("\uFFFD")) {
        reader.replacement++;
    }

    if (reference.size < 30) {
        if (own.size >= 30) {
            reader.onlyOurs++;
        }

        continue;
    }

    // Poppler's text is only a reference when it is text of the corpus' language itself.
    const known = [...reference].filter(word => vocabulary.has(word)).length / reference.size;
    if (known < 0.5) {
        // The file's own text is no text of the corpus' languages: a scanner's recognition in the wrong language, a font
        // without a map to Unicode. Both readers give the same, and the search would index it.
        reader.strange.push(`${item.name}\t${known.toFixed(3)}\t${reference.size}\t${item.path}`);
        continue;
    }

    reader.compared++;
    const found = [...reference].filter(word => own.has(word)).length / reference.size;
    reader.found.push(found);
    const line = `${item.name}\t${found.toFixed(3)}\t${reference.size}\t${own.size}\t${row.state}\t${item.path}`;
    if (own.size === 0) {
        reader.missedLayer.push(line);
    } else if (found < 0.5 && [...own].filter(word => vocabulary.has(word)).length / own.size < 0.3) {
        reader.garbled.push(line);
    } else if (found < 0.9) {
        reader.poor.push(line);
    }
}

fs.writeFileSync(path.join(out, "worst-reader-missed.tsv"), reader.missedLayer.join("\n"));
fs.writeFileSync(path.join(out, "worst-reader-garbled.tsv"), reader.garbled.join("\n"));
fs.writeFileSync(path.join(out, "worst-layer-strange.tsv"), reader.strange.sort().join("\n"));
fs.writeFileSync(path.join(out, "worst-reader-poor.tsv"), reader.poor.sort().join("\n"));
score.reader = {
    compared: reader.compared,
    wordsFoundMean: reader.found.reduce((a, b) => a + b, 0) / Math.max(1, reader.found.length),
    wordsFoundMedian: percentile(reader.found, 0.5),
    wordsFoundP10: percentile(reader.found, 0.1),
    below90: reader.found.filter(value => value < 0.9).length,
    ownTextIsNoLanguage: reader.strange.length,
    textLayerMissed: reader.missedLayer.length,
    garbled: reader.garbled.length,
    textOnlyWeRead: reader.onlyOurs,
    withPrivateUseCharacters: reader.privateUse,
    withReplacementCharacter: reader.replacement,
};

/**
 * The answers of the recognizer to a list.
 * @param {string} listName The list.
 * @param {string} folder The folder of its answers.
 * @returns {{ name: string, path: string, status: string, seconds: number, text: string | null, pages: number, isTruncated: boolean,
 * requests: number, slowest: number, ended: string }[]} The answers given so far. One read in parts is joined as the cabinet
 * joins it: `status` is the code of its last request, `ended` says why no other followed.
 */
function answers(listName, folder) {
    return list(listName).flatMap(item => {
        const status = read(path.join(out, folder, `${item.name}.status`));
        if (status === null) {
            return [];
        }

        const lines = status.trim().split("\n").map(line => line.split("\t"));
        if (lines[0].length < 3) {
            // One request: the first pages alone, or an answer of the protocol's first version.
            const [code, seconds] = lines[0];
            const frame = code === "200" ? readFrame(path.join(out, folder, `${item.name}.frame`)) : null;
            return [{
                ...item, status: code, seconds: Number(seconds), text: frame?.text ?? null, pages: frame?.pages ?? 0, isTruncated: frame?.isTruncated ?? false,
                requests: 1, slowest: Number(seconds), ended: code !== "200" ? `refused ${code}` : frame?.isTruncated ? "cut" : "whole",
            }];
        }

        const texts = [];
        let [pages, isTruncated, seconds, slowest, ended, last] = [0, false, 0, 0, "whole", "200"];
        for (const [first, code, took] of lines) {
            seconds += Number(took);
            slowest = Math.max(slowest, Number(took));
            last = code;
            const frame = code === "200" ? readFrame(path.join(out, folder, `${item.name}.${first}.frame`)) : null;
            if (frame === null) {
                ended = `refused ${code} at page ${first}`;
                isTruncated ||= texts.length > 0;
                break;
            }

            texts.push(frame.text);
            pages += frame.pages;
            isTruncated ||= frame.isTruncated;
            if (frame.next > pagesOfOneScan) {
                [ended, isTruncated] = ["the pages of one scan", true];
            } else if (frame.next === 0 && Buffer.byteLength(frame.text) >= 1024 * 1024 - 8) {
                [ended, isTruncated] = ["the text of one answer", true];
            }
        }

        const text = texts.length > 0 ? texts.join("\f") : null;
        if (text !== null && Buffer.byteLength(text) > 1024 * 1024) {
            [ended, isTruncated] = ["the text the search keeps", true];
        }

        return [{ ...item, status: last, seconds, text, pages, isTruncated, requests: lines.length, slowest, ended }];
    });
}

/** How many pages of one scan the cabinet reads (Documents:Search:Recognition:MaxPages). */
const pagesOfOneScan = 300;

// 3. The recognizer where the text is known.
const check = answers("check.tsv", "ocr-check");
const known = {
    compared: 0, found: [], foundBySearch: [], worst: [], ghe: { inText: 0, read: 0, foundBySearch: 0 }, number: { inText: 0, read: 0, afterMending: 0 },
    latin: {}, latinWords: 0, mixed: { read: 0, afterMending: 0 }, pages: 0, truncated: 0,
};
for (const answer of check) {
    if (!references.has(answer.name) || answer.text === null) {
        continue;
    }

    // The recognizer reads so many pages as its limits allow: the reference is the text of those pages alone.
    const original = (read(path.join(out, "reference", `${answer.name}.txt`)) ?? "").split("\f").slice(0, answer.pages).join("\n");
    const reference = new Set(words(original));
    known.pages += answer.pages;
    known.truncated += answer.isTruncated ? 1 : 0;
    if (reference.size < 30) {
        continue;
    }

    const recognized = new Set(words(answer.text));
    const found = [...reference].filter(word => recognized.has(word)).length / reference.size;
    known.compared++;
    known.found.push(found);

    // What the cabinet keeps and how its search compares: the text mended, both sides folded.
    const mended = mend(answer.text);
    const kept = new Set(words(mended).map(fold));
    known.foundBySearch.push([...reference].filter(word => kept.has(fold(word))).length / reference.size);
    known.mixed.read += words(answer.text).filter(word => /[a-z]/.test(word) && /\p{Script=Cyrillic}/u.test(word)).length;
    known.mixed.afterMending += words(mended).filter(word => /[a-z]/.test(word) && /\p{Script=Cyrillic}/u.test(word)).length;
    if (found < 0.9) {
        known.worst.push(`${answer.name}\t${found.toFixed(3)}\t${reference.size}\t${recognized.size}\t${answer.path}`);
    }

    for (const word of reference) {
        if (word.includes("ґ")) {
            known.ghe.inText++;
            known.ghe.read += recognized.has(word) ? 1 : 0;
            known.ghe.foundBySearch += kept.has(fold(word)) ? 1 : 0;
        }
    }

    known.number.inText += (original.match(/№/g) ?? []).length;
    known.number.read += (answer.text.match(/№/g) ?? []).length;
    known.number.afterMending += (mended.match(/№/g) ?? []).length;

    // Words the recognizer wrote in Latin letters though the page has them in Cyrillic.
    for (const word of recognized) {
        const twin = /^[a-z']+$/.test(word) ? asCyrillic(word) : null;
        if (twin !== null && reference.has(twin) && !reference.has(word)) {
            known.latinWords++;
            known.latin[twin] = (known.latin[twin] ?? 0) + 1;
        }
    }
}

fs.writeFileSync(path.join(out, "worst-recognized-known.tsv"), known.worst.sort().join("\n"));
score.recognizedWhereTextIsKnown = {
    sent: check.length,
    statuses: countBy(check, answer => answer.status),
    compared: known.compared,
    pages: known.pages,
    truncated: known.truncated,
    wordsFoundMean: known.found.reduce((a, b) => a + b, 0) / Math.max(1, known.found.length),
    wordsFoundMedian: percentile(known.found, 0.5),
    wordsFoundP10: percentile(known.found, 0.1),
    below90: known.found.filter(value => value < 0.9).length,
    wordsFoundBySearchMean: known.foundBySearch.reduce((a, b) => a + b, 0) / Math.max(1, known.foundBySearch.length),
    wordsFoundBySearchMedian: percentile(known.foundBySearch, 0.5),
    wordsOfMixedScripts: known.mixed,
    endings: countBy(check, answer => answer.ended.replace(/ at page \d+$/, "")),
    wordsWithGhe: known.ghe,
    numberSigns: known.number,
    wordsReadInLatin: known.latinWords,
    mostOftenReadInLatin: Object.fromEntries(Object.entries(known.latin).sort((a, b) => b[1] - a[1]).slice(0, 25)),
    secondsMedian: percentile(check.map(answer => answer.seconds), 0.5),
};

// 4. The recognizer on real scans.
/**
 * Scores the answers about real scans.
 * @param {ReturnType<typeof answers>} scans The answers.
 * @param {number} listed How many were asked for.
 * @param {string} worstFile Where the scans with few known words are listed.
 * @returns {object} The score.
 */
function scoreScans(scans, listed, worstFile) {
    const real = { share: [], empty: 0, worst: [], latin: {}, latinWords: 0, mixed: 0, mixedAfterMending: 0, words: 0, pages: 0, truncated: 0, numbers: 0, numbersAfterMending: 0 };
    for (const answer of scans) {
        if (answer.text === null) {
            continue;
        }

        real.pages += answer.pages;
        real.truncated += answer.isTruncated ? 1 : 0;
        const mended = mend(answer.text);
        real.numbers += (answer.text.match(/№/g) ?? []).length;
        real.numbersAfterMending += (mended.match(/№/g) ?? []).length;
        real.mixedAfterMending += words(mended).filter(word => /[a-z]/.test(word) && /\p{Script=Cyrillic}/u.test(word)).length;
        const all = words(answer.text).filter(word => word.length >= 4);
        if (all.length < 20) {
            real.empty++;
            continue;
        }

        const share = all.filter(word => vocabulary.has(word)).length / all.length;
        real.share.push(share);
        real.words += all.length;
        if (share < 0.6) {
            real.worst.push(`${answer.name}\t${share.toFixed(3)}\t${all.length}\t${answer.pages}\t${answer.path}`);
        }

        for (const word of all) {
            if (/[a-z]/.test(word) && /\p{Script=Cyrillic}/u.test(word)) {
                real.mixed++;
            }

            const twin = /^[a-z']+$/.test(word) && !vocabulary.has(word) ? asCyrillic(word) : null;
            if (twin !== null && vocabulary.has(twin)) {
                real.latinWords++;
                real.latin[twin] = (real.latin[twin] ?? 0) + 1;
            }
        }
    }

    fs.writeFileSync(path.join(out, worstFile), real.worst.sort().join("\n"));
    fs.writeFileSync(
        path.join(out, worstFile.replace("worst-", "unanswered-")),
        scans.filter(answer => answer.text === null || !answer.ended.startsWith("whole")).map(answer => `${answer.name}\t${answer.ended}\t${answer.pages}\t${Math.round(answer.seconds)}\t${answer.path}`).sort().join("\n"));
    const read = scans.filter(answer => answer.text !== null);
    return {
        listed,
        answered: scans.length,
        statuses: countBy(scans, answer => answer.status),
        endings: countBy(scans, answer => answer.ended.replace(/ at page \d+$/, "")),
        pages: real.pages,
        pagesOfAScan: { median: percentile(read.map(answer => answer.pages), 0.5), p90: percentile(read.map(answer => answer.pages), 0.9), most: Math.max(0, ...read.map(answer => answer.pages)) },
        readInOneRequest: read.filter(answer => answer.requests === 1).length,
        requestsOfAScan: { p90: percentile(read.map(answer => answer.requests), 0.9), most: Math.max(0, ...read.map(answer => answer.requests)) },
        over50Pages: read.filter(answer => answer.pages > 50).length,
        truncated: real.truncated,
        withNextToNoText: real.empty,
        scored: real.share.length,
        knownWordsMean: real.share.reduce((a, b) => a + b, 0) / Math.max(1, real.share.length),
        knownWordsMedian: percentile(real.share, 0.5),
        knownWordsP10: percentile(real.share, 0.1),
        below60: real.share.filter(value => value < 0.6).length,
        wordsOfMixedScripts: `${real.mixed} of ${real.words}; ${real.mixedAfterMending} after mending`,
        numberSigns: `${real.numbers} read; ${real.numbersAfterMending} after mending`,
        wordsReadInLatin: real.latinWords,
        mostOftenReadInLatin: Object.fromEntries(Object.entries(real.latin).sort((a, b) => b[1] - a[1]).slice(0, 25)),
        secondsOfAScanMedian: percentile(scans.map(answer => answer.seconds), 0.5),
        secondsOfAScanP90: percentile(scans.map(answer => answer.seconds), 0.9),
        secondsOfARequestLongest: Math.max(0, ...scans.map(answer => answer.slowest)),
        secondsAPage: real.pages > 0 ? read.reduce((sum, answer) => sum + answer.seconds, 0) / real.pages : 0,
        secondsTotal: Math.round(scans.reduce((sum, answer) => sum + answer.seconds, 0)),
    };
}

score.recognizedScans = scoreScans(answers("scans-full.tsv", "ocr-full"), list("scans-full.tsv").length, "worst-recognized-scans.tsv");
score.recognizedFirstPages = scoreScans(answers("scans.tsv", "ocr"), list("scans.tsv").length, "worst-recognized-first-pages.tsv");

score.vocabulary = vocabulary.size;
fs.writeFileSync(path.join(out, "score.json"), JSON.stringify(score, null, 2));
console.log(JSON.stringify(score, null, 2));
console.log(`share of the reference's words our reader found: ${percent(score.reader.wordsFoundMean, 1)}; the recognizer on known pages: ${percent(score.recognizedWhereTextIsKnown.wordsFoundMean, 1)}`);
