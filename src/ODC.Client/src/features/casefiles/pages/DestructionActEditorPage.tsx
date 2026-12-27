import { Plural, useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, ArrowRight, Send, TriangleAlert } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { CaseFileListItemDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { StepProgress } from "@/shared/ui/StepProgress";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { destructionActsApi, refreshDestructionActs } from "@/features/casefiles/api/destructionActsApi";
import { CaseChoice } from "@/features/casefiles/components/CaseChoice";
import { RetentionTerm } from "@/features/casefiles/components/RetentionTerm";
import { maxReasonLength, retentionLength } from "@/features/casefiles/lib/caseFiles";

/**
 * Draws up an act of destruction: the cases are chosen, looked over once more and sent to the two approvers.
 * @returns The page.
 */
export function DestructionActEditorPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const leaving = useRef(false);
    const heading = useRef<HTMLHeadingElement>(null);
    const [chosen, setChosen] = useState<readonly CaseFileListItemDto[]>([]);
    const [reviewing, setReviewing] = useState<boolean | null>(null);
    const [note, setNote] = useState("");
    const [sending, setSending] = useState(false);
    useUnsavedChanges(() => !leaving.current && chosen.length > 0);
    const isReview = reviewing === true;
    const cases = chosen.length;
    const documents = chosen.reduce((sum, item) => sum + item.documentCount, 0);

    // A step taken by the person puts the focus on its heading; the first look at the page does not.
    useEffect(() => {
        if (reviewing !== null) {
            heading.current?.focus();
        }
    }, [reviewing]);

    /**
     * Sends the act for approval.
     */
    async function send(): Promise<void> {
        setSending(true);
        try {
            const id = await destructionActsApi.prepare(
                chosen.map((item) => item.id),
                note.trim(),
            );
            leaving.current = true;
            toast(t`Акт надіслано на погодження`);
            await refreshDestructionActs(queryClient);
            await navigate(`/case-files/acts/${id}`, { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося скласти акт. Спробуйте ще раз.`), { tone: "error" });
            setSending(false);
        }
    }

    const columns: ListColumn<CaseFileListItemDto>[] = [
        {
            key: "title",
            title: t`Справа`,
            sortValue: (item) => item.title,
            primary: true,
            render: (item) => (
                <>
                    <div className={[layout.truncate, layout.strong].join(" ")}>{item.title}</div>
                    <div className={[layout.truncate, layout.textSm, layout.muted].join(" ")}>{item.unitName}</div>
                </>
            ),
        },
        { key: "index", title: t`Індекс`, sortValue: (item) => item.index, numeric: true, render: (item) => item.index },
        { key: "year", title: t`Рік`, sortValue: (item) => item.year, numeric: true, render: (item) => item.year },
        {
            key: "retention",
            title: t`Строк зберігання`,
            sortValue: (item) => retentionLength(item.retentionKind, item.retentionYears),
            render: (item) => <RetentionTerm kind={item.retentionKind} years={item.retentionYears} />,
        },
        {
            key: "until",
            title: t`Зберігали до`,
            sortValue: (item) => momentOf(item.retainUntil),
            render: (item) => formatDay(item.retainUntil),
        },
        {
            key: "documents",
            title: t`Документів`,
            sortValue: (item) => item.documentCount,
            end: true,
            render: (item) => item.documentCount,
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Новий акт про знищення`}
                breadcrumbs={[
                    { text: t`Справи`, to: "/case-files" },
                    { text: t`Акти про знищення`, to: "/case-files/acts" },
                    { text: t`Новий акт` },
                ]}
            />
            <div className={layout.stackLg}>
                <StepProgress
                    label={t`Кроки складання акта`}
                    steps={[t`Вибір справ`, t({ message: "Перевірка", context: "destruction-act" }), t`Погодження`]}
                    current={isReview ? 1 : 0}
                />
                <h2 ref={heading} tabIndex={-1} className={layout.visuallyHidden}>
                    {isReview ? t`Перевірка акта` : t`Вибір справ`}
                </h2>
                {isReview ? (
                    <>
                        <Alert tone="danger" icon={TriangleAlert} title={t`За цим актом документи знищать назавжди`}>
                            {t`Після двох погоджень і виконання акта файли та підписи не можна буде відновити в кабінеті. Перевірте кожну справу.`}
                        </Alert>
                        <Card title={t`Справи акта`}>
                            <DataGrid
                                columns={columns}
                                rows={chosen}
                                rowKey={(item) => item.id}
                                caption={t`Справи акта`}
                                emptyIcon={TriangleAlert}
                                emptyTitle={t`Справ не вибрано`}
                            />
                        </Card>
                        <Card>
                            <Field label={t`Примітка до акта`} hint={t`Її побачать ті, хто погоджує акт.`}>
                                {(ids) => (
                                    <Textarea
                                        {...ids}
                                        value={note}
                                        maxLength={maxReasonLength}
                                        onChange={(event) => setNote(event.target.value)}
                                    />
                                )}
                            </Field>
                        </Card>
                    </>
                ) : (
                    <Card title={t`Справи, строк зберігання яких минув`}>
                        <CaseChoice chosen={chosen} onChange={setChosen} />
                    </Card>
                )}
                <div className={layout.cluster}>
                    {isReview && (
                        <Button variant="secondary" icon={ArrowLeft} disabled={sending} onClick={() => setReviewing(false)}>
                            {t`Змінити вибір`}
                        </Button>
                    )}
                    {isReview ? (
                        <Button icon={Send} busy={sending} onClick={() => void send()}>
                            {t`Надіслати на погодження`}
                        </Button>
                    ) : (
                        <Button icon={ArrowRight} disabled={cases === 0} onClick={() => setReviewing(true)}>
                            {t`Перевірити акт`}
                        </Button>
                    )}
                    <span className={layout.muted} role="status">
                        <Plural value={cases} one="# справа" few="# справи" many="# справ" other="# справи" />
                        {", "}
                        <Plural value={documents} one="# документ" few="# документи" many="# документів" other="# документа" />
                    </span>
                </div>
            </div>
        </>
    );
}
