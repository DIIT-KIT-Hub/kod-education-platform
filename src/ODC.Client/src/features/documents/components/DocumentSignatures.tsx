import { Trans, useLingui } from "@lingui/react/macro";
import { BadgeCheck, Download, FileX, SearchX, ShieldAlert } from "lucide-react";
import { Link } from "react-router";
import { apiUrl } from "@/shared/api/organization";
import type { AnnulledSignatureItemDto, DocumentDetailsDto, DocumentRefusalItemDto, DocumentSignatureItemDto } from "@/shared/api/schema";
import { annulmentReasonNames, packagingNames, signatureCheckNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { matchesWords } from "@/shared/lib/pagedList";
import { momentOf } from "@/shared/lib/sorting";
import { defaultPageSize, useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { ActedFor } from "@/features/documents/components/ActedFor";
import { VerificationProtocolLink } from "@/features/documents/components/DocumentPaperLinks";
import { SealName } from "@/features/documents/components/SealName";
import styles from "./DocumentSignatures.module.css";

/** The view parameter of the page of the signatures. */
const signaturesPage = "signatures";

/** The view parameter of the search among the signatures. */
const signaturesSearch = "signer";

/** The view parameter of the page of the annulled signatures. */
const annulledPage = "annulled";

/** The view parameter of the page of the earlier refusals. */
const refusalsPage = "refusals";

/**
 * A signature with its place among those of the document.
 */
interface NumberedSignature {
    /** The place, from 1. */
    readonly number: number;
    /** The signature. */
    readonly signature: DocumentSignatureItemDto;
}

/**
 * Whose name a signature is listed under: the person of the certificate, of a seal the organization.
 * @param signature The signature.
 * @returns The name.
 */
function signerOf({
    kind,
    organizationName,
    certificate,
}: Pick<DocumentSignatureItemDto, "kind" | "organizationName" | "certificate">): string | null | undefined {
    return kind === "Seal" ? organizationName : certificate.subjectFullName;
}

/**
 * The signatures of a document: who signed, when, with which certificate and the file each signature left. One or
 * hundreds, so they are a paged grid, with a search by name once they take more than a page.
 * @param props The document.
 * @returns The card.
 */
export function DocumentSignatures({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const { signatures } = document;
    const long = signatures.length > defaultPageSize;
    const abroad = signatures.some((signature) => signature.check === "European");
    const verified = abroad
        ? t`Сервер перевірив кожен підпис і документ. Сертифікати, видані в ЄС, перевірено за списками довіри ЄС засобом EU DSS.`
        : t`Сервер перевірив кожен підпис, документ і кваліфікований сертифікат.`;
    const summary = signatures.every((signature) => signature.check !== "Library")
        ? verified
        : t`Електронні підписи, накладені на документ`;
    const term = long ? (params.get(signaturesSearch) ?? "") : "";
    const numbered = signatures.map((signature, index): NumberedSignature => ({ number: index + 1, signature }));
    const found = numbered.filter(({ signature: { certificate, userName, organizationName, organizationCode } }) =>
        matchesWords(
            [certificate.subjectFullName, userName, certificate.subjectTaxId, organizationName, organizationCode].filter(Boolean).join(" "),
            term,
        ),
    );

    /**
     * Searches the signatures and shows the first page of what was found.
     * @param next The search.
     */
    function find(next: string): void {
        const view = new URLSearchParams(params);
        if (next) {
            view.set(signaturesSearch, next);
        } else {
            view.delete(signaturesSearch);
        }

        view.delete(signaturesPage);
        setParams(view, { replace: true });
    }

    const columns: ListColumn<NumberedSignature>[] = [
        {
            key: "signer",
            title: t`Підписант`,
            sortValue: ({ signature }) => signerOf(signature),
            primary: true,
            render: ({ signature: { certificate, userName, actedFor, isExternal, kind, organizationName, organizationCode } }) => (
                <span className={styles.cell}>
                    {kind === "Seal" ? (
                        <SealName organization={organizationName} code={organizationCode} keeper={userName} />
                    ) : (
                        <>
                            <span className={styles.name}>{certificate.subjectFullName}</span>
                            {certificate.subjectTaxId && <span className={styles.detail}>{certificate.subjectTaxId}</span>}
                        </>
                    )}
                    {isExternal && <span className={styles.detail}>{t`Без облікового запису, за запрошенням`}</span>}
                    {actedFor && <ActedFor actor={userName} absent={actedFor} />}
                </span>
            ),
        },
        { key: "number", title: "№", sortValue: ({ number }) => number, numeric: true, render: ({ number }) => number },
        {
            key: "signed",
            title: t`Підписано`,
            sortValue: ({ signature }) => momentOf(signature.signedAt),
            render: ({ signature }) => (
                <span className={styles.cell}>
                    <span>{formatDateTime(signature.signedAt)}</span>
                    {signature.check === "Library" ? (
                        <Badge tone="warning" icon={ShieldAlert}>
                            {t`Не перевірено`}
                        </Badge>
                    ) : (
                        <Badge tone="success" icon={BadgeCheck}>
                            {t`Перевірено`}
                        </Badge>
                    )}
                    {signature.check !== "Server" && <span className={styles.detail}>{t(signatureCheckNames[signature.check])}</span>}
                </span>
            ),
        },
        {
            key: "signature",
            title: t`Підпис`,
            sortValue: ({ signature }) => signatureName(signature.format, signature.level),
            render: ({ signature }) => (
                <span className={styles.cell}>
                    <span>{signatureName(signature.format, signature.level)}</span>
                    <span className={styles.detail}>{t(packagingNames[signature.packaging])}</span>
                </span>
            ),
        },
        {
            key: "certificate",
            title: t`Сертифікат`,
            sortValue: ({ signature: { certificate } }) => `${certificate.issuerName} ${certificate.serialNumber}`,
            render: ({ signature: { certificate } }) => (
                <span className={styles.cell}>
                    <span>{certificate.issuerName}</span>
                    <span className={[styles.detail, layout.mono].join(" ")}>{certificate.serialNumber}</span>
                </span>
            ),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: ({ signature }) => (
                <ButtonLink
                    href={apiUrl(`/api/v1/documents/${document.id}/signatures/${signature.id}/file`)}
                    download=""
                    variant="secondary"
                    icon={Download}
                    iconOnly
                >
                    {document.combinedSignatureId
                        ? t`Версія після цього підпису`
                        : signature.format === "PAdES"
                          ? t`Підписаний PDF`
                          : t`Файл підпису`}
                </ButtonLink>
            ),
        },
    ];

    return (
        <Card title={t`Підписи`} subtitle={summary} actions={<VerificationProtocolLink documentId={document.id} />}>
            {/* One block of the card: the bar keeps its own distance from the grid. */}
            <div>
                {long && (
                    <FilterBar
                        search={<SearchInput value={term} onSearch={find} placeholder={t`Прізвище, ім'я або РНОКПП`} />}
                        filtered={term !== ""}
                        found={found.length}
                        onReset={() => find("")}
                    />
                )}
                <DataGrid
                    columns={columns}
                    rows={found}
                    rowKey={({ signature }) => signature.id}
                    caption={t`Підписи`}
                    emptyIcon={SearchX}
                    emptyTitle={t`Нікого не знайдено`}
                    emptyAction={term !== "" && <ResetFilters onReset={() => find("")} />}
                    pageParam={signaturesPage}
                />
            </div>
            {hasPermission(user, Permissions.signingUse) && (
                <p className={[layout.textXs, layout.muted].join(" ")}>
                    <Trans>
                        Перевірити будь-який підпис можна на сторінці{" "}
                        <Link className={layout.link} to="/signing/verify">
                            «Перевірка підпису»
                        </Link>
                        .
                    </Trans>
                </p>
            )}
        </Card>
    );
}

/**
 * The signatures that stopped counting after the document changed, each with the version it signed.
 * @param props The document.
 * @returns The card.
 */
export function AnnulledSignatures({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();

    const columns: ListColumn<AnnulledSignatureItemDto>[] = [
        {
            key: "signer",
            title: t`Підписант`,
            sortValue: signerOf,
            primary: true,
            render: ({ certificate, userName, actedFor, kind, organizationName, organizationCode }) => (
                <span className={styles.cell}>
                    {kind === "Seal" ? (
                        <SealName organization={organizationName} code={organizationCode} keeper={userName} />
                    ) : (
                        <span className={styles.name}>{certificate.subjectFullName}</span>
                    )}
                    {actedFor && <ActedFor actor={userName} absent={actedFor} />}
                </span>
            ),
        },
        {
            key: "signed",
            title: t`Підписано`,
            sortValue: (signature) => momentOf(signature.signedAt),
            render: (signature) => formatDateTime(signature.signedAt),
        },
        {
            key: "signature",
            title: t`Підпис`,
            sortValue: (signature) => signatureName(signature.format, signature.level),
            render: (signature) => (
                <span className={styles.cell}>
                    <span>{signatureName(signature.format, signature.level)}</span>
                    <span className={styles.detail}>{signature.signedFileName}</span>
                </span>
            ),
        },
        {
            key: "annulled",
            title: t`Анульовано`,
            sortValue: (signature) => momentOf(signature.annulledAt),
            render: (signature) => (
                <span className={styles.cell}>
                    <span>{formatDateTime(signature.annulledAt)}</span>
                    <span className={styles.detail}>{t(annulmentReasonNames[signature.reason])}</span>
                </span>
            ),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (signature) => {
                const address = `/api/v1/documents/${document.id}/annulled-signatures/${signature.id}`;
                return (
                    <span className={styles.actions}>
                        <ButtonLink href={apiUrl(`${address}/document`)} download="" variant="secondary" icon={Download}>
                            {t`Підписана версія`}
                        </ButtonLink>
                        <ButtonLink href={apiUrl(`${address}/file`)} download="" variant="secondary" icon={Download}>
                            {t`Файл підпису`}
                        </ButtonLink>
                    </span>
                );
            },
        },
    ];

    return (
        <Card
            title={t`Анульовані підписи`}
            subtitle={t`Підписи, які перестали діяти після змін документа. Їхні файли й підписані версії збережено.`}
            actions={document.signatures.length === 0 && <VerificationProtocolLink documentId={document.id} />}
        >
            <DataGrid
                columns={columns}
                rows={document.annulledSignatures}
                rowKey={(signature) => signature.id}
                caption={t`Анульовані підписи`}
                emptyIcon={FileX}
                emptyTitle={t`Нічого не знайдено`}
                pageParam={annulledPage}
            />
        </Card>
    );
}

/**
 * The refusals to sign that no longer stand on the route: the author took the person off it or sent the document again.
 * @param props The document.
 * @returns The card.
 */
export function DocumentRefusals({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();

    const columns: ListColumn<DocumentRefusalItemDto>[] = [
        {
            key: "person",
            title: t`Підписант`,
            sortValue: ({ fullName }) => fullName,
            primary: true,
            render: ({ fullName, actedFor }) => (
                <span className={styles.cell}>
                    <span className={styles.name}>{fullName}</span>
                    {actedFor && <ActedFor actor={fullName} absent={actedFor} />}
                </span>
            ),
        },
        {
            key: "refused",
            title: t`Дата відмови`,
            sortValue: ({ refusedAt }) => momentOf(refusedAt),
            render: ({ refusedAt }) => formatDateTime(refusedAt),
        },
        { key: "reason", title: t`Причина відмови`, sortValue: ({ reason }) => reason, width: 36, render: ({ reason }) => reason },
    ];

    return (
        <Card title={t`Попередні відмови`} subtitle={t`Хто відмовився підписати документ, перш ніж автор змінив його або надіслав знову.`}>
            <DataGrid
                columns={columns}
                rows={document.refusals}
                rowKey={(refusal) => refusal.id}
                caption={t`Попередні відмови`}
                emptyIcon={FileX}
                emptyTitle={t`Нічого не знайдено`}
                pageParam={refusalsPage}
            />
        </Card>
    );
}
