import { useLingui } from "@lingui/react/macro";
import { useEffect, useRef, type ReactNode } from "react";
import { MaintenanceBanner } from "@/shared/maintenance";
import { LanguageSwitch } from "@/shared/session/LanguageSwitch";
import layout from "@/shared/styles/layout.module.css";
import { BrandMark } from "@/shared/ui/Brand";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import styles from "./PublicPage.module.css";

/**
 * The frame of a page anybody may open: the name of the cabinet, the language and one column.
 * @param props The content.
 * @returns The page.
 */
export function PublicPage({ children }: { readonly children: ReactNode }) {
    const { t } = useLingui();
    return (
        <div className={styles.page}>
            <header className={styles.brand}>
                <BrandMark compact /> {t`КОД`}
                <LanguageSwitch />
            </header>
            <main className={styles.main}>
                <MaintenanceBanner />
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
