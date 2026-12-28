import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useEffect, useRef, type ReactNode } from "react";
import { Link } from "react-router";
import { MaintenanceBanner } from "@/shared/maintenance";
import { LanguageSwitch } from "@/shared/session/LanguageSwitch";
import { authContextQuery } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { BrandMark } from "@/shared/ui/Brand";
import { ButtonLink } from "@/shared/ui/Button";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import styles from "./PublicPage.module.css";

/**
 * Props of {@link PublicPage}.
 */
export interface PublicPageProps {
    /** Whether the page offers the way to the cabinet: it is no step of a visit without an account. */
    readonly home?: boolean;
    /** Whether the page lays its parts out side by side: it takes more of a wide window. */
    readonly wide?: boolean;
    /** The content. */
    readonly children: ReactNode;
}

/**
 * The way from a public page to the cabinet: its home page, which asks a visitor to sign in first.
 * @returns The link.
 */
export function HomeLink() {
    const { t } = useLingui();
    const signedIn = Boolean(useQuery(authContextQuery).data?.user);
    return (
        <ButtonLink to="/" variant="secondary" size="sm" icon={ArrowLeft}>
            {signedIn ? t`На головну` : t`До сторінки входу`}
        </ButtonLink>
    );
}

/**
 * The frame of a page anybody may open: the name of the cabinet, the language and one column.
 * @param props The props.
 * @returns The page.
 */
export function PublicPage({ home = false, wide = false, children }: PublicPageProps) {
    const { t } = useLingui();
    const mark = (
        <>
            <BrandMark compact /> {t`КОД`}
        </>
    );
    return (
        <div className={styles.page} data-wide={wide || undefined}>
            <header className={styles.brand}>
                {home ? (
                    <Link className={styles.homeMark} to="/">
                        {mark}
                    </Link>
                ) : (
                    mark
                )}
                <LanguageSwitch />
            </header>
            <main className={styles.main}>
                <MaintenanceBanner />
                {home && (
                    <div>
                        <HomeLink />
                    </div>
                )}
                {children}
            </main>
        </div>
    );
}

/**
 * Props of {@link PublicHeading}.
 */
export interface PublicHeadingProps {
    /** The heading, which also names the tab. */
    readonly title: string;
    /** Whether the heading takes the focus as it appears: a new step replaced the one the person worked in. */
    readonly focus?: boolean;
    /** The text under it. */
    readonly children?: ReactNode;
}

/**
 * The heading of a public page or of a step of it.
 * @param props The props.
 * @returns The heading.
 */
export function PublicHeading({ title, focus = false, children }: PublicHeadingProps) {
    const heading = useRef<HTMLHeadingElement>(null);
    useEffect(() => {
        if (focus) {
            heading.current?.focus();
        }
    }, [focus]);
    return (
        <div className={styles.header}>
            <DocumentTitle>{title}</DocumentTitle>
            <h1 ref={heading} tabIndex={-1}>
                {title}
            </h1>
            {children && <p className={layout.muted}>{children}</p>}
        </div>
    );
}
