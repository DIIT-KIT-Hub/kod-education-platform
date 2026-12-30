import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save, X } from "lucide-react";
import { useRef, useState, type SubmitEvent } from "react";
import { describeError } from "@/shared/api/problem";
import type { SignerGroupDto, UserLookupItemDto } from "@/shared/api/schema";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import {
    groupPeopleQuery,
    maxGroupMembers,
    maxGroupNameLength,
    refreshSignerGroups,
    signerGroupsApi,
    signerGroupsQuery,
} from "@/features/documents/api/signerGroupsApi";
import styles from "./SignerGroupDialog.module.css";

/**
 * Props of {@link SignerGroupDialog}.
 */
export interface SignerGroupDialogProps {
    /** The group to change; null for a new one. */
    readonly group: SignerGroupDto | null;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * The form of a group: its name and its people.
 * @param props The props.
 * @returns The dialog.
 */
export function SignerGroupDialog({ group, open, onClose }: SignerGroupDialogProps) {
    const { refetch } = useQuery(signerGroupsQuery);
    return (
        <EditedRecord latest={group} reload={() => readAgain(refetch, (all) => all.find(({ id }) => id === group?.id))}>
            {(record) => <GroupForm group={record} open={open} onClose={onClose} />}
        </EditedRecord>
    );
}

/**
 * The dialog with the group's name and people.
 * @param props The props.
 * @returns The dialog.
 */
function GroupForm({ group, open, onClose }: SignerGroupDialogProps) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const queryClient = useQueryClient();
    const form = useRef<HTMLFormElement>(null);
    const [name, setName] = useState(group?.name ?? "");
    const [members, setMembers] = useState<readonly UserLookupItemDto[]>(group?.members ?? []);
    const [term, setTerm] = useState("");
    const [checked, setChecked] = useState(false);
    const [refused, setRefused] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    const found = useQuery(groupPeopleQuery(term));
    const nameless = name.trim() === "";
    useTouched(() => name !== (group?.name ?? "") || members !== (group?.members ?? members));
    const full = members.length >= maxGroupMembers;

    /**
     * Adds a found person.
     * @param person The person.
     */
    function add(person: UserLookupItemDto | null): void {
        if (person) {
            setMembers([...members, person]);
        }
    }

    /**
     * Saves the group, or leads to the first field that is not filled.
     * @param event The submission.
     */
    async function save(event: SubmitEvent<HTMLFormElement>): Promise<void> {
        event.preventDefault();
        setChecked(true);
        if (nameless || members.length === 0) {
            form.current?.querySelectorAll("input")[nameless ? 0 : 1]?.focus();
            return;
        }

        setBusy(true);
        setRefused(null);
        try {
            const body = { name: name.trim(), memberIds: members.map((member) => member.id) };
            await (group ? signerGroupsApi.update(group.id, { ...body, revision: group.revision }) : signerGroupsApi.create(body));
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            setRefused(describeError(failure, t`Не вдалося зберегти групу. Спробуйте ще раз.`));
            return;
        } finally {
            setBusy(false);
        }

        onClose();
        toast(group ? t`Групу змінено` : t`Групу створено`);
        await refreshSignerGroups(queryClient);
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={busy}
            title={group ? t`Редагувати групу` : t`Нова група`}
            description={t`Документ отримають усі учасники групи. Щойно хтось один виконає крок, іншим він уже не потрібен.`}
        >
            <form ref={form} className={layout.stack} noValidate onSubmit={(event) => void save(event)}>
                <StaleRecord title={t`Групу змінено в іншому місці`} />
                <Field label={t`Назва групи`} required error={checked && nameless ? t`Вкажіть назву групи.` : undefined}>
                    {(ids) => (
                        <TextInput {...ids} value={name} maxLength={maxGroupNameLength} onChange={(event) => setName(event.target.value)} />
                    )}
                </Field>
                {full ? (
                    <p
                        className={[layout.textSm, layout.muted].join(" ")}
                    >{t`У групі вже найбільша кількість людей: ${maxGroupMembers}.`}</p>
                ) : (
                    <PersonSearch
                        label={t`Додати людину`}
                        error={checked && members.length === 0 ? t`Додайте до групи хоча б одну людину.` : undefined}
                        term={term}
                        onTerm={setTerm}
                        found={found.data?.filter((person) => !members.some((member) => member.id === person.id))}
                        onPerson={add}
                    />
                )}
                {members.length > 0 && (
                    <ul className={styles.people} aria-label={t`Учасники групи`}>
                        {members.map((member) => (
                            <li key={member.id} className={styles.person}>
                                <PersonName name={member.fullName} photoId={member.photoId} meta={member.position ?? member.email} />
                                <Button
                                    variant="ghost"
                                    iconOnly
                                    icon={X}
                                    onClick={() => setMembers(members.filter((item) => item.id !== member.id))}
                                >
                                    {t`Прибрати з групи: ${member.fullName}`}
                                </Button>
                            </li>
                        ))}
                    </ul>
                )}
                {refused && <Alert tone="danger">{refused}</Alert>}
                <DialogActions>
                    <Button variant="secondary" disabled={busy} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={busy}>
                        {t`Зберегти групу`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
