import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { UserPlus, X } from "lucide-react";
import { useState } from "react";
import type { DealRoomRole, UserLookupItemDto } from "@/shared/api/schema";
import { dealRoomRoleNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Select } from "@/shared/ui/Select";
import { dealPeopleQuery, dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { maxDealMembers } from "@/features/deals/lib/deals";
import styles from "./deals.module.css";

/**
 * Props of {@link AddMembersDialog}.
 */
export interface AddMembersDialogProps {
    /** The deal. */
    readonly roomId: string;
    /** Who is in it already. */
    readonly memberIds: readonly string[];
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Adds people to a deal: those of the organization, and anyone of another one by the whole e-mail address.
 * @param props The props.
 * @returns The dialog.
 */
export function AddMembersDialog({ roomId, memberIds, onClose }: AddMembersDialogProps) {
    const { t } = useLingui();
    const run = useDealChange();
    const [term, setTerm] = useState("");
    const [people, setPeople] = useState<readonly UserLookupItemDto[]>([]);
    const [role, setRole] = useState<DealRoomRole>("Member");
    const [saving, setSaving] = useState(false);
    const isFull = memberIds.length + people.length >= maxDealMembers;
    const found = useQuery(dealPeopleQuery(roomId, isFull ? "" : term, role));
    const offered = found.data?.filter(({ id }) => !memberIds.includes(id) && !people.some((person) => person.id === id));

    /**
     * Adds the chosen people.
     */
    async function save(): Promise<void> {
        if (people.length === 0 || saving) {
            return;
        }

        setSaving(true);
        const ids = people.map(({ id }) => id);
        const saved = await run(() => dealsApi.addMembers(roomId, ids, role), t`Учасників додано`);
        setSaving(false);
        if (saved) {
            onClose();
        }
    }

    return (
        <Dialog
            open
            onClose={onClose}
            locked={saving}
            title={t`Додати учасників`}
            description={t`Учасники читають надіслані документи угоди, пишуть у її чаті та пропонують файли.`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={UserPlus} busy={saving} disabled={people.length === 0} onClick={() => void save()}>
                        {t`Додати до угоди`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <PersonSearch
                    label={t`Кого додати`}
                    hint={
                        isFull
                            ? t`Угода може мати не більше ${maxDealMembers} учасників.`
                            : t`Людину з іншої організації шукайте за повною адресою електронної пошти.`
                    }
                    term={term}
                    onTerm={setTerm}
                    found={isFull ? undefined : offered}
                    onPerson={(person) => person && setPeople([...people, person])}
                />
                {people.length > 0 && (
                    <ul className={styles.chips} aria-label={t`Обрані люди`}>
                        {people.map(({ id, fullName }) => (
                            <li key={id}>
                                <button
                                    type="button"
                                    className={styles.chip}
                                    disabled={saving}
                                    aria-label={t`Прибрати: ${fullName}`}
                                    onClick={() => setPeople(people.filter((person) => person.id !== id))}
                                >
                                    {fullName}
                                    <X aria-hidden="true" />
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
                <Field label={t`Роль в угоді`} hint={t`Ведучим може бути лише працівник організації, який має право вести угоди.`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={role}
                            onChange={(value) => setRole(value as DealRoomRole)}
                            options={(["Member", "Lead"] as const).map((value) => ({ value, label: t(dealRoomRoleNames[value]) }))}
                        />
                    )}
                </Field>
            </div>
        </Dialog>
    );
}
