import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { KeyRound, Pause, Play, Trash2, Undo2 } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { describeError } from "@/shared/api/problem";
import type { OrganizationState } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { adminApi, adminKeys, deletionWaits } from "@/features/admin/api/adminApi";

/**
 * What the actions need to know of an organization.
 */
export interface OrganizationTarget {
    /** The identifier. */
    readonly id: string;
    /** The code. */
    readonly code: string;
    /** The name. */
    readonly name: string;
    /** The state. */
    readonly state: OrganizationState;
    /** Whether its database has PostgreSQL roles of its own (their passwords can be changed). */
    readonly ownRoles: boolean;
    /** When its decided deletion is carried out. */
    readonly deleteAfter: string | null;
    /** How many days pass between the decision to delete it and the deletion (0: at once). */
    readonly deletionGraceDays: number;
    /** When the last attempt to delete it failed. */
    readonly deletionFailedAt: string | null;
}

/**
 * The actions of a platform administrator on organizations: suspend, resume, new database passwords, deletion and its
 * cancellation.
 */
export interface OrganizationActions {
    /** The organization an action runs on, if any. */
    readonly busy: string | null;
    /** Suspends an organization after a confirmation. */
    readonly suspend: (organization: OrganizationTarget) => Promise<void>;
    /** Opens a suspended organization again. */
    readonly resume: (organization: OrganizationTarget) => Promise<void>;
    /** Gives the roles of an organization's database new passwords after a confirmation. */
    readonly rotate: (organization: OrganizationTarget) => Promise<void>;
    /** Takes back a deletion that is not carried out yet: the organization is suspended again. */
    readonly keep: (organization: OrganizationTarget) => Promise<void>;
    /** Opens the deletion dialog of an organization that is suspended or whose deletion waits. */
    readonly remove: (organization: OrganizationTarget) => void;
    /** The deletion dialog (render it once on the page). */
    readonly dialog: ReactNode;
}

/**
 * The actions on organizations with their confirmations, outcomes and the deletion dialog; the registry and the
 * details are loaded again after each one.
 * @param onDeleted Called after an organization was deleted at once (e.g. leave its page).
 * @returns The actions.
 */
export function useOrganizationActions(onDeleted?: () => Promise<void> | void): OrganizationActions {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState<string | null>(null);
    const [deleting, setDeleting] = useState<OrganizationTarget | null>(null);

    /**
     * Loads the registry and the details of organizations again.
     */
    async function reload(): Promise<void> {
        await Promise.all([
            queryClient.invalidateQueries({ queryKey: adminKeys.organizations }),
            queryClient.invalidateQueries({ queryKey: adminKeys.organizationDetails }),
        ]);
    }

    /**
     * Runs an action on an organization, reports its outcome and reloads.
     * @param id The organization.
     * @param action The action; returns the success message.
     */
    async function run(id: string, action: () => Promise<string>): Promise<void> {
        setBusy(id);
        try {
            toast(await action());
            await reload();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(null);
        }
    }

    return {
        busy,
        suspend: async (organization) => {
            const text = t`Організацію не можна буде відкрити, а люди, які працюють лише в ній, втратять доступ до кабінету. Дані збережуться.`;
            if (
                await confirm({
                    title: t`Призупинити «${insideQuotes(organization.name)}»?`,
                    text,
                    confirmText: t`Призупинити`,
                    danger: true,
                })
            ) {
                await run(organization.id, async () => {
                    await adminApi.suspendOrganization(organization.id);
                    return t`Організацію «${insideQuotes(organization.name)}» призупинено`;
                });
            }
        },
        resume: (organization) =>
            run(organization.id, async () => {
                await adminApi.resumeOrganization(organization.id);
                return t`Організація «${insideQuotes(organization.name)}» знову працює`;
            }),
        rotate: async (organization) => {
            const question = t`Змінити паролі бази «${insideQuotes(organization.name)}»?`;
            if (
                await confirm({
                    title: question,
                    text: t`Кабінет одразу почне користуватися новими паролями.`,
                    confirmText: t`Змінити паролі`,
                })
            ) {
                await run(organization.id, async () => {
                    await adminApi.rotateOrganizationPasswords(organization.id);
                    return t`Паролі бази «${insideQuotes(organization.name)}» змінено`;
                });
            }
        },
        keep: (organization) =>
            run(organization.id, async () => {
                await adminApi.cancelOrganizationDeletion(organization.id);
                return t`Видалення скасовано: організація «${insideQuotes(organization.name)}» знову призупинена`;
            }),
        remove: setDeleting,
        dialog: (
            <DeleteOrganizationDialog
                organization={deleting}
                onClose={() => setDeleting(null)}
                onDeleted={async (atOnce) => {
                    setDeleting(null);
                    await reload();
                    if (atOnce) {
                        await onDeleted?.();
                    }
                }}
            />
        ),
    };
}

/**
 * Props of {@link OrganizationActionButtons}.
 */
export interface OrganizationActionButtonsProps {
    /** The organization. */
    readonly organization: OrganizationTarget;
    /** The actions. */
    readonly actions: OrganizationActions;
}

/**
 * The buttons of the actions that fit the state of an organization, for the header of its page.
 * @param props The props.
 * @returns The buttons.
 */
export function OrganizationActionButtons({ organization, actions }: OrganizationActionButtonsProps) {
    const { t } = useLingui();
    const busy = actions.busy === organization.id;
    return (
        <>
            {organization.state === "Active" && (
                <Button variant="secondary" icon={Pause} busy={busy} onClick={() => void actions.suspend(organization)}>
                    {t`Призупинити`}
                </Button>
            )}
            {organization.state === "Suspended" && (
                <>
                    <Button variant="secondary" icon={Play} busy={busy} onClick={() => void actions.resume(organization)}>
                        {t`Відновити`}
                    </Button>
                    <Button
                        variant="dangerQuiet"
                        icon={Trash2}
                        disabled={actions.busy !== null}
                        onClick={() => actions.remove(organization)}
                    >
                        {t`Видалити`}
                    </Button>
                </>
            )}
            {(deletionWaits(organization) || (organization.state === "Deleting" && organization.deletionFailedAt !== null)) && (
                <>
                    <Button variant="secondary" icon={Undo2} busy={busy} onClick={() => void actions.keep(organization)}>
                        {t`Скасувати видалення`}
                    </Button>
                    <Button
                        variant="dangerQuiet"
                        icon={Trash2}
                        disabled={actions.busy !== null}
                        onClick={() => actions.remove(organization)}
                    >
                        {t`Видалити зараз`}
                    </Button>
                </>
            )}
            {organization.ownRoles && organization.state !== "Deleting" && (
                <Button
                    variant="secondary"
                    icon={KeyRound}
                    disabled={actions.busy !== null}
                    onClick={() => void actions.rotate(organization)}
                >
                    {t`Змінити паролі бази`}
                </Button>
            )}
        </>
    );
}

/**
 * Props of {@link DeleteOrganizationDialog}.
 */
interface DeleteOrganizationDialogProps {
    /** The organization to delete (null: closed). */
    readonly organization: OrganizationTarget | null;
    /** Closes the dialog. */
    readonly onClose: () => void;
    /** Called after the deletion was carried out (at once) or decided. */
    readonly onDeleted: (atOnce: boolean) => Promise<void>;
}

/**
 * Deletes a suspended organization after its code is typed again: after the days of grace, or at once when the
 * administrator asks for it (one whose deletion waits already, or a cabinet without days of grace, always at once).
 * @param props The props.
 * @returns The dialog.
 */
function DeleteOrganizationDialog({ organization, onClose, onDeleted }: DeleteOrganizationDialogProps) {
    const { t } = useLingui();
    const [code, setCode] = useState("");
    const [busy, setBusy] = useState(false);
    const [now, setNow] = useState(false);
    const days = organization?.deletionGraceDays ?? 0;
    const choice = organization?.state === "Suspended" && days > 0;
    const atOnce = !choice || now;
    const matches = organization !== null && code.trim().toUpperCase() === organization.code.toUpperCase();

    /**
     * Closes the dialog and forgets the typed code and the choice.
     */
    function close(): void {
        setCode("");
        setNow(false);
        onClose();
    }

    /**
     * Deletes the organization or decides its deletion.
     * @param event The submit event.
     */
    async function submit(event: FormEvent): Promise<void> {
        event.preventDefault();
        if (!organization || !matches) {
            return;
        }

        setBusy(true);
        try {
            await adminApi.deleteOrganization(organization.id, code.trim(), atOnce);
            toast(
                atOnce
                    ? t`Організацію «${insideQuotes(organization.name)}» видалено`
                    : t`Видалення організації «${insideQuotes(organization.name)}» призначено`,
            );
            setCode("");
            setNow(false);
            await onDeleted(atOnce);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити організацію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Dialog
            open={organization !== null}
            onClose={close}
            locked={busy}
            title={t`Видалити організацію назавжди?`}
            description={organization?.name}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void submit(event)}>
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Буде видалено базу даних організації, її ролі PostgreSQL, файли та ключ шифрування, а люди втратять доступ до неї. Повернути все це можна лише з резервної копії оператора.`}
                </p>
                {choice && (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Це станеться за ${plural(days, { one: "# день", few: "# дні", many: "# днів", other: "# дня" })}: до того часу все лишається на місці, і видалення можна скасувати на сторінці організації.`}
                    </p>
                )}
                <Field label={t`Введіть код організації (${organization?.code ?? ""})`}>
                    {(ids) => <TextInput {...ids} value={code} onChange={(event) => setCode(event.target.value)} autoComplete="off" />}
                </Field>
                {choice && (
                    <Checkbox
                        checked={now}
                        onChange={(event) => setNow(event.target.checked)}
                        hint={t`Без очікування і без можливості скасувати.`}
                    >
                        {t`Видалити зараз`}
                    </Checkbox>
                )}
                <DialogActions>
                    <Button variant="secondary" onClick={close} disabled={busy}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={Trash2} busy={busy} disabled={!matches}>
                        {atOnce ? t`Видалити назавжди` : t`Призначити видалення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
