import { useLingui } from "@lingui/react/macro";
import { Save } from "lucide-react";
import { useState, type SubmitEvent } from "react";
import type { ResolutionDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import { ResolutionPeople, toRequest, type ChosenPerson } from "./ResolutionPeople";

/**
 * Props of the dialogs that change a resolution.
 */
export interface ResolutionChangeProps {
    /** The resolution as it is now. */
    readonly resolution: ResolutionDto;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * Changes who carries a resolution out. Whoever has reported stays as they are.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionAssigneesDialog({ resolution, open, onClose }: ResolutionChangeProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const [people, setPeople] = useState<readonly ChosenPerson[]>(() =>
        resolution.assignees.map(({ person, position, part, state }) => ({
            ...person,
            position,
            part,
            settled: state === "Reported" || state === "Accepted",
        })),
    );
    const [checked, setChecked] = useState(false);
    const [busy, setBusy] = useState(false);
    const headless = !people.some((person) => person.part === "Responsible");

    /**
     * Saves the people.
     * @param event The submission.
     */
    async function save(event: SubmitEvent<HTMLFormElement>): Promise<void> {
        event.preventDefault();
        setChecked(true);
        if (headless || busy) {
            return;
        }

        setBusy(true);
        const outcome = await run(
            () => resolutionsApi.setAssignees(resolution.id, toRequest(people), resolution.revision),
            t`Виконавців змінено`,
        );
        setBusy(false);
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            wide
            open={open}
            onClose={onClose}
            locked={busy}
            title={t`Змінити виконавців`}
            description={t`Нові виконавці отримають сповіщення. Хто вже відзвітував, лишається у своїй ролі.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void save(event)}>
                <ResolutionPeople
                    people={people}
                    onChange={setPeople}
                    authorId={resolution.author.id}
                    error={checked && headless ? t`Оберіть відповідальну людину.` : undefined}
                />
                <DialogActions>
                    <Button variant="secondary" disabled={busy} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={busy}>
                        {t`Зберегти виконавців`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
