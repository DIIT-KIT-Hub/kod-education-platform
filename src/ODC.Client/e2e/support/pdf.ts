/** How many pages {@link readingPdf} has. */
export const readingPages = 12;

/** Where the form field of {@link readingPdf} is on its first page, in PDF points from the top left corner of an A4 sheet. */
export const readingField = { left: 60, top: 242, width: 300, height: 30, pageWidth: 595, pageHeight: 842 } as const;

/**
 * Writes a PDF of the given objects with its cross-reference.
 * @param objects The bodies of the objects, from number 1; the first is the catalog.
 * @returns The file.
 */
function writePdf(objects: readonly string[]): Buffer {
    let body = "%PDF-1.7\n";
    const offsets: number[] = [];
    objects.forEach((object, index) => {
        offsets.push(body.length);
        body += `${index + 1} 0 obj\n${object}\nendobj\n`;
    });
    const xref = body.length;
    body += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
    for (const offset of offsets) {
        body += `${String(offset).padStart(10, "0")} 00000 n \n`;
    }

    body += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
    return Buffer.from(body, "latin1");
}

/**
 * Writes a text as a hexadecimal string of UTF-16, as a PDF keeps letters beyond Latin.
 * @param text The text.
 * @returns The digits.
 */
function utf16(text: string): string {
    return `FEFF${[...text].map((letter) => letter.charCodeAt(0).toString(16).padStart(4, "0")).join("")}`;
}

/**
 * Writes a stream.
 * @param content Its data.
 * @param entries More entries of its dictionary.
 * @returns The object's body.
 */
function streamOf(content: string, entries = ""): string {
    return `<< ${entries}/Length ${content.length} >>\nstream\n${content}\nendstream`;
}

/**
 * A PDF of four pages: a whole one; one whose commands break off at an error, before its last line (review R6-D01); one with
 * nothing but the command that fails; and one with an image of 35 000 by 35 000 pixels, which closed the tab (review R6-D04).
 * @returns The file.
 */
export function cutOffPdf(): Buffer {
    const page = (contents: number) =>
        `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents ${contents} 0 R ` +
        "/Resources << /Font << /F1 3 0 R >> /XObject << /Huge 4 0 R >> >> >>";
    const text = (line: string, y = 760) => `BT /F1 18 Tf 60 ${y} Td (${line}) Tj ET`;
    return writePdf([
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [5 0 R 6 0 R 7 0 R 8 0 R] /Count 4 >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        streamOf("x", "/Type /XObject /Subtype /Image /Width 35000 /Height 35000 /ColorSpace /DeviceGray /BitsPerComponent 1 "),
        page(9),
        page(10),
        page(11),
        page(12),
        streamOf(text("Whole page")),
        streamOf(`${text("Contract")} /Nope sh ${text("Penalty 900", 700)}`),
        streamOf("/Nope sh"),
        streamOf(`${text("Beside the image")} q 400 0 0 400 60 300 cm /Huge Do Q`),
    ]);
}

/**
 * A PDF of one page that holds more than a screen shows (review R3-C06): a line on a layer that is off, a stamp that is only
 * printed and an embedded file.
 * @returns The file.
 */
export function unseenPdf(): Buffer {
    const text = (line: string, y: number) => `BT /F1 18 Tf 60 ${y} Td (${line}) Tj ET`;
    return writePdf([
        "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [6 0 R] /D << /OFF [6 0 R] >> >> " +
            "/Names << /EmbeddedFiles << /Names [(note.txt) 8 0 R] >> >> >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 5 0 R /Annots [7 0 R] " +
            "/Resources << /Font << /F1 4 0 R >> /Properties << /Off 6 0 R >> >> >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        streamOf(`${text("Pay 100 UAH", 760)} /OC /Off BDC ${text("Penalty 900", 700)} EMC ${text("Signed in Kyiv", 640)}`),
        "<< /Type /OCG /Name (Penalty) >>",
        "<< /Type /Annot /Subtype /Stamp /F 36 /Rect [60 500 260 560] /P 3 0 R /AP << /N 10 0 R >> >>",
        "<< /Type /Filespec /F (note.txt) /UF (note.txt) /EF << /F 9 0 R >> >>",
        streamOf("note", "/Type /EmbeddedFile "),
        streamOf("0 0 200 60 re f", "/Type /XObject /Subtype /Form /BBox [0 0 200 60] "),
    ]);
}

/**
 * A PDF of three pages whose second one holds a scan (JPEG 2000) that cannot be decoded, beside a text that can be read.
 * @returns The file.
 */
export function damagedPdf(): Buffer {
    const page = (contents: number) =>
        `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents ${contents} 0 R ` +
        "/Resources << /Font << /F1 3 0 R >> /XObject << /Scan 4 0 R >> >> >>";
    const stream = (content: string, entries = "") => `<< ${entries}/Length ${content.length} >>\nstream\n${content}\nendstream`;
    const text = (line: string) => `BT /F1 18 Tf 60 760 Td (${line}) Tj ET`;
    return writePdf([
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [5 0 R 6 0 R 7 0 R] /Count 3 >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        stream(
            "no picture",
            "/Type /XObject /Subtype /Image /Width 400 /Height 300 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode ",
        ),
        page(8),
        page(9),
        page(10),
        stream(text("Whole page")),
        stream(`${text("Beside the scan")} q 400 0 0 300 60 400 cm /Scan Do Q`),
        stream(text("Last page")),
    ]);
}

/**
 * A PDF that holds two sums (review R6-C01): its cross-reference names the page with "Pay 900 UAH", and the raw bytes hold
 * another definition of the same content with "Pay 100 UAH" after it. The twin of `twoSums` in `src/test/pdfViewerFiles.ts`,
 * whose module belongs to Vitest.
 * @param damaged Whether object 0 is listed in use: pdf.js then rebuilds the file from its raw bytes and shows 100, while
 * other programs show 900. Else every program shows 900.
 * @returns The file.
 */
export function twoSumsPdf(damaged: boolean): Buffer {
    const content = (sum: string) => {
        const text = `BT /F1 24 Tf 60 700 Td (${sum}) Tj ET`;
        return `<< /Length ${text.length} >>\nstream\n${text}\nendstream`;
    };
    const file = writePdf([
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 5 0 R /Resources << /Font << /F1 4 0 R >> >> >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        // The hidden object ends with the `endobj` that writePdf adds; the cross-reference lists only the first of the two.
        `${content("Pay 900 UAH")}\nendobj\n5 0 obj\n${content("Pay 100 UAH")}`,
    ]).toString("latin1");
    return Buffer.from(damaged ? file.replace("0000000000 65535 f ", "0000000009 00000 n ") : file, "latin1");
}

/**
 * A PDF to read in the cabinet: twelve A4 pages ("Page 3 of 12" and the mark on each); a script that shows an alert as the
 * file opens; and on the first page a form field with a Ukrainian value but without a drawn appearance, which the reader must
 * see too (its font has no Cyrillic letters).
 * @param mark Latin text on every page.
 * @returns The file.
 */
export function readingPdf(mark: string): Buffer {
    const first = 7;
    const pages = Array.from({ length: readingPages }, (_, index) => first + index * 2);
    return writePdf([
        "<< /Type /Catalog /Pages 2 0 R /OpenAction 4 0 R /AcroForm 5 0 R >>",
        `<< /Type /Pages /Kids [${pages.map((number) => `${number} 0 R`).join(" ")}] /Count ${readingPages} >>`,
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        "<< /S /JavaScript /JS (app.alert\\('SCRIPT-RAN'\\);) >>",
        "<< /Fields [6 0 R] /DA (/F1 14 Tf 0 g) /DR << /Font << /F1 3 0 R >> >> >>",
        `<< /Type /Annot /Subtype /Widget /FT /Tx /T (sum) /V <${utf16("Сума 1000 грн")}> /DA (/F1 14 Tf 0 g) /F 4 /P ${first} 0 R ` +
            `/Rect [${readingField.left} ${readingField.pageHeight - readingField.top - readingField.height} ` +
            `${readingField.left + readingField.width} ${readingField.pageHeight - readingField.top}] >>`,
        ...pages.flatMap((number, index) => {
            const content = `BT /F1 18 Tf 60 760 Td (Page ${index + 1} of ${readingPages}) Tj 0 -40 Td (${mark}) Tj ET`;
            return [
                `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents ${number + 1} 0 R ` +
                    `/Resources << /Font << /F1 3 0 R >> >>${index === 0 ? " /Annots [6 0 R]" : ""} >>`,
                `<< /Length ${content.length} >>\nstream\n${content}\nendstream`,
            ];
        }),
    ]);
}
