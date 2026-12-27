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
}

/**
 * The tags of a document on its card: each leads to the documents with the same tag.
 * @param props The props.
 * @returns The list, or nothing without tags.
 */
export function DocumentTags({ tags }: DocumentTagsProps) {
    const { t } = useLingui();
    if (tags.length === 0) {
        return null;
    }

    return (
        <ul className={styles.tags} aria-label={t`Теги`}>
            {tags.map((tag) => (
                <li key={tag}>
                    <Link
                        {...viewTarget(`/documents?${new URLSearchParams({ scope: "Accessible", tag })}`)}
                        className={styles.tag}
                        title={t`Усі документи з тегом «${tag}»`}
                    >
                        {tag}
                    </Link>
                </li>
            ))}
        </ul>
    );
}
