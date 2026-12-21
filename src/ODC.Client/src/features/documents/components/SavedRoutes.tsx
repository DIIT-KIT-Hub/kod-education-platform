import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { BookmarkCheck, RefreshCw, Route, SlidersHorizontal, TriangleAlert, Undo2, Users } from "lucide-react";
import { useEffect, useRef, useState, type SubmitEvent } from "react";
import type { SavedRouteDto } from "@/shared/api/schema";
import { describeError } from "@/shared/api/problem";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Segmented } from "@/shared/ui/Segmented";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { refreshSavedRoutes, savedRoutesApi } from "@/features/documents/api/documentsApi";
import { findRoutes, maxRouteNameLength, missingOf, routeNamed, type RouteDraft } from "@/features/documents/lib/savedRoutes";
import { RouteLine, RouteSummary } from "./RouteLine";
import styles from "./SavedRoutes.module.css";

/** How many routes stand in the form itself; the others are in the dialog. */
const quickRoutes = 3;

/** From how many routes the dialog has a search. */
const searchFrom = 6;

/**
 * Props of {@link RouteOption}.
 */
interface RouteOptionProps {
    /** The route. */
    readonly route: SavedRouteDto;
    /** Called when it is chosen. */
    readonly onChoose: (route: SavedRouteDto) => void;
}

/**
 * A saved route as one button: its name, its people on a line and how they sign.
 * @param props The props.
 * @returns The button.
 */
function RouteOption({ route, onChoose }: RouteOptionProps) {
    const { t } = useLingui();
    const missing = missingOf(route).length;
    return (
        <button type="button" className={styles.option} onClick={() => onChoose(route)}>
            <span className={styles.optionHead}>
                <span className={styles.optionName}>{route.name}</span>
                {route.isShared && <Badge icon={Users}>{t`Спільний`}</Badge>}
            </span>
            <span className={styles.optionBody}>
                <RouteLine signers={route.signers} mode={route.signingMode} />
                <span className={[layout.textSm, layout.muted].join(" ")}>
                    <RouteSummary route={route} />
                </span>
            </span>
            {missing > 0 && (
                <span className={styles.warning}>
                    <Icon icon={TriangleAlert} size="sm" />
                    {t`Не можуть підписувати: ${missing}`}
                </span>
            )}
        </button>
    );
}

/**
 * Props of {@link SavedRouteChoice}.
 */
export interface SavedRouteChoiceProps {
    /** The routes the person may use, their own first. */
    readonly routes: readonly SavedRouteDto[];
    /** Whether the form already has signers: the first routes are then behind one button. */
    readonly compact: boolean;
    /** Called with the chosen route. */
    readonly onApply: (route: SavedRouteDto) => void;
}

/**
 * The saved routes in the form of a document. While the route is empty the first ones stand there, one press away; the
 * rest, or all of them once the form has signers, open in a dialog with a search.
 * @param props The props.
 * @returns The choice, or nothing without routes.
 */
export function SavedRouteChoice({ routes, compact, onApply }: SavedRouteChoiceProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    const [term, setTerm] = useState("");
    const count = routes.length;
    if (count === 0) {
        return null;
    }

    const found = findRoutes(routes, term);
    const own = found.filter((route) => !route.isShared);
    const shared = found.filter((route) => route.isShared);

    /**
     * Applies a route and closes the dialog.
     * @param route The route.
     */
    function choose(route: SavedRouteDto): void {
        setOpen(false);
        setTerm("");
        onApply(route);
    }

    return (
        <>
            {compact ? (
                <Button variant="secondary" size="sm" icon={Route} onClick={() => setOpen(true)}>
                    {t`Обрати збережений маршрут`}
                </Button>
            ) : (
                <section className={styles.quick} aria-label={t`Збережені маршрути`}>
                    <div className={layout.rowBetween}>
                        <h3 className={styles.quickTitle}>{t`Збережені маршрути`}</h3>
                        {count > quickRoutes && (
                            <Button variant="ghost" size="sm" onClick={() => setOpen(true)}>
                                {t`Усі (${count})`}
                            </Button>
                        )}
                    </div>
                    <ul className={styles.options}>
                        {routes.slice(0, quickRoutes).map((route) => (
                            <li key={route.id}>
                                <RouteOption route={route} onChoose={choose} />
                            </li>
                        ))}
                    </ul>
                </section>
            )}
            <Dialog
                open={open}
                onClose={() => {
                    setOpen(false);
                    setTerm("");
                }}
                wide
                title={t`Збережені маршрути`}
                description={
                    compact
                        ? t`Обраний маршрут замінить підписантів у документі. Попередній список можна буде повернути.`
                        : t`Підписанти та їхній порядок з'являться в документі. Там їх можна змінити.`
                }
            >
                {open && (
                    <div className={layout.stack}>
                        {count >= searchFrom && (
                            <div className={layout.row}>
                                <SearchInput value={term} placeholder={t`Назва маршруту або прізвище підписанта`} onSearch={setTerm} />
                            </div>
                        )}
                        {found.length === 0 && (
                            <p className={layout.muted} role="status">
                                {t`Маршрутів не знайдено`}
                            </p>
                        )}
                        {[
                            { title: t`Мої маршрути`, items: own },
                            { title: t`Спільні для організації`, items: shared },
                        ]
                            .filter(({ items }) => items.length > 0)
                            .map(({ title, items }) => (
                                <section key={title} className={layout.stackSm} aria-label={title}>
                                    {/* One group needs no name of its own. */}
                                    {own.length > 0 && shared.length > 0 && <h3 className={styles.quickTitle}>{title}</h3>}
                                    <ul className={[styles.options, styles.columns].join(" ")}>
                                        {items.map((route) => (
                                            <li key={route.id}>
                                                <RouteOption route={route} onChoose={choose} />
                                            </li>
                                        ))}
                                    </ul>
                                </section>
                            ))}
                        <DialogActions>
                            <ButtonLink to="/documents/routes" variant="ghost" icon={SlidersHorizontal}>
                                {t`Керувати маршрутами`}
                            </ButtonLink>
                        </DialogActions>
                    </div>
                )}
            </Dialog>
        </>
    );
}

/**
 * Props of {@link AppliedRoute}.
 */
export interface AppliedRouteProps {
    /** The route the form was filled from. */
    readonly route: SavedRouteDto;
    /** Whether the form differs from it now. */
    readonly changed: boolean;
    /** Whether to take the focus: the button that applied the route is gone. */
    readonly focus: boolean;
    /** Brings back what the form held before; absent once the person changed the form. */
    readonly onUndo?: (() => void) | undefined;
    /** Writes the form into the saved route; absent when the person may not change it. */
    readonly onUpdate?: (() => Promise<void>) | undefined;
}

/**
 * Which saved route the form was filled from, whether it still follows it, and who of it could not be added. What was
 * there before comes back with one press for as long as nothing else was changed.
 * @param props The props.
 * @returns The line.
 */
export function AppliedRoute({ route, changed, focus, onUndo, onUpdate }: AppliedRouteProps) {
    const { t } = useLingui();
    const line = useRef<HTMLDivElement>(null);
    const [busy, setBusy] = useState(false);
    const missing = missingOf(route);
    const nobodyKnown = t`обліковий запис недоступний`;
    const names = missing.map((signer) => signer.fullName ?? nobodyKnown).join(", ");

    useEffect(() => {
        if (!focus) {
            return;
        }

        // After the dialog the route was chosen in has closed: closing gives the focus back to its button.
        const frame = requestAnimationFrame(() => line.current?.focus());
        return () => cancelAnimationFrame(frame);
    }, [focus]);

    return (
        <>
            <div ref={line} className={styles.applied} role="group" aria-label={t`Обраний маршрут`} tabIndex={-1}>
                <Icon icon={BookmarkCheck} />
                <span className={styles.appliedText}>
                    <span className={layout.strong}>{route.name}</span>
                    <span className={[layout.textSm, layout.muted].join(" ")}>
                        {changed ? t`Змінено в цьому документі` : t`Збережений маршрут`}
                    </span>
                </span>
                <span className={styles.appliedActions}>
                    {onUndo && (
                        <Button variant="ghost" size="sm" icon={Undo2} onClick={onUndo}>
                            {t`Скасувати вибір`}
                        </Button>
                    )}
                    {changed && onUpdate && (
                        <Button
                            variant="ghost"
                            size="sm"
                            icon={RefreshCw}
                            busy={busy}
                            onClick={async () => {
                                setBusy(true);
                                await onUpdate();
                                setBusy(false);
                            }}
                        >
                            {t`Оновити маршрут`}
                        </Button>
                    )}
                </span>
            </div>
            {missing.length > 0 && (
                <Alert tone="outline" icon={TriangleAlert} title={t`Додано не всіх`}>
                    {t`Зараз не можуть підписувати документи: ${names}. За потреби додайте замість них інших людей.`}
                </Alert>
            )}
        </>
    );
}

/**
 * Props of {@link SaveRouteDialog}.
 */
export interface SaveRouteDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it closes. */
    readonly onClose: () => void;
    /** What is saved. */
    readonly draft: RouteDraft;
    /** The routes that exist: a name of one of them replaces it. */
    readonly routes: readonly SavedRouteDto[];
    /** Called with the saved route. */
    readonly onSaved: (id: string) => void;
}

/**
 * Asks the name of a route that is about to be saved and, of those who manage the organization's documents, who will see
 * it. The people and their order are already chosen in the form.
 * @param props The props.
 * @returns The dialog.
 */
export function SaveRouteDialog({ open, onClose, draft, routes, onSaved }: SaveRouteDialogProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);
    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={busy}
            title={t`Зберегти маршрут?`}
            description={t`Запам'ятаються підписанти, їхній порядок і формат підпису. Наступного разу оберете їх одним натисканням.`}
        >
            {open && <SaveRouteForm draft={draft} routes={routes} busy={busy} onBusy={setBusy} onClose={onClose} onSaved={onSaved} />}
        </Dialog>
    );
}

/**
 * The form inside {@link SaveRouteDialog}: it starts empty every time the dialog opens.
 * @param props The dialog's props and its busy state.
 * @returns The form.
 */
function SaveRouteForm({
    draft,
    routes,
    busy,
    onBusy,
    onClose,
    onSaved,
}: Omit<SaveRouteDialogProps, "open"> & { readonly busy: boolean; readonly onBusy: (busy: boolean) => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const canShare = hasPermission(useCurrentUser(), Permissions.documentsManage);
    const [name, setName] = useState("");
    const [shared, setShared] = useState(false);
    const [refused, setRefused] = useState<string | null>(null);
    const taken = routeNamed(routes, name, shared);

    /**
     * Saves the route: a new one, or the one that has this name already.
     * @param event The submission.
     */
    async function save(event: SubmitEvent<HTMLFormElement>): Promise<void> {
        event.preventDefault();
        if (!name.trim()) {
            setRefused(t`Вкажіть назву маршруту.`);
            return;
        }

        onBusy(true);
        try {
            const route = { ...draft, name: name.trim(), isShared: shared };
            const id = taken ? (await savedRoutesApi.update(taken.id, route), taken.id) : await savedRoutesApi.create(route);
            await refreshSavedRoutes(queryClient);
            toast(taken ? t`Маршрут оновлено` : t`Маршрут збережено`);
            onSaved(id);
            onClose();
        } catch (failure) {
            setRefused(describeError(failure, t`Не вдалося зберегти маршрут. Спробуйте ще раз.`));
        } finally {
            onBusy(false);
        }
    }

    return (
        <form className={layout.stack} noValidate onSubmit={(event) => void save(event)}>
            <div className={styles.preview}>
                <RouteLine signers={draft.signers} mode={draft.mode} />
            </div>
            <Field
                label={t`Назва маршруту`}
                required
                error={refused ?? undefined}
                hint={taken ? t`Маршрут із такою назвою вже є: його буде замінено.` : undefined}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        value={name}
                        maxLength={maxRouteNameLength}
                        placeholder={t`Наприклад: Кадрові накази`}
                        data-initial-focus
                        onChange={(event) => {
                            setName(event.target.value);
                            setRefused(null);
                        }}
                    />
                )}
            </Field>
            {canShare && (
                <Segmented
                    label={t`Хто бачить маршрут`}
                    value={shared ? "shared" : "own"}
                    onChange={(value) => setShared(value === "shared")}
                    options={[
                        { value: "own", label: t`Лише я`, hint: t`інші його не бачать` },
                        { value: "shared", label: t`Уся організація`, hint: t`усі, хто створює документи` },
                    ]}
                />
            )}
            <DialogActions>
                <Button variant="secondary" disabled={busy} onClick={onClose}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" busy={busy}>
                    {taken ? t`Замінити маршрут` : t`Зберегти маршрут`}
                </Button>
            </DialogActions>
        </form>
    );
}
