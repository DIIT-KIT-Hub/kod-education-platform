import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, Download, FileX, Printer } from "lucide-react";
import { useState, type ReactNode } from "react";
import { isRefusal } from "@/shared/api/loadErrors";
import { apiUrl } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import { openPrintable } from "@/shared/exchange/print";
import { numberLabel } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { toast } from "@/shared/ui/Toast";
import styles from "./PaperPage.module.css";

/**
 * Props of {@link PaperPage}.
 */
export interface PaperPageProps {
    /** The document. */
    readonly documentId: string;
    /** Its registration number; null until it is registered. */
    readonly number: string | null;
    /** What the paper is («Аркуш підписів»). */
    readonly title: string;
    /** The address of the same paper as a PDF of the server (`/api/v1/documents/{id}/sheet.pdf`). */
    readonly pdf: string;
    /** The organization the document belongs to. */
    readonly organization: string | undefined;
    /** A line under the title on the paper. */
    readonly lead?: ReactNode;
    /** What stands above the paper on the screen only. */
    readonly tools?: ReactNode;
    /** The content of the paper. */
    readonly children: ReactNode;
}

/**
 * A page made for paper: the sheet on the screen, and above it the ways to take it as the server's PDF or to print that PDF.
 * The browser's own printing of the page leaves the sheet alone too.
 * @param props The props.
 * @returns The page.
 */
export function PaperPage({ documentId, number, title, pdf, organization, lead, tools, children }: PaperPageProps) {
    const { t } = useLingui();
    return (
        <div className={layout.stackLg}>
            <div className={layout.stackLg} data-screen-only="">
                <PageHeader
                    title={title}
                    subtitle={t`«Друкувати» відкриває готовий PDF у новій вкладці: надрукуйте його звідти.`}
                    documentTitle={`${title} ${t(numberLabel(number))}`}
                    breadcrumbs={[
                        { text: t`Документи`, to: "/documents" },
                        { text: t(numberLabel(number)), to: `/documents/${documentId}` },
                        { text: title },
                    ]}
                    actions={<PaperActions pdf={pdf} title={title} />}
                />
                {tools}
            </div>
            <article className={styles.paper} aria-label={title}>
                <header className={styles.head}>
                    {organization && <p className={styles.organization}>{organization}</p>}
                    <h2 className={styles.title}>{title}</h2>
                    {lead && <p className={styles.lead}>{lead}</p>}
                </header>
                {children}
            </article>
        </div>
    );
}

/**
 * Props of {@link PaperActions}.
 */
interface PaperActionsProps {
    /** The address of the PDF. */
    readonly pdf: string;
    /** What the paper is: the file is called so when the server gives no name. */
    readonly title: string;
}

/**
 * The PDF of the paper: saved, or opened in a new tab, where the browser prints a finished file without the address of the
 * site and without empty sheets.
 * @param props The props.
 * @returns The buttons.
 */
function PaperActions({ pdf, title }: PaperActionsProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);

    /**
     * Saves the PDF.
     */
    async function save(): Promise<void> {
        setBusy(true);
        try {
            const name = await downloadFile(apiUrl(pdf), `${title}.pdf`);
            toast(t`Файл ${name} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завантажити файл. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <>
            <Button icon={Download} busy={busy} onClick={() => void save()}>
                {t`Завантажити PDF`}
            </Button>
            <Button variant="secondary" icon={Printer} onClick={() => openPrintable(pdf)}>
                {t`Друкувати`}
            </Button>
        </>
    );
}

/**
 * The page when its document could not be read: a refusal is said here, any other failure is a toast already.
 * @param props The heading and the failure.
 * @returns The page.
 */
export function PaperUnavailable({ title, error }: { readonly title: string; readonly error: unknown }) {
    const { t } = useLingui();
    return (
        <>
            <PageHeader title={title} breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: title }]} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState icon={FileX} title={t`Документ не знайдено`} text={t`Документ не існує, або у Вас немає до нього доступу.`}>
                        <ButtonLink to="/documents" icon={ArrowLeft}>
                            {t`До документів`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}

/**
 * The mark of a document that was annulled: whoever holds the paper must not take it for one in force.
 * @param props When it was annulled (nothing is shown for a document in force) and the number of the act.
 * @returns The mark.
 */
export function PaperAnnulment({ annulledAt, actNumber }: { readonly annulledAt: string | null; readonly actNumber: string | null }) {
    const { t } = useLingui();
    if (annulledAt === null) {
        return null;
    }

    const moment = formatDateTime(annulledAt);
    return (
        <section className={styles.annulment}>
            <h3 className={styles.annulmentTitle}>{t`Документ анульовано`}</h3>
            <p>{t`За згодою сторін він не чинний з ${moment}.`}</p>
            {actNumber && <p>{t`Акт про анулювання № ${actNumber}`}</p>}
        </section>
    );
}

/**
 * A section of the paper.
 * @param props The heading and the content.
 * @returns The section.
 */
export function PaperSection({ title, children }: { readonly title: string; readonly children: ReactNode }) {
    return (
        <section className={styles.section}>
            <h3 className={styles.sectionTitle}>{title}</h3>
            {children}
        </section>
    );
}

/**
 * A list of blocks none of which is split between two pages.
 * @param props The blocks ({@link PaperBlock}).
 * @returns The list.
 */
export function PaperBlocks({ children }: { readonly children: ReactNode }) {
    return <ol className={styles.blocks}>{children}</ol>;
}

/**
 * A signature or a decision on the paper.
 * @param props The person and the facts.
 * @returns The block.
 */
export function PaperBlock({ title, children }: { readonly title: string; readonly children: ReactNode }) {
    return (
        <li className={styles.block}>
            <h4 className={styles.blockTitle}>{title}</h4>
            {children}
        </li>
    );
}

/**
 * A fact: its name, its value and whether the value is read letter by letter (a checksum, a serial number).
 */
export type PaperFact = readonly [name: string, value: ReactNode, exact?: boolean];

/**
 * Facts with their names; the ones without a value are left out.
 * @param props The facts.
 * @returns The list.
 */
export function PaperFacts({ facts }: { readonly facts: readonly PaperFact[] }) {
    return (
        <dl className={styles.facts}>
            {facts
                .filter(([, value]) => value !== null && value !== undefined && value !== "")
                .map(([name, value, exact]) => (
                    <div key={name} className={styles.fact}>
                        <dt>{name}</dt>
                        <dd className={exact ? styles.mono : undefined}>{value}</dd>
                    </div>
                ))}
        </dl>
    );
}
