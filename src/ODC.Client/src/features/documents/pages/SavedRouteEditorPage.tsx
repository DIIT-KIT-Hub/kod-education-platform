import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Route, Save, Signature, TriangleAlert } from "lucide-react";
import { useRef, useState } from "react";
import { useNavigate, useParams, type NavigateOptions, type To } from "react-router";
import { ApiError, describeError } from "@/shared/api/problem";
import type { SavedRouteDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useViewParams, viewTarget } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import type { SignFormat, SignLevel, SignPackaging } from "@/shared/signing/client";
import { asLevel, effectivePackaging, routeFormats, signatureName } from "@/shared/signing/formats";
import { SignatureChoice } from "@/shared/signing/SignatureChoice";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Segmented } from "@/shared/ui/Segmented";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { authorUnitsQuery, refreshSavedRoutes, savedRoutesApi, savedRoutesQuery } from "@/features/documents/api/documentsApi";
import { documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { InternationalSignature } from "@/features/documents/components/InternationalSignature";
import { OwnRouteNote } from "@/features/documents/components/OwnRouteNote";
import { RouteField } from "@/features/documents/components/RouteField";
import { RouteScope } from "@/features/documents/components/RouteScope";
import { StageConditionsField } from "@/features/documents/components/StageConditionsField";
import { asksSomebody, conditionsOf, conditionStage, hasConditions, hasSigner, type RouteStages } from "@/features/documents/lib/route";
import { maxRouteNameLength, missingOf, routeNamed, stagesOf } from "@/features/documents/lib/savedRoutes";
import { conditionFields, conditionsAreRight } from "@/features/documents/lib/stageConditions";

/** The choice of a route for documents of any type. */
const anyType = "any";

/**
 * The tab of the list a route stands on.
 * @param shared Whether it is a base route of the organization.
 * @returns The address.
 */
function listOf(shared: boolean): string {
    return `/documents/routes?scope=${shared ? "base" : "own"}`;
}

/**
 * Where a saved route leads: its tab of the list, in place of the form.
 * @param shared Whether it is a base route of the organization.
 * @returns The arguments of the navigation.
 */
function arrivalAt(shared: boolean): [To, NavigateOptions] {
    const { to, state } = viewTarget(listOf(shared));
    return [to, { state, replace: true }];
}

/**
 * Creates a saved route (from nothing or as a copy of another one) or changes one.
 * @returns The page.
 */
export function SavedRouteEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const [params] = useViewParams();
    const routes = useQuery(savedRoutesQuery);
    const copyOf = id === undefined ? params.get("copy") : null;

    if (routes.isPending && (id !== undefined || copyOf)) {
        return <SkeletonPage variant="form" />;
    }

    const source = routes.data?.find((route) => route.id === (id ?? copyOf)) ?? null;
    if (id !== undefined && !source?.canEdit) {
        return (
            <>
                <PageHeader
                    title={t`Редагування маршруту`}
                    breadcrumbs={[
                        { text: t`Документи`, to: "/documents" },
                        { text: t`Збережені маршрути`, to: "/documents/routes" },
                        { text: t`Редагування` },
                    ]}
                />
                {routes.data && (
                    <Card>
                        <EmptyState
                            icon={Route}
                            title={t`Маршрут не можна змінити`}
                            text={t`Його видалено, або це базовий маршрут організації, який змінюють лише ті, хто має на це дозвіл. Ви можете створити його копію для себе.`}
                        >
                            <ButtonLink to="/documents/routes" variant="secondary" icon={ArrowLeft}>
                                {t`До маршрутів`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <EditedRecord
            key={id ?? copyOf ?? "new"}
            latest={source}
            reload={() => readAgain(routes.refetch, (all) => all.find((route) => route.id === source?.id))}
        >
            {(route) => (
                <RouteForm source={route} copy={id === undefined} base={params.get("scope") === "base"} routes={routes.data ?? []} />
            )}
        </EditedRecord>
    );
}

/**
 * Props of {@link RouteForm}.
 */
interface RouteFormProps {
    /** The route the form starts from, or null for an empty form. */
    readonly source: SavedRouteDto | null;
    /** Whether a new route is made of it; false changes it. */
    readonly copy: boolean;
    /** Whether a new route starts as a base one of the organization. */
    readonly base: boolean;
    /** The saved routes: names are unique among them. */
    readonly routes: readonly SavedRouteDto[];
}

/**
 * The form of a saved route.
 * @param props The props.
 * @returns The form.
 */
function RouteForm({ source, copy, base, routes }: RouteFormProps) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const canShare = hasPermission(useCurrentUser(), Permissions.documentsRoutes);
    const existing = copy ? null : source;
    const saved = useRef(false);
    const nameInput = useRef<HTMLInputElement>(null);
    const stagesCard = useRef<HTMLElement>(null);
    const [changed, setChanged] = useState(false);
    const [busy, setBusy] = useState(false);
    const [name, setName] = useState(() => (existing ? existing.name : source ? copyName(source.name, t`копія`, routes) : ""));
    const [nameError, setNameError] = useState<string | null>(null);
    const [shared, setShared] = useState(existing?.isShared ?? (base && canShare));
    const [stages, setStages] = useState<RouteStages>(() => (source ? stagesOf(source) : []));
    // Nothing chosen: a PDF is signed as a PDF, anything else gets CAdES, as in a document without a saved route.
    const [fixed, setFixed] = useState(Boolean(source?.signature));
    const [format, setFormat] = useState<SignFormat>(source?.signature?.format ?? "AsicE");
    const [packaging, setPackaging] = useState<SignPackaging>(source?.signature?.packaging ?? "Enveloped");
    const [chosenLevel, setLevel] = useState<string | null>(source?.signature?.level ?? null);
    // For recipients in the EU the route always names its format, one of those they can read.
    const [international, setInternational] = useState(source?.signature?.international ?? false);
    const level: SignLevel = asLevel(format, chosenLevel, international);
    // A route nobody signs has no format to keep.
    const signed = stages.length === 0 || hasSigner(stages);
    const signature = fixed && signed ? { format, packaging: effectivePackaging(format, packaging), level, international } : null;
    const missing = source ? missingOf(source) : [];
    // Only a base route has stages with conditions, so only it needs what they are made of.
    const types = useQuery({ ...documentTypesQuery, enabled: shared });
    const units = useQuery({ ...authorUnitsQuery, enabled: shared });
    const [forTypeId, setForTypeId] = useState(source?.forTypeId ?? null);
    const forType = types.data?.find((type) => type.id === forTypeId);
    const choices = { fields: conditionFields(forType), units: units.data ?? [], types: types.data ?? [] };
    // What is wrong with the conditions shows once the person tried to save.
    const [checked, setChecked] = useState(false);
    const typeOptions = [
        { value: anyType, label: t`Для будь-якого виду` },
        ...choices.types.filter((type) => type.isActive || type.id === forTypeId).map((type) => ({ value: type.id, label: type.name })),
    ];
    useUnsavedChanges(() => changed && !saved.current);

    /**
     * Wraps a setter so the form counts as changed.
     * @param set The setter.
     * @returns The setter that also marks the change.
     */
    function marking<T>(set: (value: T) => void): (value: T) => void {
        return (value) => {
            set(value);
            setChanged(true);
        };
    }

    /**
     * Turns the choice «Для отримувачів у ЄС» on or off. Turned on, it names a format: PAdES unless a suitable one is chosen.
     * @param next Whether the documents go to recipients in the EU.
     */
    function changeInternational(next: boolean): void {
        marking(setInternational)(next);
        if (next && !(fixed && routeFormats(true, null, true).includes(format))) {
            setFixed(true);
            setFormat("PAdES");
        }
    }

    /**
     * Says what is wrong with the name and leads to it.
     * @param message The message.
     */
    function refuseName(message: string): void {
        setNameError(message);
        nameInput.current?.focus();
    }

    /**
     * Saves the route and returns to the list.
     */
    async function save(): Promise<void> {
        const wanted = name.trim();
        if (!wanted) {
            refuseName(t`Вкажіть назву маршруту.`);
            return;
        }

        const same = routeNamed(routes, wanted, shared);
        if (same && same.id !== existing?.id) {
            refuseName(t`Маршрут із такою назвою вже є. Вкажіть іншу назву.`);
            return;
        }

        if (shared && types.data && !conditionsAreRight(stages, choices.fields)) {
            setChecked(true);
            requestAnimationFrame(() => stagesCard.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
            return;
        }

        setBusy(true);
        try {
            const form = { name: wanted, isShared: shared, stages, signature, forTypeId };
            await (existing ? savedRoutesApi.update(existing.id, form, existing.revision) : savedRoutesApi.create(form));
            saved.current = true;
            await refreshSavedRoutes(queryClient);
            toast(existing ? t`Маршрут оновлено` : t`Маршрут збережено`);
            // The tab the route stands on now.
            await navigate(...arrivalAt(shared));
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            const message = describeError(failure, t`Не вдалося зберегти маршрут. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "saved_route_name_taken") {
                refuseName(message);
            } else {
                toast(message, { tone: "error" });
            }
        } finally {
            setBusy(false);
        }
    }

    // Back to the tab this form was opened from.
    const list = listOf(source?.isShared ?? (base && canShare));
    const nobodyKnown = t`обліковий запис недоступний`;
    const missingNames = missing.map((person) => person.fullName ?? nobodyKnown).join(", ");

    return (
        <>
            <PageHeader
                title={existing ? t`Редагування маршруту` : shared ? t`Новий базовий маршрут` : t`Новий маршрут`}
                subtitle={
                    existing
                        ? t`Зміни стосуватимуться лише нових документів: у вже створених маршрут лишиться таким, як є.`
                        : shared
                          ? t`Його побачать у новому документі всі, хто створює документи в організації.`
                          : t`Складіть маршрут один раз, а потім обирайте його одним натисканням.`
                }
                breadcrumbs={[
                    { text: t`Документи`, to: "/documents" },
                    { text: t`Збережені маршрути`, to: list },
                    { text: existing ? t`«${insideQuotes(existing.name)}»` : shared ? t`Новий базовий маршрут` : t`Новий маршрут` },
                ]}
            />
            <StaleRecord title={t`Маршрут змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => event.preventDefault()}>
                <div className={layout.stackLg}>
                    <Card ref={stagesCard} title={t`Етапи та учасники`}>
                        {missing.length > 0 && (
                            <Alert tone="outline" icon={TriangleAlert} title={t`Додано не всіх`}>
                                {t`Зараз не можуть взяти участь у маршруті: ${missingNames}. Після збереження їх не буде в маршруті.`}
                            </Alert>
                        )}
                        <RouteField
                            stages={stages}
                            onChange={marking(setStages)}
                            conditionOf={
                                shared
                                    ? (stage, index) => (
                                          <StageConditionsField
                                              number={index + 1}
                                              conditions={conditionsOf(stage)}
                                              choices={choices}
                                              checked={checked}
                                              onChange={(conditions) => marking(setStages)(conditionStage(stages, index, conditions))}
                                          />
                                      )
                                    : undefined
                            }
                        />
                    </Card>
                    {signed && (
                        <Disclosure
                            icon={Signature}
                            title={t`Формат підпису для всіх підписантів`}
                            hint={fixed ? signatureName(format, level) + (international ? ` · ${t`для ЄС`}` : "") : t`за типом файлу`}
                        >
                            <div className={layout.stack}>
                                <InternationalSignature checked={international} onChange={changeInternational} />
                                {!international && (
                                    <Segmented
                                        label={t`Формат підпису для всіх підписантів`}
                                        value={fixed ? "fixed" : "auto"}
                                        onChange={(value) => marking(setFixed)(value === "fixed")}
                                        options={[
                                            { value: "auto", label: t`За типом файлу`, hint: t`PAdES для PDF, CAdES для решти` },
                                            { value: "fixed", label: t`Обрати формат`, hint: t`той самий для кожного документа` },
                                        ]}
                                    />
                                )}
                                {fixed && (
                                    <SignatureChoice
                                        international={international}
                                        offered={routeFormats(true, null, international)}
                                        format={format}
                                        packaging={effectivePackaging(format, packaging)}
                                        level={level}
                                        recommend={false}
                                        onFormatChange={marking(setFormat)}
                                        onPackagingChange={marking(setPackaging)}
                                        onLevelChange={marking<SignLevel>(setLevel)}
                                    />
                                )}
                                {fixed && format === "PAdES" && (
                                    <p className={[layout.textSm, layout.muted].join(" ")}>
                                        {international
                                            ? t`PAdES підходить лише для PDF. Документ іншого типу підписуватимуть у форматі ASiC-E.`
                                            : t`PAdES підходить лише для PDF. Документ іншого типу підписуватимуть у форматі CAdES.`}
                                    </p>
                                )}
                            </div>
                        </Disclosure>
                    )}
                </div>

                <div className={layout.stackLg}>
                    <Card>
                        <Field label={t`Назва маршруту`} required error={nameError ?? undefined}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    ref={nameInput}
                                    value={name}
                                    maxLength={maxRouteNameLength}
                                    placeholder={t`Кадрові накази`}
                                    onChange={(event) => {
                                        marking(setName)(event.target.value);
                                        setNameError(null);
                                    }}
                                />
                            )}
                        </Field>
                        {canShare && (
                            <RouteScope
                                shared={shared}
                                onChange={(next) => {
                                    marking(setShared)(next);
                                    setNameError(null);
                                }}
                            />
                        )}
                        {!shared && hasConditions(stages) && <OwnRouteNote />}
                        {shared && (
                            <Field
                                label={t`Вид документів маршруту`}
                                hint={t`Умови етапів можуть залежати від власних полів цього виду. Для договорів — ще й від суми в гривнях.`}
                            >
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        value={forTypeId ?? anyType}
                                        onChange={(value) => marking(setForTypeId)(value === anyType ? null : value)}
                                        options={typeOptions}
                                    />
                                )}
                            </Field>
                        )}
                        <Button block icon={Save} busy={busy} disabled={!asksSomebody(stages)} onClick={() => void save()}>
                            {t`Зберегти маршрут`}
                        </Button>
                        {!asksSomebody(stages) && (
                            <p
                                className={[layout.textSm, layout.muted].join(" ")}
                            >{t`Додайте хоча б одного учасника, який підписує, погоджує або ознайомлюється.`}</p>
                        )}
                        <ButtonLink to={list} variant="ghost" block icon={ArrowLeft}>
                            {t`Скасувати`}
                        </ButtonLink>
                    </Card>
                </div>
            </form>
        </>
    );
}

/**
 * A free name for the copy of a route: «Накази (копія)», then «Накази (копія 2)» and so on, within the longest name.
 * @param name The name of the route.
 * @param word The word for a copy in the interface language.
 * @param routes The saved routes; a copy starts as the person's own one.
 * @returns The name.
 */
function copyName(name: string, word: string, routes: readonly SavedRouteDto[]): string {
    for (let number = 1; ; number++) {
        const ending = number === 1 ? ` (${word})` : ` (${word} ${number})`;
        const wanted = name.slice(0, maxRouteNameLength - ending.length).trimEnd() + ending;
        if (!routeNamed(routes, wanted, false)) {
            return wanted;
        }
    }
}
