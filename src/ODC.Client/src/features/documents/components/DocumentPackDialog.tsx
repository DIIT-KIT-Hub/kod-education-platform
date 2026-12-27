import { Plural, useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { describeError } from "@/shared/api/problem";
import type {
    DocumentPackDto,
    DocumentPackInstallationDto,
    DocumentPackItemState,
    DocumentPackPreviewDto,
    DocumentPackRouteDto,
    DocumentPackTypeDto,
} from "@/shared/api/schema";
import { kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog } from "@/shared/ui/Dialog";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { documentPackQuery, installDocumentPack, refreshDocumentPacks } from "@/features/documents/api/documentPacksApi";
import { numberOf } from "@/features/documents/lib/documentTypes";
import styles from "./DocumentPackDialog.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * Props of {@link DocumentPackDialog}.
 */
export interface DocumentPackDialogProps {
    /** The pack. */
    readonly pack: DocumentPackDto;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * Whether an installation may create what is in this state.
 * @param state The state.
 * @returns The result.
 */
function canCreate(state: DocumentPackItemState): boolean {
    return state === "New" || state === "Removed";
}

/**
 * A pack before it is added — what it creates, what is there already, what is left out — and what was created after it.
 * @param props The props.
 * @returns The dialog.
 */
export function DocumentPackDialog({ pack, open, onClose }: DocumentPackDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const preview = useQuery({ ...documentPackQuery(pack.id), enabled: open });
    // Only what the person changed: everything else follows the state the server gives.
    const [changed, setChanged] = useState<ReadonlyMap<string, boolean>>(new Map());
    const [route, setRoute] = useState(true);
    const install = useMutation({
        mutationFn: (choice: { readonly codes: string[]; readonly includeRoute: boolean }) => installDocumentPack(pack.id, choice),
        onError: (failure) => toast(describeError(failure, t`Не вдалося додати набір. Спробуйте ще раз.`), { tone: "error" }),
        // A refusal means the types changed meanwhile, so the list is read again as well.
        onSettled: () => {
            void refreshDocumentPacks(queryClient);
        },
    });

    const data = preview.data;
    const chosen = data?.types.filter((type) => canCreate(type.state) && (changed.get(type.code) ?? type.state === "New")) ?? [];
    const includeRoute = route && data !== undefined && canCreate(data.route.state);
    const tooMany = data !== undefined && chosen.length > data.freeTypes;
    const nothing = chosen.length === 0 && !includeRoute;
    const done = install.data;

    return (
        <Dialog
            open={open}
            onClose={onClose}
            wide
            locked={install.isPending}
            title={pack.name}
            description={done ? undefined : t`Позначте, що додати. Наявні види документів не зміняться.`}
            actions={
                done ? (
                    <Button onClick={onClose}>{t`Готово`}</Button>
                ) : (
                    <>
                        <Button variant="ghost" disabled={install.isPending} onClick={onClose}>
                            {t`Скасувати`}
                        </Button>
                        <Button
                            icon={Plus}
                            busy={install.isPending}
                            disabled={!data || nothing || tooMany}
                            onClick={() => install.mutate({ codes: chosen.map((type) => type.code), includeRoute })}
                        >
                            {t`Додати позначене`}
                        </Button>
                    </>
                )
            }
        >
            {done && <PackResult result={done} />}
            {!done && preview.isPending && <SkeletonList rows={5} />}
            {!done && data && (
                <div className={layout.stack}>
                    {tooMany && <TooMany free={data.freeTypes} chosen={chosen.length} />}
                    <PackChoice
                        preview={data}
                        chosen={new Set(chosen.map((type) => type.code))}
                        includeRoute={includeRoute}
                        disabled={install.isPending}
                        onType={(code, checked) => setChanged(new Map(changed).set(code, checked))}
                        onRoute={setRoute}
                    />
                </div>
            )}
        </Dialog>
    );
}

/**
 * Tells that the choice does not fit the limit of types.
 * @param props How many types still fit and how many are chosen.
 * @returns The alert.
 */
function TooMany({ free, chosen }: { readonly free: number; readonly chosen: number }) {
    const { t } = useLingui();
    return (
        <Alert tone="danger" title={t`Забагато видів документів`}>
            {t`Можна додати ще ${free}, а позначено ${chosen}. Зніміть позначки із зайвих або видаліть непотрібні види.`}
        </Alert>
    );
}

/**
 * Props of {@link PackChoice}.
 */
interface PackChoiceProps {
    /** The plan of the pack. */
    readonly preview: DocumentPackPreviewDto;
    /** The codes of the chosen types. */
    readonly chosen: ReadonlySet<string>;
    /** Whether the route is chosen. */
    readonly includeRoute: boolean;
    /** Whether the choice may not be changed now. */
    readonly disabled: boolean;
    /** Called when a type is ticked or not. */
    readonly onType: (code: string, checked: boolean) => void;
    /** Called when the route is ticked or not. */
    readonly onRoute: (checked: boolean) => void;
}

/**
 * The list to choose from.
 * @param props The props.
 * @returns The list.
 */
function PackChoice({ preview, chosen, includeRoute, disabled, onType, onRoute }: PackChoiceProps) {
    const { t } = useLingui();
    const { route } = preview;
    return (
        <>
            <fieldset className={styles.group}>
                <legend className={layout.strong}>{t`Види документів`}</legend>
                {preview.types.map((type) => (
                    <Checkbox
                        key={type.code}
                        checked={chosen.has(type.code)}
                        disabled={disabled || !canCreate(type.state)}
                        onChange={(event) => onType(type.code, event.target.checked)}
                        hint={<TypeHint type={type} />}
                    >
                        {type.name}
                    </Checkbox>
                ))}
            </fieldset>
            <fieldset className={styles.group}>
                <legend className={layout.strong}>{t`Базовий маршрут`}</legend>
                <Checkbox
                    checked={includeRoute}
                    disabled={disabled || !canCreate(route.state)}
                    onChange={(event) => onRoute(event.target.checked)}
                    hint={<RouteHint route={route} />}
                >
                    {route.name}
                </Checkbox>
            </fieldset>
        </>
    );
}

/**
 * What a type is for, its number and fields, and why it is not created.
 * @param props The type.
 * @returns The hint.
 */
function TypeHint({ type }: { readonly type: DocumentPackTypeDto }) {
    const { t } = useLingui();
    const unit = t({ message: "ПІДРОЗДІЛ", context: "document-number" });
    const example = numberOf(type.numberTemplate, { code: type.code, unit, day: kyivDay(new Date()) });
    const fields = type.fields.join(", ");
    const note = useTypeNote(type.state);
    return (
        <span className={styles.hint}>
            {note && <strong>{note}</strong>}
            <span>{type.description}</span>
            <span>{t`Приклад номера: ${example}`}</span>
            {fields !== "" && <span>{t`Поля: ${fields}`}</span>}
        </span>
    );
}

/**
 * Tells what happens with a type that is not simply created.
 * @param state The state.
 * @returns The note; null for a type that is created as usual.
 */
function useTypeNote(state: DocumentPackItemState): string | null {
    const { t } = useLingui();
    switch (state) {
        case "Exists":
            return t`Уже є у Вашій організації`;
        case "NameTaken":
            return t`Не додається: вид із такою назвою вже є`;
        case "NumberTaken":
            return t`Не додається: інший вид має такі самі номери`;
        case "Removed":
            return t`Раніше видалено. Позначте, якщо він знову потрібен`;
        default:
            return null;
    }
}

/**
 * Whom the route goes to and why it is not created.
 * @param props The route.
 * @returns The hint.
 */
function RouteHint({ route }: { readonly route: DocumentPackRouteDto }) {
    const { t } = useLingui();
    const positions = route.positions.join(" → ");
    const note = useRouteNote(route.state);
    return (
        <span className={styles.hint}>
            {note && <strong>{note}</strong>}
            <span>{t`Посади: ${positions}`}</span>
            {canCreate(route.state) && <span>{t`Його матимуть за замовчуванням накази, які Ви зараз додаєте.`}</span>}
        </span>
    );
}

/**
 * Tells what happens with a route that is not simply created.
 * @param state The state.
 * @returns The note; null for a route that is created as usual.
 */
function useRouteNote(state: DocumentPackItemState): string | null {
    const { t } = useLingui();
    switch (state) {
        case "Exists":
            return t`Уже є у Вашій організації`;
        case "NameTaken":
            return t`Не додається: базовий маршрут із такою назвою вже є`;
        case "PositionsMissing":
            return t`Не додається: не вдалося визначити, хто обіймає ці посади. Маршрути налаштуйте під своїх людей`;
        case "NotAllowed":
            return t`Не додається: у Вас немає права вести базові маршрути`;
        case "LimitReached":
            return t`Не додається: досягнуто найбільшої кількості базових маршрутів`;
        case "Removed":
            return t`Раніше видалено. Зніміть позначку, якщо він не потрібен`;
        default:
            return null;
    }
}

/**
 * What an installation created and left out.
 * @param props The result.
 * @returns The summary.
 */
function PackResult({ result }: { readonly result: DocumentPackInstallationDto }) {
    const { t } = useLingui();
    const { routeName } = result;
    const skipped = result.skipped.join(", ");
    const count = result.types.length;
    return (
        <div className={layout.stack}>
            <Alert title={<Plural value={count} one="Додано # вид" few="Додано # види" many="Додано # видів" other="Додано # виду" />}>
                {t`Перевірте поля, нумерацію та маршрути: автори вже можуть обирати ці види.`}
            </Alert>
            {count > 0 && (
                <PagedItems items={result.types}>
                    {(shown) => (
                        <ul className={styles.created}>
                            {shown.map((type) => (
                                <li key={type.id}>
                                    <Link to={`/admin/document-types/${type.id}`} className={layout.link}>
                                        {type.name}
                                    </Link>
                                </li>
                            ))}
                        </ul>
                    )}
                </PagedItems>
            )}
            {routeName && <p>{t`Створено базовий маршрут «${routeName}».`}</p>}
            {skipped !== "" && <p>{t`Не додано, бо такі види вже з'явилися: ${skipped}.`}</p>}
        </div>
    );
}
