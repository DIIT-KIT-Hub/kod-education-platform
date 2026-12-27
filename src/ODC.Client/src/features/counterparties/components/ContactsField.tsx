import { useLingui } from "@lingui/react/macro";
import { ContactRound, Plus, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import {
    contactProblems,
    emptyContact,
    maxContacts,
    type ContactDraft,
    type ContactProblems,
} from "@/features/counterparties/lib/counterparties";
import styles from "./ContactsField.module.css";

/**
 * Props of {@link ContactsField}.
 */
export interface ContactsFieldProps {
    /** The contacts in their order. */
    readonly contacts: readonly ContactDraft[];
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the contacts after a change. */
    readonly onChange: (contacts: readonly ContactDraft[]) => void;
}

/**
 * The people of a counterparty: adds, changes and removes them.
 * @param props The props.
 * @returns The list with the button that adds one.
 */
export function ContactsField({ contacts, checked, onChange }: ContactsFieldProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [announced, setAnnounced] = useState("");
    const full = contacts.length >= maxContacts;

    /**
     * Gives the focus to an element once the list is drawn again.
     * @param selector Where to look.
     */
    function focusNext(selector: string): void {
        requestAnimationFrame(() => root.current?.querySelector<HTMLElement>(selector)?.focus());
    }

    /**
     * Adds an empty contact at the end; its name takes the focus.
     */
    function add(): void {
        const contact = emptyContact();
        onChange([...contacts, contact]);
        focusNext(`[data-contact="${contact.id}"] input`);
    }

    /**
     * Changes a part of a contact.
     * @param id The contact.
     * @param part The new values.
     */
    function change(id: string, part: Partial<Omit<ContactDraft, "id">>): void {
        onChange(contacts.map((contact) => (contact.id === id ? { ...contact, ...part } : contact)));
    }

    /**
     * Takes a contact off; the button that adds one takes the focus.
     * @param id The contact.
     * @param name What it is called.
     */
    function remove(id: string, name: string): void {
        onChange(contacts.filter((contact) => contact.id !== id));
        setAnnounced(t`Прибрано: ${name}`);
        focusNext("[data-add]");
    }

    return (
        <div ref={root} className={layout.stack}>
            {contacts.length === 0 ? (
                <EmptyState
                    icon={ContactRound}
                    title={t`Контактних осіб немає`}
                    text={t`Додайте людей, з якими Ви домовляєтеся про документи.`}
                />
            ) : (
                <ol className={styles.contacts}>
                    {contacts.map((contact, index) => {
                        const number = index + 1;
                        const name = contact.fullName.trim() || t`Контактна особа ${number}`;
                        const problems: ContactProblems = checked ? contactProblems(contact) : {};
                        return (
                            <li key={contact.id} className={styles.contact} data-contact={contact.id}>
                                <div className={styles.head}>
                                    <h3 className={styles.title}>{name}</h3>
                                    <Button variant="ghost" size="sm" iconOnly icon={Trash2} onClick={() => remove(contact.id, name)}>
                                        {t`Прибрати контактну особу: ${name}`}
                                    </Button>
                                </div>
                                <div className={styles.parts}>
                                    <Field label={t`Повне ім'я`} required error={problems.fullName && t(problems.fullName)}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                value={contact.fullName}
                                                maxLength={200}
                                                autoComplete="off"
                                                onChange={(event) => change(contact.id, { fullName: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Посада`}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                value={contact.position}
                                                maxLength={200}
                                                autoComplete="off"
                                                onChange={(event) => change(contact.id, { position: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Електронна пошта`} error={problems.email && t(problems.email)}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                type="email"
                                                value={contact.email}
                                                maxLength={256}
                                                autoComplete="off"
                                                onChange={(event) => change(contact.id, { email: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Телефон`}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                type="tel"
                                                value={contact.phone}
                                                maxLength={32}
                                                autoComplete="off"
                                                onChange={(event) => change(contact.id, { phone: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Примітка`} className={styles.whole}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                value={contact.note}
                                                maxLength={300}
                                                autoComplete="off"
                                                onChange={(event) => change(contact.id, { note: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                </div>
                            </li>
                        );
                    })}
                </ol>
            )}
            <div className={layout.cluster}>
                <Button variant="secondary" size="sm" icon={Plus} data-add disabled={full} onClick={add}>
                    {t`Додати контактну особу`}
                </Button>
                {full && (
                    <span className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Більше контактних осіб додати не можна. Найбільша кількість: ${maxContacts}.`}
                    </span>
                )}
            </div>
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
