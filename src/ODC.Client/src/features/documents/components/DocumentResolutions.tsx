import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ClipboardList } from "lucide-react";
import { useEffect, useState } from "react";
import { isGone } from "@/shared/api/loadErrors";
import { useLocation } from "react-router";
import type { ResolutionDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Pager } from "@/shared/ui/Pager";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { documentResolutionsQuery } from "@/features/documents/api/resolutionsApi";
import { branchesOf, pageOfResolution, rootsOf } from "@/features/documents/lib/resolutionTree";
import { itemsPerPage } from "@/shared/ui/PagedItems";
import { ResolutionAssigneesDialog } from "./ResolutionAssigneesDialog";
import { ResolutionControlDialog } from "./ResolutionControlDialog";
import { ResolutionDialog } from "./ResolutionDialog";
import { ResolutionDueDialog } from "./ResolutionDueDialog";
import { ResolutionItem, type ResolutionAction } from "./ResolutionItem";
import { ResolutionReasonDialog } from "./ResolutionReasonDialog";
import { ResolutionReportDialog } from "./ResolutionReportDialog";
import { ResolutionSigningDialog } from "./ResolutionSigningDialog";

/** The start of the anchor of a resolution (`#resolution-{id}`), which the links of notifications and lists carry. */
const resolutionAnchor = "#resolution-";

/**
 * The resolutions on a document as a tree: who asked whom for what and until when, the reports, and what the reader may do
 * about each. Only those the reader may see are here.
 * @param props The document.
 * @returns The card; nothing without resolutions for whoever may not give one.
 */
export function DocumentResolutions({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const { hash } = useLocation();
    const resolutions = useQuery(documentResolutionsQuery(documentId));
    const [action, setAction] = useState<ResolutionAction | null>(null);
    const [open, setOpen] = useState(false);
    // Every opening begins a fresh form.
    const [turn, setTurn] = useState(0);
    // The page the person chose. A link to a resolution opens the page that holds it, until another page is chosen.
    const [chosen, setChosen] = useState<{ readonly hash: string; readonly page: number } | null>(null);
    const loaded = resolutions.data !== undefined;

    // The link of a notification: bring its resolution into view once the list is there; :target marks it.
    useEffect(() => {
        if (loaded && hash.startsWith(resolutionAnchor)) {
            document.getElementById(hash.slice(1))?.scrollIntoView({ block: "center" });
        }
    }, [loaded, hash]);

    if (resolutions.isPending) {
        return (
            <Card title={t`Доручення`}>
                <SkeletonList rows={2} />
            </Card>
        );
    }

    // The reason of a failure is a toast (the query cache); a reload that failed keeps the resolutions already shown.
    const data = resolutions.data;
    if (data === undefined || isGone(resolutions.error) || (data.items.length === 0 && !data.canCreate)) {
        return null;
    }

    const { items, canCreate, requiresSignature } = data;
    const linked = hash.startsWith(resolutionAnchor) && chosen?.hash !== hash ? hash.slice(resolutionAnchor.length) : null;
    const linkedPage = linked === null ? null : pageOfResolution(items, linked, itemsPerPage);
    const shown = pageOf(rootsOf(items), linkedPage ?? chosen?.page ?? 1, itemsPerPage);

    /**
     * Opens the dialog of an action.
     * @param next The action.
     */
    function begin(next: ResolutionAction): void {
        setAction(next);
        setTurn(turn + 1);
        setOpen(true);
    }

    return (
        <Card
            title={t`Доручення`}
            subtitle={items.length > 0 ? t`Доручення за цим документом і їх виконання.` : undefined}
            actions={
                canCreate && (
                    <Button variant="secondary" size="sm" icon={ClipboardList} onClick={() => begin({ kind: "create" })}>
                        {t`Дати доручення`}
                    </Button>
                )
            }
        >
            {items.length === 0 ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Доручень ще немає. Доручіть комусь виконати те, про що йдеться в документі.`}
                </p>
            ) : (
                <div className={layout.stackSm}>
                    <ResolutionItem items={branchesOf(items, shown.items)} parentId={null} onAction={begin} />
                    <Pager
                        page={shown.page}
                        pageSize={shown.pageSize}
                        totalCount={shown.totalCount}
                        onPage={(page) => setChosen({ hash, page })}
                    />
                </div>
            )}
            {action && (
                <ActionDialog
                    key={turn}
                    documentId={documentId}
                    action={action}
                    items={items}
                    requiresSignature={requiresSignature}
                    open={open}
                    onClose={() => setOpen(false)}
                />
            )}
        </Card>
    );
}

/**
 * Props of {@link ActionDialog}.
 */
interface ActionDialogProps {
    /** The document. */
    readonly documentId: string;
    /** What the dialog is for. */
    readonly action: ResolutionAction;
    /** The resolutions as they are now. */
    readonly items: readonly ResolutionDto[];
    /** Whether the type of the document asks for signed resolutions. */
    readonly requiresSignature: boolean;
    /** Whether it is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * The dialog of an action. It works on the resolution as it is now: after a refusal for a change made meanwhile the next
 * attempt carries the new revision.
 * @param props The props.
 * @returns The dialog.
 */
function ActionDialog({ documentId, action, items, requiresSignature, open, onClose }: ActionDialogProps) {
    const user = useCurrentUser();
    if (action.kind === "create") {
        return (
            <ResolutionDialog documentId={documentId} parent={null} requiresSignature={requiresSignature} open={open} onClose={onClose} />
        );
    }

    const resolution = items.find((item) => item.id === action.resolution.id) ?? action.resolution;
    switch (action.kind) {
        case "delegate":
            return (
                <ResolutionDialog
                    documentId={documentId}
                    parent={resolution}
                    requiresSignature={requiresSignature}
                    open={open}
                    onClose={onClose}
                />
            );
        case "sign":
            return <ResolutionSigningDialog resolution={resolution} open={open} onClose={onClose} />;
        case "uncontrol":
            return <ResolutionControlDialog resolution={resolution} open={open} onClose={onClose} />;
        case "due":
            return <ResolutionDueDialog resolution={resolution} open={open} onClose={onClose} />;
        case "assignees":
            return <ResolutionAssigneesDialog resolution={resolution} open={open} onClose={onClose} />;
        case "cancel":
            return <ResolutionReasonDialog resolution={resolution} returned={null} open={open} onClose={onClose} />;
        case "return":
            return <ResolutionReasonDialog resolution={resolution} returned={action.assignee.person} open={open} onClose={onClose} />;
        case "report":
            return (
                <ResolutionReportDialog
                    resolution={resolution}
                    documentId={documentId}
                    assignee={action.assignee}
                    instead={action.assignee.person.id !== user.id}
                    open={open}
                    onClose={onClose}
                />
            );
    }
}
