import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronUp, X } from "lucide-react";
import { useState, type MouseEvent, type ReactNode } from "react";
import type { SigningMode, UserLookupItemDto } from "@/shared/api/schema";
import { signingModeNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Segmented } from "@/shared/ui/Segmented";
import { signerSearchQuery } from "@/features/documents/api/documentsApi";
import styles from "./SignersField.module.css";

/**
 * Props of {@link SignersField}.
 */
export interface SignersFieldProps {
    /** The signers in signing order. */
    readonly signers: readonly UserLookupItemDto[];
    /** Called with the changed list. */
    readonly onSigners: (signers: readonly UserLookupItemDto[]) => void;
    /** The signing order mode. */
    readonly mode: SigningMode;
    /** Called with another mode. */
    readonly onMode: (mode: SigningMode) => void;
    /** What to say of a signer under the name (their signature is kept, they may not sign). */
    readonly noteOf?: (signer: UserLookupItemDto) => ReactNode;
}

/**
 * The people of a signing route: a search that adds them, their list with its order, and whether they sign in turn. The
 * same field makes the route of a document and a saved route.
 * @param props The props.
 * @returns The field.
 */
export function SignersField({ signers, onSigners, mode, onMode, noteOf }: SignersFieldProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    // What a screen reader hears after a signer was moved: the buttons alone do not tell the new place.
    const [moved, setMoved] = useState("");
    const suggestions = useQuery(signerSearchQuery(term));
    const candidates = suggestions.data?.filter((user) => !signers.some((signer) => signer.id === user.id));
    // An order needs two signers, and only a route signed in turn has one to show and to change.
    const ordered = mode === "Sequential" && signers.length > 1;

    /**
     * Moves a signer up or down the route. The focus stays on the signer: at the end of the list the pressed button
     * switches off, and its neighbour takes the focus.
     * @param event The click.
     * @param index The signer.
     * @param offset -1 or 1.
     */
    function move(event: MouseEvent<HTMLButtonElement>, index: number, offset: -1 | 1): void {
        const target = index + offset;
        const next = [...signers];
        const [a, b] = [next[index], next[target]];
        if (!a || !b) {
            return;
        }

        next[index] = b;
        next[target] = a;
        onSigners(next);
        const place = target + 1;
        setMoved(t`${a.fullName}: ${place} з ${signers.length}`);

        const pressed = event.currentTarget;
        requestAnimationFrame(() => {
            const other = offset < 0 ? pressed.nextElementSibling : pressed.previousElementSibling;
            (pressed.disabled && other instanceof HTMLElement ? other : pressed).focus();
        });
    }

    return (
        <>
            <Field label={t`Знайти підписанта`}>
                {(ids) => <SearchInput id={ids.id} value={term} placeholder={t`Прізвище, ім'я або електронна пошта`} onSearch={setTerm} />}
            </Field>
            {term.length >= 2 && candidates?.length === 0 && (
                <p className={styles.noResults} role="status">
                    {suggestions.data?.length ? t`Усіх знайдених уже додано до маршруту` : t`Нікого не знайдено`}
                </p>
            )}
            {term.length >= 2 && candidates && candidates.length > 0 && (
                <ul className={styles.results}>
                    {candidates.map((user) => (
                        <li key={user.id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onSigners([...signers, user]);
                                    setTerm("");
                                }}
                            >
                                <PersonName name={user.fullName} photoId={user.photoId} meta={user.position ?? user.email} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}

            {signers.length > 0 && (
                <ol className={styles.route}>
                    {signers.map((signer, index) => (
                        <li key={signer.id} className={styles.routeItem}>
                            {ordered && <span className={styles.routeOrder}>{index + 1}</span>}
                            <Avatar name={signer.fullName} photoId={signer.photoId} size="sm" decorative />
                            <span className={styles.routeBody}>
                                <span className={layout.strong}>{signer.fullName}</span>
                                <span className={[layout.textSm, layout.muted].join(" ")}>{signer.position ?? signer.email}</span>
                                {noteOf?.(signer)}
                            </span>
                            <span className={styles.routeActions}>
                                {ordered && (
                                    <>
                                        <Button
                                            variant="ghost"
                                            size="sm"
                                            iconOnly
                                            icon={ChevronUp}
                                            disabled={index === 0}
                                            onClick={(event) => move(event, index, -1)}
                                        >
                                            {t`Перемістити вище`}
                                        </Button>
                                        <Button
                                            variant="ghost"
                                            size="sm"
                                            iconOnly
                                            icon={ChevronDown}
                                            disabled={index === signers.length - 1}
                                            onClick={(event) => move(event, index, 1)}
                                        >
                                            {t`Перемістити нижче`}
                                        </Button>
                                    </>
                                )}
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    iconOnly
                                    icon={X}
                                    onClick={() => onSigners(signers.filter((item) => item.id !== signer.id))}
                                >
                                    {t`Прибрати`}
                                </Button>
                            </span>
                        </li>
                    ))}
                </ol>
            )}
            <p className={layout.visuallyHidden} aria-live="polite">
                {moved}
            </p>
            {signers.length > 1 && (
                <Segmented
                    label={t`Порядок підписання`}
                    value={mode}
                    onChange={onMode}
                    options={[
                        { value: "Sequential", label: t(signingModeNames.Sequential), hint: t`один за одним` },
                        { value: "Parallel", label: t(signingModeNames.Parallel), hint: t`у будь-якому порядку` },
                    ]}
                />
            )}
        </>
    );
}
