import { useLingui } from "@lingui/react/macro";
import { Link } from "react-router";
import { viewTarget } from "@/shared/lib/viewParams";
import styles from "./DocumentTags.module.css";

/**
 * Props of {@link DocumentTags}.
 */
export interface DocumentTagsProps {
    /** The tags. */
    readonly tags: readonly string[];
    /** Makes every tag a link to the documents that have it. */
    readonly linked?: boolean;
}

/**
 * The tags of a document: on its card each leads to the documents with the same tag, in a row of the register they are
 * plain, since the row is a link already.
 * @param props The props.
 * @returns The list, or nothing without tags.
 */
export function DocumentTags({ tags, linked }: DocumentTagsProps) {
    const { t } = useLingui();
    if (tags.length === 0) {
        return null;
    }

    return (
        <ul className={[styles.tags, !linked && styles.row].filter(Boolean).join(" ")} aria-label={t`Теги`}>
            {tags.map((tag) => (
                <li key={tag}>
                    {linked ? (
                        <Link
                            {...viewTarget(`/documents?${new URLSearchParams({ scope: "Accessible", tag })}`)}
                            className={styles.tag}
                            title={t`Усі документи з тегом «${tag}»`}
                        >
                            {tag}
                        </Link>
                    ) : (
                        <span className={styles.tag}>{tag}</span>
                    )}
                </li>
            ))}
        </ul>
    );
}
