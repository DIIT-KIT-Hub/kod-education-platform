import { useLingui } from "@lingui/react/macro";
import { Link } from "react-router";
import type { DocumentSnippetDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import styles from "./TextSnippet.module.css";

/**
 * A piece of a document's text around the words that were searched. It is plain text: the server puts two characters of the
 * private use area around each found word (and takes them out of the documents themselves), so nothing of a file is ever
 * read as markup. Words recognized in a scan may hold mistakes, so such a piece says where it comes from.
 * @param props The props.
 * @param props.snippet The piece, with the annex it comes from when it is not of the document itself.
 * @returns The lines under the title.
 */
export function TextSnippet({ snippet }: { readonly snippet: DocumentSnippetDto }) {
    const { t } = useLingui();
    const number = snippet.annexNumber;
    return (
        <span className={styles.snippet}>
            {snippet.annexId && (
                <>
                    <Link className={layout.link} to={`/documents/${snippet.annexId}`}>
                        {number ? t`У додатку № ${number}` : t`У додатку`}
                    </Link>
                    {": "}
                </>
            )}
            {snippet.isRecognized && <span className={styles.origin}>{t`Розпізнано зі скану`}: </span>}
            {/* Between a start and an end stands a found word: every second piece. */}
            {snippet.text.split(/[\uE000\uE001]/).map((piece, index) => (index % 2 === 1 ? <mark key={index}>{piece}</mark> : piece))}
        </span>
    );
}
