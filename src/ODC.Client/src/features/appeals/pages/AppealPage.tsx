import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Eye } from "lucide-react";
import { useState } from "react";
import { useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import type { AppealDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { appealQuery } from "@/features/appeals/api/appealsApi";
import { AppealActions } from "@/features/appeals/components/AppealActions";
import { AppealAnswer, AppealFiles } from "@/features/appeals/components/AppealDocuments";
import { AppealApplicant, AppealFacts } from "@/features/appeals/components/AppealFacts";
import { AppealMissing } from "@/features/appeals/components/AppealMissing";
import styles from "@/features/appeals/components/appeals.module.css";
import { AppealStateBadge } from "@/features/appeals/components/AppealStateBadge";
import { AppealTimeline } from "@/features/appeals/components/AppealTimeline";
import { AssignDialog, type AppealChangeProps } from "@/features/appeals/components/AssignDialog";
import { CloseDialog } from "@/features/appeals/components/CloseDialog";
import { ExtendDialog } from "@/features/appeals/components/ExtendDialog";
import { LinkDocumentDialog } from "@/features/appeals/components/LinkDocumentDialog";
import { PlanReturnDialog } from "@/features/appeals/components/PlanReturnDialog";
import { RedirectDialog } from "@/features/appeals/components/RedirectDialog";
import { ReopenDialog } from "@/features/appeals/components/ReopenDialog";
import { ReturnDialog } from "@/features/appeals/components/ReturnDialog";
import { SetAsideDialog } from "@/features/appeals/components/SetAsideDialog";
import { ShortenDialog } from "@/features/appeals/components/ShortenDialog";
import { isOpen, type AppealDialog } from "@/features/appeals/lib/appeals";

/**
 * A citizen's appeal: its facts, the applicant, the answer, the documents, what may be done and what happened.
 * @returns The page.
 */
export function AppealPage() {
    const { id = "" } = useParams();
    const appeal = useQuery(appealQuery(id));
    if (appeal.isPending) {
        return <SkeletonPage />;
    }

    // A refresh that merely failed keeps what is shown; a refusal means the item is gone or no longer the person's.
    if (!appeal.data || isRefusal(appeal.error)) {
        return <AppealMissing error={appeal.error} />;
    }

    return <AppealView key={appeal.data.id} appeal={appeal.data} />;
}

/** The dialog last opened. The number begins a fresh form every time. */
interface OpenedDialog {
    /** Which dialog it is; null before the first one. */
    readonly dialog: AppealDialog | null;
    /** Which opening it is. */
    readonly turn: number;
}

/**
 * The loaded appeal.
 * @param props The appeal.
 * @returns The view.
 */
function AppealView({ appeal }: { readonly appeal: AppealDto }) {
    const { t } = useLingui();
    const [opened, setOpened] = useState<OpenedDialog>({ dialog: null, turn: 0 });
    const [open, setOpen] = useState(false);

    /**
     * Opens the dialog of an action with a fresh form.
     * @param dialog The dialog.
     */
    function show(dialog: AppealDialog): void {
        setOpened({ dialog, turn: opened.turn + 1 });
        setOpen(true);
    }

    return (
        <>
            <PageHeader title={appeal.subject} breadcrumbs={[{ text: t`Звернення громадян`, to: "/appeals" }, { text: appeal.index }]}>
                <div className={layout.cluster}>
                    <AppealStateBadge state={appeal.state} />
                    {isOpen(appeal) && <DeadlineBadge dueAt={appeal.dueAt} />}
                    {appeal.isControlled && (
                        <Badge tone="outline" icon={Eye}>
                            {t`На контролі`}
                        </Badge>
                    )}
                    {appeal.isUrgent && <Badge tone="warning">{t`Терміновий запит`}</Badge>}
                    {appeal.isCollective && <Badge>{t`Колективне`}</Badge>}
                    {appeal.isRepeated && <Badge>{t`Повторне`}</Badge>}
                </div>
            </PageHeader>
            {/* The next step comes before the facts on a narrow screen; from desktop widths it stands beside them. */}
            <div className={styles.page}>
                <AppealActions appeal={appeal} onOpen={show} />
                <div className={[layout.stackLg, styles.main].join(" ")}>
                    <AppealFacts appeal={appeal} />
                    <AppealApplicant appeal={appeal} />
                    <AppealAnswer appeal={appeal} onChoose={() => show("answer")} />
                    <AppealFiles appeal={appeal} onChoose={() => show("file")} />
                </div>
                <AppealTimeline actions={appeal.timeline} />
            </div>
            {opened.dialog && (
                <ActionDialog key={opened.turn} dialog={opened.dialog} appeal={appeal} open={open} onClose={() => setOpen(false)} />
            )}
        </>
    );
}

/**
 * The dialog of an action.
 * @param props The dialog, the appeal and what closes it.
 * @returns The dialog.
 */
function ActionDialog({ dialog, ...props }: AppealChangeProps & { readonly dialog: AppealDialog }) {
    switch (dialog) {
        case "assign":
            return <AssignDialog {...props} />;
        case "extend":
            return <ExtendDialog {...props} />;
        case "shorten":
            return <ShortenDialog {...props} />;
        case "planReturn":
            return <PlanReturnDialog {...props} />;
        case "return":
            return <ReturnDialog {...props} />;
        case "setAside":
            return <SetAsideDialog {...props} />;
        case "redirect":
            return <RedirectDialog {...props} />;
        case "close":
            return <CloseDialog {...props} />;
        case "reopen":
            return <ReopenDialog {...props} />;
        case "answer":
            return <LinkDocumentDialog {...props} isAnswer />;
        case "file":
            return <LinkDocumentDialog {...props} isAnswer={false} />;
    }
}
