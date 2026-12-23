import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, ArrowRight } from "lucide-react";
import { Link } from "react-router";
import { Icon } from "@/shared/ui/Icon";
import { topicPath } from "@/features/help/lib/contents";
import styles from "./Neighbours.module.css";

/**
 * A page beside the one being read.
 */
interface NeighbourPage {
    /** The topic or the chapter. */
    readonly id: string;
    /** Its title. */
    readonly title: string;
}

/**
 * Props of {@link Neighbours}.
 */
interface NeighboursProps {
    /** The page before; none at the start. */
    readonly previous?: NeighbourPage | undefined;
    /** The page after; none at the end. */
    readonly next?: NeighbourPage | undefined;
}

/**
 * The links to the previous and the next page at the end of a page.
 * @param props The pages.
 * @returns The links.
 */
export function Neighbours({ previous, next }: NeighboursProps) {
    const { t } = useLingui();
    return (
        <nav className={styles.neighbours} aria-label={t`Попередня й наступна сторінки`}>
            {previous && (
                <Link to={topicPath(previous.id)} className={styles.neighbour}>
                    <Icon icon={ArrowLeft} />
                    <span className={styles.text}>
                        <span className={styles.label}>{t`Назад`}</span> <span className={styles.title}>{previous.title}</span>
                    </span>
                </Link>
            )}
            {next && (
                <Link to={topicPath(next.id)} className={styles.neighbour} data-next="">
                    <span className={styles.text}>
                        <span className={styles.label}>{t`Далі`}</span> <span className={styles.title}>{next.title}</span>
                    </span>
                    <Icon icon={ArrowRight} />
                </Link>
            )}
        </nav>
    );
}
