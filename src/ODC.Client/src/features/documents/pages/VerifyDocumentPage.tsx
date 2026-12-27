import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BadgeCheck, CircleX, Hourglass, RotateCw, SearchX, ShieldAlert, Timer } from "lucide-react";
import { useState, type ReactNode } from "react";
import { useNavigate, useParams } from "react-router";
import { ApiError } from "@/shared/api/problem";
import type { PublicSignatureDto, VerifiedAnnexDto, VerifiedDocumentDto } from "@/shared/api/schema";
import { participantRoleNames, signatureCheckNames } from "@/shared/i18n/display";
import { formatDate, formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { MaintenanceBanner } from "@/shared/maintenance";
import { LanguageSwitch } from "@/shared/session/LanguageSwitch";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { BrandMark } from "@/shared/ui/Brand";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { publicVerificationQuery } from "@/features/documents/api/documentVerificationApi";
import { LocalFileCheck } from "@/features/documents/components/LocalFileCheck";
import { PagedItems } from "@/shared/ui/PagedItems";
import { PublicImportedSignatures } from "@/features/documents/components/PublicImportedSignatures";
import { codeOf, importedStateText, levelMeaning, stateTexts } from "@/features/documents/lib/verification";
import styles from "./VerifyDocumentPage.module.css";

/** The longest code the server reads (matches VerificationAddress.MaxLength). */
const codeMaxLength = 128;

/** The looks of the states of a document. */
const stateLooks = {
    valid: { tone: "inverse", icon: BadgeCheck },
    pending: { tone: "outline", icon: Hourglass },
    invalid: { tone: "danger", icon: CircleX },
} as const;

/**
 * The public page a QR code of a printed copy opens, for anybody, without a sign-in: the few facts of the document, its
 * signatures and the comparison with a file of one's own. Without a code in the address it asks for one.
 * @returns The page.
 */
export function VerifyDocumentPage() {
    const { t } = useLingui();
    const { code = "" } = useParams();
    return (
        <div className={styles.page}>
            <header className={styles.brand}>
                <BrandMark compact /> {t`КОД`}
                <LanguageSwitch />
            </header>
            <main className={styles.main}>
                <MaintenanceBanner />
                {code ? (
                    <Verification key={code} code={code} />
                ) : (
                    <>
                        <Heading
                            title={t`Перевірка документа`}
                        >{t`Відскануйте QR-код із паперової копії або введіть адресу, надруковану поруч із ним.`}</Heading>
                        <CodeForm />
                    </>
                )}
            </main>
        </div>
    );
}

/**
 * The heading of the page, which also names the tab.
 * @param props The title and the text under it.
 * @returns The heading.
 */
function Heading({ title, children }: { readonly title: string; readonly children?: ReactNode }) {
    return (
        <div className={styles.header}>
            <DocumentTitle>{title}</DocumentTitle>
            <h1 tabIndex={-1}>{title}</h1>
            {children && <p className={layout.muted}>{children}</p>}
        </div>
    );
}

/**
 * Asks for the code of a paper copy, or for the whole address printed on it.
 * @returns The form.
 */
function CodeForm() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const [text, setText] = useState("");
    const [missing, setMissing] = useState(false);
    return (
        <Card>
            <form
                className={styles.form}
                noValidate
                onSubmit={(event) => {
                    event.preventDefault();
                    const code = codeOf(text);
                    if (code) {
                        void navigate(`/verify/${encodeURIComponent(code)}`);
                    } else {
                        setMissing(true);
                    }
                }}
            >
                <Field
                    label={t`Код або адреса з аркуша`}
                    hint={t`Великі й малі літери та пробіли не мають значення.`}
                    error={missing ? t`Введіть код.` : undefined}
                >
                    {(control) => (
                        <TextInput
                            {...control}
                            value={text}
                            autoComplete="off"
                            autoCapitalize="characters"
                            spellCheck={false}
                            onChange={(event) => {
                                setText(event.target.value);
                                setMissing(false);
                            }}
                        />
                    )}
                </Field>
                <Button type="submit">{t`Перевірити`}</Button>
            </form>
        </Card>
    );
}

/**
 * The document of a code, or why it cannot be shown.
 * @param props The code.
 * @returns The content.
 */
function Verification({ code }: { readonly code: string }) {
    const { t } = useLingui();
    // Longer than any code: the server would only say that the field is too long.
    const impossible = code.length > codeMaxLength;
    const document = useQuery({ ...publicVerificationQuery(code), enabled: !impossible });

    if (document.data) {
        return <VerifiedDocument document={document.data} />;
    }

    const failure = document.error;
    if (impossible || (failure instanceof ApiError && (failure.status === 404 || failure.status === 400))) {
        return (
            <>
                <DocumentTitle>{t`Документ не знайдено`}</DocumentTitle>
                <Card>
                    <EmptyState
                        page
                        icon={SearchX}
                        title={t`Документ не знайдено`}
                        text={t`Код введено з помилкою, його відкликали або такого документа немає. Папір із таким кодом нічого не підтверджує: зверніться до організації, яка його видала.`}
                    />
                </Card>
                <CodeForm />
            </>
        );
    }

    if (failure) {
        const limited = failure instanceof ApiError && failure.status === 429;
        const minutes = Math.max(1, Math.ceil(((failure instanceof ApiError ? failure.retryAfter : undefined) ?? 0) / 60_000));
        const title = limited ? t`Забагато перевірок` : t`Не вдалося перевірити документ`;
        return (
            <>
                <DocumentTitle>{title}</DocumentTitle>
                <Card>
                    <EmptyState
                        page
                        icon={limited ? Timer : ShieldAlert}
                        title={title}
                        text={
                            limited
                                ? t`З Вашої мережі надійшло забагато запитів. Спробуйте ще раз через ${minutes} хв.`
                                : t`Це не означає, що документ недійсний. Спробуйте ще раз трохи пізніше.`
                        }
                    >
                        <Button icon={RotateCw} busy={document.isFetching} onClick={() => void document.refetch()}>
                            {t`Спробувати ще раз`}
                        </Button>
                    </EmptyState>
                </Card>
            </>
        );
    }

    return (
        <>
            <Heading title={t`Перевірка документа`} />
            <Card>
                <SkeletonText lines={6} />
            </Card>
        </>
    );
}

/**
 * The found document.
 * @param props The document.
 * @returns The content.
 */
function VerifiedDocument({ document }: { readonly document: VerifiedDocumentDto }) {
    const { t } = useLingui();
    const number = document.registrationNumber;
    const state = document.isImported ? importedStateText : stateTexts[document.state];
    const look = stateLooks[state.standing];
    const annulled = document.annulledSignatures;
    return (
        <>
            <Heading title={number ? t`Документ № ${number}` : t`Документ без номера`}>{document.organizationName}</Heading>

            <Alert tone={look.tone} icon={look.icon} title={t(state.title)}>
                {t(state.text)}
            </Alert>

            <Card title={t`Відомості`} subtitle={t`Звірте їх із папером, який маєте.`}>
                <DescriptionList
                    items={[
                        [t`Організація`, document.organizationName],
                        [t`Реєстраційний номер`, number],
                        ...(document.mainDocumentNumber ? ([[t`Додаток до документа №`, document.mainDocumentNumber]] as const) : []),
                        [t`Дата реєстрації`, number && formatDate(document.registeredAt)],
                        [t`Анульовано`, document.annulledAt && formatDateTime(document.annulledAt)],
                        // A type the organization made itself is its own vocabulary: the server does not name it here.
                        ...(document.typeName ? ([[t`Вид документа`, document.typeName]] as const) : []),
                        [t`Розмір файлу`, formatFileSize(document.fileSize)],
                        [
                            "SHA-256",
                            <span key="hash" className={[layout.mono, layout.textSm].join(" ")}>
                                {document.fileSha256}
                            </span>,
                        ],
                    ]}
                />
            </Card>

            {document.isImported ? (
                <PublicImportedSignatures signatures={document.importedSignatures} />
            ) : (
                <Card title={t`Підписи`}>
                    {document.signatures.length === 0 ? (
                        <p className={layout.muted}>{t`Чинних підписів немає.`}</p>
                    ) : (
                        <PagedItems items={document.signatures}>
                            {(shown, offset) => (
                                <ol start={offset + 1} className={styles.signatures}>
                                    {shown.map((signature) => (
                                        <PublicSignature
                                            key={`${signature.certificateSerialNumber} ${signature.signedAt}`}
                                            signature={signature}
                                        />
                                    ))}
                                </ol>
                            )}
                        </PagedItems>
                    )}
                    {annulled > 0 && <p className={layout.muted}>{t`Анульовано підписів після змін документа: ${annulled}`}</p>}
                </Card>
            )}

            {document.annexes.length > 0 && <Annexes annexes={document.annexes} />}

            <LocalFileCheck expected={document.fileSha256} size={document.fileSize} />
        </>
    );
}

/**
 * The annexes of the document: each is verified by its own code.
 * @param props The annexes.
 * @returns The card.
 */
function Annexes({ annexes }: { readonly annexes: readonly VerifiedAnnexDto[] }) {
    const { t } = useLingui();
    return (
        <Card
            title={t`Додатки`}
            subtitle={t`Файли, які належать до цього документа. Кожен підписаний додаток має власну сторінку перевірки.`}
        >
            <PagedItems items={annexes}>
                {(shown, offset) => (
                    <ol start={offset + 1} className={styles.signatures}>
                        {shown.map((annex) => {
                            const { registrationNumber } = annex;
                            const name = registrationNumber ? t`Додаток № ${registrationNumber}` : t`Додаток без номера`;
                            return (
                                <li key={registrationNumber ?? annex.fileSha256} className={styles.signature}>
                                    <h3 className={styles.signer}>{name}</h3>
                                    <DescriptionList
                                        items={[
                                            [t`Розмір файлу`, formatFileSize(annex.fileSize)],
                                            [
                                                "SHA-256",
                                                <span key="hash" className={[layout.mono, layout.textSm].join(" ")}>
                                                    {annex.fileSha256}
                                                </span>,
                                            ],
                                            [t`Чинних підписів`, annex.signatureCount],
                                        ]}
                                    />
                                    {annex.verificationAddress && (
                                        <a className={[layout.link, styles.ownLine].join(" ")} href={annex.verificationAddress}>
                                            {registrationNumber ? t`Перевірити додаток № ${registrationNumber}` : t`Перевірити додаток`}
                                        </a>
                                    )}
                                </li>
                            );
                        })}
                    </ol>
                )}
            </PagedItems>
        </Card>
    );
}

/**
 * A signature on the public page.
 * @param props The signature.
 * @returns The row.
 */
function PublicSignature({ signature }: { readonly signature: PublicSignatureDto }) {
    const { t } = useLingui();
    const meaning = levelMeaning(signature.level);
    const { signerName } = signature;
    return (
        <li className={styles.signature}>
            <h3 className={styles.signer}>{signature.role === "Seal" ? t`Печатка організації: ${signerName}` : signerName}</h3>
            {signature.verifiedByServer ? (
                <Badge tone="success" icon={BadgeCheck}>
                    {t`Перевірено`}
                </Badge>
            ) : (
                <>
                    <Badge tone="warning" icon={ShieldAlert}>
                        {t`Не перевірено`}
                    </Badge>
                    <p className={[layout.textSm, layout.muted].join(" ")}>{t(signatureCheckNames.Library)}</p>
                </>
            )}
            <DescriptionList
                items={[
                    [t`Роль`, t(participantRoleNames[signature.role])],
                    [t`Час підписання`, formatDateTime(signature.signedAt)],
                    [t`Сертифікат видав`, signature.certificateIssuer],
                    [
                        t`Серійний номер`,
                        <span key="serial" className={layout.mono}>
                            {signature.certificateSerialNumber}
                        </span>,
                    ],
                    [t`Рівень підпису`, meaning ? `${signature.level ?? ""} (${t(meaning)})` : signature.level],
                ]}
            />
        </li>
    );
}
