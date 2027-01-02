import { zodResolver } from "@hookform/resolvers/zod";
import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
    ArrowLeft,
    BadgeCheck,
    BookmarkPlus,
    FileCog,
    FileSearch,
    FileText,
    FileUp,
    FileX,
    Info,
    Save,
    Send,
    Signature,
    TriangleAlert,
} from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useLocation, useNavigate, useNavigationType, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type {
    AnnexRevisionDto,
    ContractTermsRequestDto,
    CounterpartyRefDto,
    DocumentEditModelDto,
    DocumentTypeOptionDto,
    SavedRouteDto,
    SignatureProfileDto,
    UnitOptionDto,
} from "@/shared/api/schema";
import { contractQuery, contractsApi } from "@/shared/contracts/contractsApi";
import { ContractTermsFields } from "@/shared/contracts/ContractTermsFields";
import {
    contractFormOf,
    contractLimits,
    contractProblems,
    contractRequest,
    parseAmount,
    type ContractForm,
} from "@/shared/contracts/contractTerms";
import { numberLabel } from "@/shared/i18n/display";
import { formatFileSize } from "@/shared/i18n/format";
import { finallyDo } from "@/shared/lib/finallyDo";
import { insideQuotes } from "@/shared/lib/quotes";
import { revealTop, useReveal } from "@/shared/lib/reveal";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useViewParams } from "@/shared/lib/viewParams";
import type { SignFormat, SignLevel, SignPackaging } from "@/shared/signing/client";
import {
    asLevel,
    breaksChain,
    defaultRouteFormat,
    effectivePackaging,
    isXmlFile,
    packagingProblem,
    routeFormats,
    signatureName,
} from "@/shared/signing/formats";
import { isCumulative } from "@/shared/signing/previousVersion";
import { SignatureChoice } from "@/shared/signing/SignatureChoice";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { profileQuery } from "@/shared/session/profile";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Progress } from "@/shared/ui/Progress";
import { Select } from "@/shared/ui/Select";
import { SkeletonList, SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import {
    authorUnitsQuery,
    documentEditQuery,
    documentsApi,
    firstRevision,
    refreshDocuments,
    refreshSavedRoutes,
    savedRoutesApi,
    savedRoutesQuery,
} from "@/features/documents/api/documentsApi";
import { annexesApi, annexesQuery } from "@/features/documents/api/annexesApi";
import { documentTemplatesQuery } from "@/features/documents/api/documentTemplatesApi";
import { documentLinksApi, documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { AnnexesEditor } from "@/features/documents/components/AnnexesEditor";
import { CaptureProposal } from "@/features/documents/components/CaptureProposal";
import { CaptureStatus } from "@/features/documents/components/CaptureStatus";
import { ComposedFile } from "@/features/documents/components/ComposedFile";
import { DocumentSourceField } from "@/features/documents/components/DocumentSourceField";
import { DocumentTypeFields } from "@/features/documents/components/DocumentTypeFields";
import { InternationalSignature } from "@/features/documents/components/InternationalSignature";
import { ProtocolNotice } from "@/features/documents/components/ProtocolNotice";
import { RouteField } from "@/features/documents/components/RouteField";
import { AppliedRoute, SavedRouteChoice, SaveRouteDialog } from "@/features/documents/components/SavedRoutes";
import { CounterpartiesField } from "@/features/documents/components/CounterpartiesField";
import { CounterpartyProposal } from "@/features/documents/components/CounterpartyProposal";
import { StageConditionState } from "@/features/documents/components/StageConditionState";
import { StagedAnnexes } from "@/features/documents/components/StagedAnnexes";
import { StaleChange } from "@/shared/ui/StaleChange";
import { TagsField } from "@/features/documents/components/TagsField";
import { TemplateFieldsPanel } from "@/features/documents/components/TemplateFieldsPanel";
import { TypeFieldProposal } from "@/features/documents/components/TypeFieldProposal";
import { TypeProposal } from "@/features/documents/components/TypeProposal";
import { useCapture } from "@/features/documents/hooks/useCapture";
import type { DeferredTextHandle } from "@/features/documents/hooks/useDeferredText";
import { useProtocolStart, type ProtocolStart } from "@/features/documents/hooks/useProtocolStart";
import type { StagedAnnex } from "@/features/documents/lib/annexes";
import { amountText, valuesOf, within } from "@/features/documents/lib/capture";
import { fieldsAreRight, fieldsToSend, type FieldValues } from "@/features/documents/lib/documentFields";
import { accept, fileProblem } from "@/features/documents/lib/documentFiles";
import {
    sameSource,
    sourceOf,
    sourceToSend,
    templateOptions,
    typeOfTemplate,
    withType,
    withUntold,
    type DocumentSource,
} from "@/features/documents/lib/documentSource";
import { memoTypeId } from "@/features/documents/lib/documentTypes";
import {
    asksSomebody,
    conditionsOf,
    conditionStage,
    hasConditions,
    hasEuropeanInvitee,
    hasSigner,
    membersOf,
    placeOf,
    sameStages,
    stagesOfDocument,
    usesKey,
    withoutInvited,
    type RouteStages,
} from "@/features/documents/lib/route";
import { followsRoute, signatureToSave, stagesOf } from "@/features/documents/lib/savedRoutes";
import { isStaleChange } from "@/shared/lib/staleChange";
import { describeConditions, outlookOf, skippedOf, unitPathOf, type DocumentFacts } from "@/features/documents/lib/stageConditions";
import { hasUnfilledPlaces, starterTextFor } from "@/features/documents/lib/starterTexts";
import { splitFields } from "@/features/documents/lib/templateFields";
import styles from "./documents.module.css";

/**
 * What the history keeps when the editor opens again after it saved a document whose file the cabinet makes.
 */
interface ComposedState {
    /** Tells this opening from the one before, so the form starts anew from the saved document. */
    readonly composition: string;
    /** Whether the file was made, so it is shown to read. */
    readonly made: boolean;
}

/**
 * Reads what the history keeps after a composition.
 * @param state The state of the history entry.
 * @returns The state, or null when the page was opened in another way.
 */
function composedState(state: unknown): ComposedState | null {
    return typeof state === "object" && state !== null && "composition" in state && typeof state.composition === "string" && "made" in state
        ? { composition: state.composition, made: state.made === true }
        : null;
}

/**
 * Adds the annexes of a new document in their order. A function of its own: the React Compiler gives up on a whole
 * component that holds a loop inside `try`.
 * @param documentId The document.
 * @param annexes The annexes the form holds.
 * @param onAdded Told after each annex that was added.
 * @returns The annexes with their revisions, in their order.
 */
async function addAnnexes(documentId: string, annexes: readonly StagedAnnex[], onAdded?: () => void): Promise<AnnexRevisionDto[]> {
    const added: AnnexRevisionDto[] = [];
    for (const annex of annexes) {
        added.push({ id: await annexesApi.add(documentId, annex.title.trim(), annex.file), revision: firstRevision });
        onAdded?.();
    }

    return added;
}

/**
 * Creates a document or changes a draft / rejected one: file, details and the route.
 * @returns The page.
 */
export function DocumentEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const [params] = useViewParams();
    const composed = composedState(useLocation().state);
    // After a reload or a step back the file is not opened by itself again.
    const arrived = useNavigationType() !== "POP";
    // A new document may start from a saved route (the page of the routes leads here).
    const startRouteId = id === undefined ? params.get("route") : null;
    // Or from a contract, as a protocol of its disagreements (the card of the contract leads here).
    const protocol = useProtocolStart(params, id === undefined);
    const units = useQuery(authorUnitsQuery);
    const routes = useQuery(savedRoutesQuery);
    const types = useQuery(documentTypesQuery);
    // A new document starts in the unit of the author's main position.
    const profile = useQuery({ ...profileQuery, enabled: id === undefined });
    // A document that cannot be changed (missing, not the user's) is the page's own state; other failures are a toast.
    const existing = useQuery({ ...documentEditQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });

    // A new document may start with the default route of its type, so it waits for the routes too.
    const waits = id === undefined ? profile.isPending || routes.isPending || protocol.isPending : existing.isPending;
    if (units.isPending || types.isPending || waits) {
        return <SkeletonPage variant="form" />;
    }

    // Read again after a save or a notification, a document already sent is refused: the open form stays all the same.
    if (id !== undefined && existing.isLoadingError) {
        return (
            <>
                <PageHeader
                    title={t`Редагування документа`}
                    breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Редагування` }]}
                />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState
                            icon={FileX}
                            title={t`Документ не можна змінити`}
                            text={describeError(existing.error, t`Документ не існує, або у Вас немає до нього доступу.`)}
                        >
                            <ButtonLink to={`/documents/${id}`} variant="secondary" icon={ArrowLeft}>
                                {t`До документа`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <DocumentForm
            key={`${id ?? "new"} ${composed?.composition ?? ""}`}
            existing={existing.data ?? null}
            showComposed={arrived && composed?.made === true}
            units={units.data ?? []}
            mainUnitId={profile.data?.positions.find((position) => position.isPrimary)?.unitId ?? null}
            types={types.data ?? []}
            savedRoutes={routes.data ?? []}
            startRouteId={startRouteId}
            protocol={protocol.start}
        />
    );
}

/**
 * What the person asked for: to keep a draft, to send the document, or to make its file and read it.
 */
type SaveIntent = "draft" | "submit" | "compose";

/**
 * What the form held before a saved route was chosen.
 */
interface RouteBefore {
    /** The stages of the route. */
    readonly stages: RouteStages;
    /** The chosen format of the signature, or null for the one of the file's type. */
    readonly format: SignFormat | null;
    /** The chosen packaging. */
    readonly packaging: SignPackaging;
    /** The chosen level. */
    readonly level: string | null;
    /** Whether the document goes to recipients in the EU. */
    readonly international: boolean;
    /** The saved route chosen earlier, if any. */
    readonly routeId: string | null;
}

/**
 * The saved route the form was filled from.
 */
interface Applied {
    /** The route. */
    readonly routeId: string;
    /** What comes back on an undo; null once the form was changed by hand. */
    readonly before: RouteBefore | null;
    /** Counts the choices made in the form, so each one is announced; 0 for the route the form started with. */
    readonly turn: number;
}

/**
 * Props of {@link DocumentForm}.
 */
interface DocumentFormProps {
    /** The document being changed, or null for a new one. */
    readonly existing: DocumentEditModelDto | null;
    /** Whether the cabinet made the file just now, so it opens to read. */
    readonly showComposed: boolean;
    /** The units the user may register documents in. */
    readonly units: readonly UnitOptionDto[];
    /** The unit of the author's main position: the first choice of a new document. */
    readonly mainUnitId: string | null;
    /** The types of documents of the organization. */
    readonly types: readonly DocumentTypeOptionDto[];
    /** The saved routes the user may use. */
    readonly savedRoutes: readonly SavedRouteDto[];
    /** The saved route a new document starts from, or null. */
    readonly startRouteId: string | null;
    /** The contract a new document is a protocol to, with what it brings, or null. */
    readonly protocol: ProtocolStart | null;
}

/**
 * The editor form.
 * @param props The props.
 * @returns The form.
 */
function DocumentForm({ existing, showComposed, units, mainUnitId, types, savedRoutes, startRouteId, protocol }: DocumentFormProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [chosenFile, setFile] = useState<File | null>(null);
    const [startSource] = useState(() => sourceOf(existing));
    const [source, setSource] = useState(startSource);
    // The text is told to the form when the typing rests; a save and the question before leaving read the rest themselves.
    const text = useRef<DeferredTextHandle>(null);
    // The revision a save names: the one the form was opened with, and the next one after each save of its own. A document
    // read again meanwhile never moves it, so nothing changed elsewhere is overwritten unseen.
    const revision = useRef(existing?.revision ?? 0);
    // Counts the refusals of a change made from an earlier revision, so each one brings the explanation into view.
    const [stale, setStale] = useState(0);
    const staleNotice = useReveal(stale);
    // The cabinet makes the file from a template or a text; one chosen before that counts no more.
    const composing = source.kind !== "file";
    const file = composing ? null : chosenFile;
    // What the file says. It reaches the form only by the buttons under the fields, never by itself.
    const reading = useCapture();
    // The annexes of a new document wait in the form; those of a saved one are changed on the server at once.
    const [staged, setStaged] = useState<readonly StagedAnnex[]>([]);
    const [annexesBusy, setAnnexesBusy] = useState(false);
    const fileCard = useRef<HTMLElement>(null);
    const routeCard = useRef<HTMLElement>(null);
    // What the form starts with: a document, a saved route or nothing. Leaving it untouched loses nothing.
    const [start] = useState(() => {
        const active = types.filter((type) => type.isActive);
        const type = active.find(({ id }) => id === memoTypeId) ?? active[0];
        // The parties of the contract come before the default route of a type.
        const hasRoute = existing !== null || (protocol !== null && protocol.stages.length > 0);
        const route = hasRoute ? undefined : savedRoutes.find((item) => item.id === (startRouteId ?? type?.defaultRouteId));
        const signature = existing?.signature ?? route?.signature;
        return {
            routeId: route?.id ?? null,
            stages: existing ? stagesOfDocument(existing.stages) : route ? stagesOf(route) : (protocol?.stages ?? []),
            format: signature?.format ?? null,
            packaging: signature?.packaging ?? "Enveloped",
            level: signature?.level ?? null,
            international: signature?.international ?? false,
            typeId: existing?.type.id ?? type?.id ?? "",
            fields: Object.fromEntries((existing?.fields ?? []).map(({ key, value }) => [key, value])),
            tags: existing?.tags ?? [],
            counterparties: existing?.counterparties ?? protocol?.counterparties ?? [],
        };
    });
    const [fieldValues, setFieldValues] = useState<FieldValues>(start.fields);
    const [tags, setTags] = useState<readonly string[]>(start.tags);
    const [counterparties, setCounterparties] = useState<readonly CounterpartyRefDto[]>(start.counterparties);
    // What is wrong with the type's own fields shows once the person tried to save.
    const [checked, setChecked] = useState(false);
    const detailsCard = useRef<HTMLElement>(null);
    const contractCard = useRef<HTMLElement>(null);
    // The terms of a contract as typed; null while they are as the server has them (or not begun at all).
    const [contractForm, setContractForm] = useState<ContractForm | null>(null);
    const [stages, setStages] = useState<RouteStages>(start.stages);
    const [applied, setApplied] = useState<Applied | null>(start.routeId ? { routeId: start.routeId, before: null, turn: 0 } : null);
    const [savingRoute, setSavingRoute] = useState(false);
    const [submitting, setSubmitting] = useState<SaveIntent | null>(null);
    // The form is on the server: leaving it loses nothing.
    const saved = useRef(false);
    // The signature of the route: a PDF is signed as a PDF (PAdES) unless the author chooses otherwise.
    const [chosenFormat, setFormat] = useState<SignFormat | null>(start.format);
    const [packaging, setPackaging] = useState<SignPackaging>(start.packaging);
    // The level as chosen (or stored); it is read against the format below, so one that does not fit takes the format's default.
    const [chosenLevel, setLevel] = useState<string | null>(start.level);
    // For recipients in the EU: it narrows the formats and the levels below.
    const [international, setInternational] = useState(start.international);

    // A unit the author no longer belongs to stays available for the document that already has it.
    const unitOptions = existing && !units.some((unit) => unit.id === existing.unit.id) ? [existing.unit, ...units] : units;

    const schema = z.object({
        title: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву документа.`)
            .max(300, t`Назва не може бути довшою за 300 символів.`),
        description: z.string().max(4000, t`Опис не може бути довшим за 4000 символів.`),
        typeId: z.string().min(1, t`Оберіть вид документа.`),
        unitId: z.string().min(1, t`Оберіть підрозділ.`),
    });

    const { register, control, handleSubmit, formState, getValues, setValue } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            title: existing?.title ?? protocol?.title ?? "",
            description: existing?.description ?? "",
            typeId: start.typeId,
            unitId:
                existing?.unit.id ?? units.find((unit) => unit.id === mainUnitId)?.id ?? (units.length === 1 ? (units[0]?.id ?? "") : ""),
        },
    });

    const typeId = useWatch({ control, name: "typeId" });
    const unitId = useWatch({ control, name: "unitId" });
    const type = types.find((item) => item.id === typeId);
    const typeFields = type?.fields ?? [];
    const hasContract = existing !== null && types.some((item) => item.id === existing.type.id && item.isContract);
    const contract = useQuery({ ...contractQuery(existing?.id ?? ""), enabled: hasContract });
    const savedTerms = contractFormOf(contract.data?.terms);
    // The terms are for a document whose type is a contract. Without the saved ones there is nothing to change safely.
    const offersContract = type?.isContract === true && (!hasContract || contract.isPending || contract.data?.canEdit === true);
    const typedTerms = offersContract ? contractForm : null;
    const shownTerms = typedTerms ?? savedTerms;
    // A contract without an amount has the hryvnia only because the list begins with it: nobody chose it.
    const foundCurrency = valuesOf(reading.capture, "Currency")[0]?.value;
    const currencyIsOpen = savedTerms.amount === "" && shownTerms.currency === savedTerms.currency && foundCurrency !== shownTerms.currency;
    // What the conditions of the stages ask of; the server asks the same when the document is sent.
    const facts: DocumentFacts = {
        typeId,
        fields: typeFields,
        values: fieldValues,
        unit: unitPathOf(unitOptions, unitId),
        amount: type?.isContract && shownTerms.currency.trim().toUpperCase() === "UAH" ? (parseAmount(shownTerms.amount) ?? null) : null,
    };
    const everyTemplate = useQuery(documentTemplatesQuery());
    // A document keeps a type that is offered no more, whose templates are not among those of the active types.
    const keepsRetiredType = existing !== null && !types.some((item) => item.id === existing.type.id && item.isActive);
    const retiredTemplates = useQuery({ ...documentTemplatesQuery(existing?.type.id), enabled: keepsRetiredType });
    const templates = [...(keepsRetiredType ? (retiredTemplates.data ?? []) : []), ...(everyTemplate.data ?? [])];
    const offeredTemplates = templateOptions(templates, existing, t`Обраний шаблон`);
    const template = source.kind === "template" ? (templates.find((item) => item.id === source.templateId) ?? null) : null;
    // The fields a template holds are filled in right under it, the other ones stay among the details.
    const { held: templateFields, rest: detailFields } = splitFields(typeFields, template);
    const starterHtml = starterTextFor(typeId);
    // An inactive type is offered only to the document that has it.
    const typeOptions = types
        .filter((item) => item.isActive || item.id === existing?.type.id)
        .map((item) => ({ value: item.id, label: item.name }));
    if (existing && !typeOptions.some((option) => option.value === existing.type.id)) {
        typeOptions.unshift({ value: existing.type.id, label: existing.type.name });
    }

    const people = membersOf(stages);
    // A route nobody signs has no signature to set up, and nothing about it is called signing.
    const signed = stages.length === 0 || hasSigner(stages);
    const canSubmit = asksSomebody(stages);

    // A file that is still to be made is taken for a PDF; the server moves the signature when it turns out to be a .docx.
    const pdf = file ? /\.pdf$/i.test(file.name) : (existing?.file.isPdf ?? composing);
    // XAdES puts the signature inside the document (enveloped) only for an XML file: another one is refused, not
    // silently signed detached.
    const xml = file ? isXmlFile(file.name, file.type) : existing ? isXmlFile(existing.file.fileName, existing.file.contentType) : false;
    // A route an earlier version set to XAdES or ASiC-S keeps that format on offer.
    const offered = routeFormats(pdf, existing?.signature.format, international);
    const format: SignFormat = chosenFormat && offered.includes(chosenFormat) ? chosenFormat : defaultRouteFormat(pdf, international);
    const level: SignLevel = asLevel(format, chosenLevel, international);
    const signature: SignatureProfileDto = { format, packaging: effectivePackaging(format, packaging), level, international };
    const packagingIssue = packagingProblem(format, signature.packaging, file || existing ? 1 : 0, xml);
    // A route deleted meanwhile leaves the form as it is, on its own.
    const appliedRoute = savedRoutes.find((route) => route.id === applied?.routeId) ?? null;
    // A saved route keeps nobody without an account, so neither the comparison nor the saving counts them.
    const lasting = withoutInvited(stages);
    const followed = appliedRoute !== null && followsRoute(appliedRoute, lasting, signature, pdf);
    const canKeepRoute = asksSomebody(lasting);
    // Another format, packaging or (ASiC) signature inside cannot continue the signatures already made: the whole
    // chain is annulled, and so it is when the document begins to go to the EU. Another level of the same kind keeps them.
    const reformatted =
        existing !== null &&
        existing.signedBy.length > 0 &&
        breaksChain(existing.signature, { format, packaging: signature.packaging, level, international });
    const beginsAbroad = international && !existing?.signature.international;

    const signedBy = new Set(existing?.signedBy ?? []);
    const signerIds = people.filter((member) => usesKey(member.role)).map(placeOf);
    // A person who signed and now has another role is no signer of the route any more either.
    const offRoute = existing ? existing.signedBy.filter((userId) => !signerIds.includes(userId)).length : 0;
    // In a cumulative format every later signature file contains the earlier ones, so taking one signer off the route
    // annuls the whole chain (the server's Document.SetRoute); XAdES and ASiC-S keep the signatures of the others.
    const chainBroken = existing !== null && offRoute > 0 && isCumulative(existing.signature.format);

    const dirtyBesides =
        formState.isDirty ||
        file !== null ||
        staged.length > 0 ||
        !sameStages(stages, start.stages) ||
        chosenFormat !== start.format ||
        packaging !== start.packaging ||
        chosenLevel !== start.level ||
        international !== start.international ||
        fieldValues !== start.fields ||
        tags !== start.tags ||
        counterparties !== start.counterparties;
    const dirty = dirtyBesides || !sameSource(source, startSource);
    // The terms are kept beside the file, so a change of them alone asks for no new one.
    useUnsavedChanges(
        () => (dirtyBesides || typedTerms !== null || !sameSource(withUntold(source, text.current), startSource)) && !saved.current,
    );

    // The file the cabinet made holds what the form holds: only then the document may be sent.
    const composedNow = composing && existing !== null && !existing.awaitsFile && !dirty;
    // A changed document may get another file, which the signatures are not made on.
    const mayRemake = composing && dirty;
    const kept =
        file === null && existing && !mayRemake && !reformatted && !chainBroken ? signerIds.filter((userId) => signedBy.has(userId)) : [];

    /**
     * Takes a chosen file after checking its type and size.
     * @param files The chosen files.
     */
    function choose(files: readonly File[]): void {
        const chosen = files[0];
        if (!chosen) {
            return;
        }

        const problem = fileProblem(chosen);
        if (problem) {
            toast(t(problem), { tone: "warning" });
            setFile(null);
            reading.forget();
            return;
        }

        setFile(chosen);
        reading.read({ kind: "new", file: chosen });
        if (!getValues("title").trim()) {
            setValue("title", chosen.name.replace(/\.[^.]+$/, ""), { shouldValidate: true });
        }
    }

    /**
     * Changes the route by hand: what a saved route replaced can no longer be brought back whole.
     * @param next The new stages.
     */
    function changeStages(next: RouteStages): void {
        setStages(next);
        if (next.length === 0) {
            setApplied(null);
        } else {
            keepRoute();
        }
    }

    /**
     * Ends the offer to undo the chosen route: the form was changed since.
     */
    function keepRoute(): void {
        setApplied((current) => (current?.before ? { ...current, before: null } : current));
    }

    /**
     * Takes a template with its type, as if the author had chosen the type too.
     * @param templateId The template.
     */
    function chooseTemplate(templateId: string): void {
        setSource({ ...source, templateId });
        const next = typeOfTemplate(templates, existing, templateId);
        if (next !== null && next !== typeId) {
            setValue("typeId", next, { shouldDirty: true, shouldValidate: true });
            followType(next);
        }
    }

    /**
     * Follows the type just chosen. A template of another type is chosen no more. A new document is offered the default route
     * of the type, unless the author has composed a route already: only an empty one and the untouched default of the former
     * type give way.
     * @param next The type.
     */
    function followType(next: string): void {
        setSource((current) => withType(current, typeOfTemplate(templates, existing, current.templateId), next));
        const untouched = stages.length === 0 || (followed && applied?.routeId === type?.defaultRouteId);
        const route = savedRoutes.find((item) => item.id === types.find(({ id }) => id === next)?.defaultRouteId);
        if (existing || !untouched || (!route && stages.length === 0)) {
            return;
        }

        setStages(route ? stagesOf(route) : []);
        setFormat(route?.signature?.format ?? null);
        setPackaging(route?.signature?.packaging ?? "Enveloped");
        setLevel(route?.signature?.level ?? null);
        setInternational(route?.signature?.international ?? false);
        setApplied(route ? { routeId: route.id, before: null, turn: 0 } : null);
        if (route) {
            // The route may be out of sight: say what happened to it.
            toast(t`Додано маршрут за замовчуванням: ${route.name}`);
        }
    }

    /**
     * Fills the route from a saved one, in place of what the form holds. The signature follows it too, unless the document
     * has signatures already: another format would annul them.
     * @param route The saved route.
     */
    function applyRoute(route: SavedRouteDto): void {
        setApplied({
            routeId: route.id,
            before: { stages, format: chosenFormat, packaging, level: chosenLevel, international, routeId: applied?.routeId ?? null },
            turn: (applied?.turn ?? 0) + 1,
        });
        setStages(stagesOf(route));
        if (!existing?.signedBy.length) {
            setFormat(route.signature?.format ?? null);
            setPackaging(route.signature?.packaging ?? "Enveloped");
            setLevel(route.signature?.level ?? null);
            setInternational(route.signature?.international ?? false);
        }
    }

    /**
     * Brings back what the form held before the route was chosen.
     */
    function undoRoute(): void {
        const before = applied?.before;
        if (!before) {
            return;
        }

        setStages(before.stages);
        setFormat(before.format);
        setPackaging(before.packaging);
        setLevel(before.level);
        setInternational(before.international);
        setApplied(before.routeId ? { routeId: before.routeId, before: null, turn: applied.turn + 1 } : null);
        // The pressed button is gone with its line.
        requestAnimationFrame(() => routeCard.current?.querySelector("button")?.focus());
    }

    /**
     * Writes the route of the form into the saved one it came from.
     */
    async function updateRoute(): Promise<void> {
        const route = appliedRoute;
        if (!route) {
            return;
        }

        const agreed =
            !route.isShared ||
            (await confirm({
                title: t`Оновити базовий маршрут?`,
                text: t`Маршрут «${insideQuotes(route.name)}» зміниться для всіх в організації. Уже створені документи не зміняться.`,
                confirmText: t`Оновити маршрут`,
            }));
        if (!agreed) {
            return;
        }

        try {
            const form = {
                name: route.name,
                isShared: route.isShared,
                stages,
                signature: signatureToSave(signature, pdf, route),
                forTypeId: route.forTypeId,
            };
            await savedRoutesApi.update(route.id, form, route.revision);
            await refreshSavedRoutes(queryClient);
            keepRoute();
            toast(t`Маршрут оновлено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти маршрут. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Tells what is missing for the file of the document.
     * @param current The source as it is on the screen.
     * @returns The notification, or null when nothing is.
     */
    function missingFile(current: DocumentSource): string | null {
        switch (current.kind) {
            case "template":
                return offeredTemplates.some(({ value }) => value === current.templateId) ? null : t`Оберіть шаблон документа.`;
            case "text":
                return current.bodyHtml ? null : t`Напишіть текст документа.`;
            default:
                // A document made in the cabinet keeps its template or text until it gets a file.
                return file || (existing && startSource.kind === "file") ? null : t`Оберіть файл документа.`;
        }
    }

    /**
     * Changes the terms of the contract; the ones the form began with are no change.
     * @param next The terms.
     */
    function changeContract(next: ContractForm): void {
        setContractForm(JSON.stringify(next) === JSON.stringify(savedTerms) ? null : next);
    }

    /**
     * Names the stages the document would be sent without and asks whether to send it so.
     * @returns True when nothing is skipped or the author agreed.
     */
    async function agreesToSkip(): Promise<boolean> {
        const skipped = skippedOf(stages, facts);
        if (skipped.length === 0) {
            return true;
        }

        const list = skipped
            .map(({ number, stage }) => {
                const names = stage.map(({ person }) => person.fullName).join(", ");
                const rules = describeConditions(conditionsOf(stage), t);
                return t`етап ${number} (${names}), бо він лише для документів, де ${rules}`;
            })
            .join("; ");
        return confirm({
            title: t`Надіслати без умовних етапів?`,
            text: t`За умовами маршруту буде пропущено: ${list}.`,
            confirmText: t`Надіслати`,
        });
    }

    /**
     * Puts the cursor into the first field with a mistake once the mistakes are shown: a field of the template stands under
     * it, the other ones among the details.
     */
    function focusMistake(): void {
        requestAnimationFrame(() => {
            const wrong = '[aria-invalid="true"]';
            const field =
                fileCard.current?.querySelector<HTMLElement>(wrong) ?? detailsCard.current?.querySelector<HTMLElement>(wrong) ?? null;
            field?.focus();
        });
    }

    /**
     * Saves the document, optionally sending it along its route or making its file to read.
     * @param values The form values.
     * @param intent What the person asked for.
     */
    async function save(values: z.infer<typeof schema>, intent: SaveIntent): Promise<void> {
        const current = withUntold(source, text.current);
        const missing = missingFile(current);
        if (missing) {
            toast(missing, { tone: "warning" });
            revealTop(fileCard.current);
            return;
        }

        if (!fieldsAreRight(typeFields, fieldValues)) {
            focusMistake();
            return;
        }

        if (typedTerms && Object.keys(contractProblems(typedTerms)).length > 0) {
            requestAnimationFrame(() => contractCard.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
            return;
        }

        if (staged.some((annex) => !annex.title.trim())) {
            toast(t`Вкажіть назву кожного додатка.`, { tone: "warning" });
            return;
        }

        // What was typed a moment ago is in no file yet, whatever the button still said.
        const fileHoldsForm = composedNow && sameSource(current, startSource);
        if (intent === "submit" && fileHoldsForm && current.kind === "text" && hasUnfilledPlaces(current.bodyHtml)) {
            const agreed = await confirm({
                title: t`Надіслати з незаповненими місцями?`,
                text: t`У тексті лишилися місця у квадратних дужках, як-от «[вкажіть строк]». Учасники маршруту побачать їх у документі.`,
                confirmText: t`Надіслати`,
            });
            if (!agreed) {
                return;
            }
        }

        if (intent === "submit" && !(await agreesToSkip())) {
            return;
        }

        setSubmitting(intent);
        const changedTerms = typedTerms && contractRequest(typedTerms, contract.data?.changedAt ?? null, null);
        const form = {
            title: values.title,
            description: values.description,
            typeId: values.typeId,
            fields: fieldsToSend(typeFields, fieldValues),
            tags,
            counterpartyIds: counterparties.map((item) => item.id),
            unitId: values.unitId,
            stages,
            signature,
            submit: intent === "submit" && canSubmit,
            file,
            ...sourceToSend(current),
        };
        /**
         * Saves the document by the way its form asks for.
         */
        async function store(): Promise<void> {
            if (composing) {
                await saveComposed(form, intent, changedTerms, fileHoldsForm);
                return;
            }

            if (!existing && (staged.length > 0 || changedTerms || protocol)) {
                await createInSteps(form, changedTerms);
                return;
            }

            if (existing && changedTerms) {
                await updateWithTerms(existing.id, form, changedTerms);
                return;
            }

            const documentId = existing ? (await update(existing.id, form), existing.id) : await documentsApi.create(form);
            saved.current = true;
            await refreshDocuments(queryClient);
            toast(savedText(form.submit));
            await navigate(`/documents/${documentId}`, { replace: true });
        }

        try {
            await finallyDo(store, () => setSubmitting(null));
        } catch (failure) {
            if (isStaleChange(failure)) {
                setStale((count) => count + 1);
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти документ. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Changes the document from the revision the form knows; its next save goes on from the new one.
     * @param documentId The document.
     * @param form The document's new content.
     */
    async function update(documentId: string, form: Parameters<typeof documentsApi.create>[0]): Promise<void> {
        await documentsApi.update(documentId, revision.current, form, form.submit ? await shownAnnexes(documentId) : []);
        revision.current += 1;
    }

    /**
     * The annexes of the document as the form shows them, which go with it when it is sent.
     * @param documentId The document.
     * @returns The annexes with their revisions, in their order.
     */
    async function shownAnnexes(documentId: string): Promise<AnnexRevisionDto[]> {
        const annexes = await queryClient.ensureQueryData(annexesQuery(documentId));
        return annexes.map((annex) => ({ id: annex.id, revision: annex.revision ?? 0 }));
    }

    /**
     * Opens the form anew with the document as the server has it now. One that can no longer be changed opens as a card.
     * @param documentId The document.
     */
    async function loadCurrent(documentId: string): Promise<void> {
        try {
            await queryClient.fetchQuery({
                ...documentEditQuery(documentId),
                staleTime: 0,
                meta: { loadErrors: "refusal-is-content" },
            });
        } catch (failure) {
            // Any other failure is told by the query itself, and the form stays with what was entered.
            if (isRefusal(failure)) {
                saved.current = true;
                toast(describeError(failure, t`Документ не можна змінити`), { tone: "error" });
                await refreshDocuments(queryClient);
                await navigate(`/documents/${documentId}`, { replace: true });
            }

            return;
        }

        await refreshDocuments(queryClient);
        const state: ComposedState = { composition: crypto.randomUUID(), made: false };
        await navigate(`/documents/${documentId}/edit`, { replace: true, state });
    }

    /**
     * Changes a document and the terms of its contract, and only then sends it: on its route nobody may change the terms. After
     * a failure the form stays as it is, so nothing typed is lost and saving again repeats the rest.
     * @param documentId The document.
     * @param form The document's new content.
     * @param terms The terms.
     */
    async function updateWithTerms(
        documentId: string,
        form: Parameters<typeof documentsApi.create>[0],
        terms: ContractTermsRequestDto,
    ): Promise<void> {
        await update(documentId, { ...form, submit: false });
        let termsSaved = false;
        try {
            await contractsApi.setTerms(documentId, terms);
            termsSaved = true;
            if (form.submit) {
                await documentsApi.submit(documentId, revision.current, await shownAnnexes(documentId));
            }
        } catch (failure) {
            const reason = describeError(failure, t`Спробуйте ще раз.`);
            toast(
                termsSaved
                    ? t`Документ і умови договору збережено, але документ не надіслано. ${reason}`
                    : t`Документ збережено, але умови договору — ні. ${reason}`,
                { tone: "error" },
            );
            await refreshDocuments(queryClient);
            if (termsSaved) {
                setContractForm(null);
            }

            return;
        }

        saved.current = true;
        await refreshDocuments(queryClient);
        toast(savedText(form.submit));
        await navigate(`/documents/${documentId}`, { replace: true });
    }

    /**
     * Links a protocol of disagreements just created to its contract, before anybody gets it: the parties are told of the link
     * only when it was there as the document was sent.
     * @param documentId The new document.
     * @returns False when it could not be linked; the person is told so.
     */
    async function linkToContract(documentId: string): Promise<boolean> {
        if (!protocol) {
            return true;
        }

        try {
            await documentLinksApi.add(documentId, protocol.contractId, protocol.kind);
            await queryClient.invalidateQueries({ queryKey: ["contracts"] });
            return true;
        } catch (failure) {
            const reason = describeError(failure, t`Спробуйте ще раз.`);
            toast(t`Чернетку збережено, але не пов'язано з договором. Додайте зв'язок на картці документа. ${reason}`, { tone: "error" });
            return false;
        }
    }

    /**
     * Creates a document with the terms of its contract and its annexes: a draft first, then the terms, the annexes in their
     * order, and only then it is sent. A failure in between leaves the draft with what was added so far, open in its editor. A
     * protocol that could not be linked to its contract gets its terms and annexes all the same, and is not sent (review
     * R11-E04: they were lost without a word).
     * @param form The document.
     * @param terms The terms of the contract, or null.
     */
    async function createInSteps(form: Parameters<typeof documentsApi.create>[0], terms: ContractTermsRequestDto | null): Promise<void> {
        const documentId = await documentsApi.create({ ...form, submit: false });
        // From here on the document is on the server: the form has nothing left to lose.
        saved.current = true;
        const linked = await linkToContract(documentId);
        let added = 0;
        let termsSaved = terms === null;
        try {
            if (terms) {
                await contractsApi.setTerms(documentId, terms);
                termsSaved = true;
            }

            const annexes = await addAnnexes(documentId, staged, () => {
                added += 1;
            });

            if (form.submit && linked) {
                await documentsApi.submit(documentId, firstRevision, annexes);
            }

            await refreshDocuments(queryClient);
            if (linked) {
                toast(savedText(form.submit));
            }

            await navigate(`/documents/${documentId}`, { replace: true });
        } catch (failure) {
            const total = staged.length;
            const reason = describeError(failure, t`Спробуйте ще раз.`);
            const incomplete =
                added < total
                    ? t`Документ збережено як чернетку, але додано не всі додатки (${added} з ${total}). ${reason}`
                    : t`Документ збережено як чернетку, але не надіслано. ${reason}`;
            toast(termsSaved ? incomplete : t`Документ збережено як чернетку без умов договору й додатків. ${reason}`, { tone: "error" });
            await refreshDocuments(queryClient);
            await navigate(`/documents/${documentId}/edit`, { replace: true });
        }
    }

    /**
     * Saves a document whose file the cabinet makes: the draft with its annexes first, then the file. The author reads the file
     * before the document is sent, so nothing is sent here unless the file already holds what the form holds. A failure in
     * between leaves the draft, open in its editor.
     * @param form The document.
     * @param intent What the person asked for.
     * @param terms The changed terms of the contract, or null.
     * @param fileHoldsForm Whether the file the cabinet made already holds all of the form.
     */
    async function saveComposed(
        form: Parameters<typeof documentsApi.create>[0],
        intent: SaveIntent,
        terms: ContractTermsRequestDto | null,
        fileHoldsForm: boolean,
    ): Promise<void> {
        if (existing && fileHoldsForm && intent === "submit") {
            if (terms) {
                await contractsApi.setTerms(existing.id, terms);
                // Saved whatever the sending answers: a second try begins from them.
                await queryClient.invalidateQueries({ queryKey: contractQuery(existing.id).queryKey });
                setContractForm(null);
            }

            await documentsApi.submit(existing.id, revision.current, await shownAnnexes(existing.id));
            saved.current = true;
            await refreshDocuments(queryClient);
            toast(signed ? t`Документ надіслано на підпис` : t`Документ надіслано за маршрутом`);
            await navigate(`/documents/${existing.id}`, { replace: true });
            return;
        }

        const draft = { ...form, submit: false };
        const documentId = existing ? (await update(existing.id, draft), existing.id) : await documentsApi.create(draft);
        saved.current = true;
        if (!existing) {
            await linkToContract(documentId);
        }

        let made = false;
        let termsSaved = true;
        if (terms) {
            try {
                await contractsApi.setTerms(documentId, terms);
            } catch (failure) {
                // The file does not depend on them: it is made all the same, and the editor opens again for the terms.
                termsSaved = false;
                const reason = describeError(failure, t`Спробуйте ще раз.`);
                toast(t`Чернетку збережено, але умови договору — ні. ${reason}`, { tone: "error" });
            }
        }

        try {
            if (!existing) {
                await addAnnexes(documentId, staged);
            }

            await documentsApi.compose(documentId);
            made = true;
        } catch (failure) {
            const reason = describeError(failure, t`Спробуйте ще раз.`);
            toast(t`Чернетку збережено, але файл документа не сформовано. ${reason}`, { tone: "error" });
        }

        await refreshDocuments(queryClient);
        if (made && termsSaved && intent === "draft") {
            toast(savedText(false));
            await navigate(`/documents/${documentId}`, { replace: true });
            return;
        }

        const state: ComposedState = { composition: crypto.randomUUID(), made };
        await navigate(`/documents/${documentId}/edit`, { replace: true, state });
    }

    /**
     * Tells what was saved.
     * @param sent Whether the document went along its route.
     * @returns The notification.
     */
    function savedText(sent: boolean): string {
        if (!sent) {
            return existing ? t`Зміни збережено` : t`Чернетку збережено`;
        }

        if (signed) {
            return existing ? t`Зміни збережено, документ надіслано на підпис` : t`Документ створено й надіслано на підпис`;
        }

        return existing ? t`Зміни збережено, документ надіслано за маршрутом` : t`Документ створено й надіслано за маршрутом`;
    }

    /**
     * The words of the button that saves and sends.
     * @returns The text.
     */
    function sendText(): string {
        if (composedNow) {
            return signed ? t`Надіслати на підпис` : t`Надіслати за маршрутом`;
        }

        if (signed) {
            return existing ? t`Зберегти й надіслати на підпис` : t`Створити й надіслати на підпис`;
        }

        return existing ? t`Зберегти й надіслати за маршрутом` : t`Створити й надіслати за маршрутом`;
    }

    /**
     * Explains what a format produces at the end of the route.
     * @param id The format.
     * @returns The hint.
     */
    function formatHint(id: SignFormat): string {
        switch (id) {
            case "PAdES":
                return t`Підписаний PDF: підписи вбудовано в сам документ.`;
            case "XAdES":
                return t`Файл підпису XAdES (.xml): кожен підписант підписує документ окремо, підписи не збираються в одному файлі.`;
            case "AsicS":
                return t`Контейнер ASiC-S: кожен підписант створює власний архів із документом і своїм підписом, підписи не збираються в одному файлі.`;
            case "AsicE":
                return t`Контейнер ASiC-E: документ і підписи в одному архіві з переліком файлів.`;
            default:
                return t`Файл підпису .p7s; для будь-якого типу документа.`;
        }
    }

    const saving = submitting !== null;
    const busy = saving || annexesBusy;

    return (
        <>
            {existing ? (
                <PageHeader
                    title={t`Редагування документа`}
                    subtitle={t`Змініть файл, реквізити чи маршрут, а тоді збережіть документ або надішліть його за маршрутом.`}
                    breadcrumbs={[
                        { text: t`Документи`, to: "/documents" },
                        { text: t(numberLabel(existing.registrationNumber)), to: `/documents/${existing.id}` },
                        { text: t`Редагування` },
                    ]}
                />
            ) : (
                <PageHeader
                    title={t`Новий документ`}
                    subtitle={t`Завантажте файл, вкажіть реквізити й складіть маршрут.`}
                    breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Новий документ` }]}
                />
            )}

            <form className={layout.split} noValidate onSubmit={(event) => event.preventDefault()}>
                <div className={layout.stackLg}>
                    {existing && stale > 0 && (
                        <div ref={staleNotice}>
                            <StaleChange title={t`Документ змінено в іншому місці`} onLoad={() => loadCurrent(existing.id)} />
                        </div>
                    )}

                    {existing?.status === "Rejected" && (
                        <Alert tone="outline" icon={Info} title={t`Документ відхилено`}>
                            {signed
                                ? t`Виправте його та надішліть повторно. Підписи, накладені на поточний файл, збережуться — ці підписанти не підписуватимуть знову, якщо Ви не заміните файл і не приберете їх із маршруту. Погодження та ознайомлення потрібно буде підтвердити ще раз.`
                                : t`Виправте його та надішліть повторно. Погодження та ознайомлення потрібно буде підтвердити ще раз.`}
                        </Alert>
                    )}

                    {protocol && <ProtocolNotice protocol={protocol} />}

                    <Card ref={fileCard} title={t`Файл`}>
                        {existing && !(composing && startSource.kind !== "file") && (
                            <div className={styles.file}>
                                <span className={styles.fileIcon}>
                                    <Icon icon={FileText} />
                                </span>
                                <span className={styles.fileText}>
                                    <span className={styles.fileName}>{file?.name ?? existing.file.fileName}</span>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {file
                                            ? t`Новий файл · ${formatFileSize(file.size)}`
                                            : t`Поточний файл · ${formatFileSize(existing.file.size)}`}
                                    </span>
                                </span>
                            </div>
                        )}
                        {existing && composing && startSource.kind !== "file" && !existing.awaitsFile && (
                            <ComposedFile documentId={existing.id} file={existing.file} outdated={dirty} showAtOnce={showComposed} />
                        )}
                        <DocumentSourceField
                            source={source}
                            templates={everyTemplate.data || offeredTemplates.length > 0 ? offeredTemplates : null}
                            starter={starterHtml && type ? { html: starterHtml, typeName: type.name } : null}
                            checked={checked}
                            textRef={text}
                            onChange={setSource}
                            onTemplate={chooseTemplate}
                            templateFields={
                                template && (
                                    <TemplateFieldsPanel
                                        template={template}
                                        fields={templateFields}
                                        values={fieldValues}
                                        checked={checked}
                                        onChange={setFieldValues}
                                    />
                                )
                            }
                        >
                            <FileDrop
                                icon={FileUp}
                                accept={accept}
                                title={existing ? t`Замінити файл` : (file?.name ?? t`Перетягніть файл або натисніть, щоб обрати`)}
                                hint={
                                    file && !existing
                                        ? formatFileSize(file.size)
                                        : t`PDF, DOCX, XLSX, ODT та інші · до 25 МБ. Для PAdES оберіть PDF.`
                                }
                                onFiles={choose}
                            />
                            {existing && startSource.kind === "file" && !file && !reading.capture && !reading.busy && !reading.error && (
                                <div>
                                    <Button
                                        variant="ghost"
                                        icon={FileSearch}
                                        onClick={() => reading.read({ kind: "saved", documentId: existing.id })}
                                    >
                                        {t`Знайти дані у файлі`}
                                    </Button>
                                </div>
                            )}
                            <CaptureStatus reading={reading} />
                        </DocumentSourceField>
                        {existing && existing.signedBy.length > 0 && mayRemake && (
                            <Alert tone="danger" icon={TriangleAlert} title={t`Підписи може бути анульовано`}>
                                {t`Їх накладено на попередній файл. Якщо після Ваших змін файл стане іншим, підписи буде анульовано (вони лишаться в картці), а підписанти підписуватимуть новий файл.`}
                            </Alert>
                        )}
                        {existing && existing.signedBy.length > 0 && file && (
                            <Alert tone="danger" icon={TriangleAlert} title={t`Усі підписи буде анульовано`}>
                                <Plural
                                    value={existing.signedBy.length}
                                    one="Підписи накладено на попередній файл. Після збереження # підпис буде анульовано (він лишиться в картці разом із підписаною версією), а підписанти підписуватимуть новий файл."
                                    few="Підписи накладено на попередній файл. Після збереження всі # підписи буде анульовано (вони лишаться в картці разом із підписаною версією), а підписанти підписуватимуть новий файл."
                                    many="Підписи накладено на попередній файл. Після збереження всі # підписів буде анульовано (вони лишаться в картці разом із підписаною версією), а підписанти підписуватимуть новий файл."
                                    other="Підписи накладено на попередній файл. Після збереження всі # підпису буде анульовано (вони лишаться в картці разом із підписаною версією), а підписанти підписуватимуть новий файл."
                                />
                            </Alert>
                        )}
                    </Card>

                    <Card ref={detailsCard} title={t`Реквізити`}>
                        <div className={styles.formGrid}>
                            <Field
                                label={t({ message: "Назва", context: "document" })}
                                required
                                error={formState.errors.title?.message}
                                className={styles.full}
                            >
                                {(ids) => <TextInput {...ids} {...register("title")} maxLength={300} />}
                            </Field>
                            <Field label={t`Вид документа`} required hint={type?.description} error={formState.errors.typeId?.message}>
                                {(ids) => (
                                    <>
                                        <Controller
                                            control={control}
                                            name="typeId"
                                            render={({ field }) => (
                                                <Select
                                                    {...ids}
                                                    ref={field.ref}
                                                    value={field.value}
                                                    onChange={(value) => {
                                                        field.onChange(value);
                                                        followType(value);
                                                    }}
                                                    onBlur={field.onBlur}
                                                    placeholder={t`Оберіть вид документа`}
                                                    options={typeOptions}
                                                />
                                            )}
                                        />
                                        {!composing && (
                                            <TypeProposal
                                                reading={reading}
                                                offered={typeOptions.map((option) => option.value)}
                                                current={typeId}
                                                isChosen={existing !== null || typeId !== start.typeId}
                                                onTake={(value) => {
                                                    setValue("typeId", value, { shouldDirty: true, shouldValidate: true });
                                                    followType(value);
                                                }}
                                            />
                                        )}
                                    </>
                                )}
                            </Field>
                            <Field
                                label={t`Підрозділ`}
                                required
                                hint={t`Від чийого імені документ. Його керівництво бачитиме документ, але рішення щодо нього ухвалюватимуть лише додані учасники маршруту.`}
                                error={formState.errors.unitId?.message}
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="unitId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                placeholder={t`Оберіть підрозділ`}
                                                options={unitOptions.map((unit) => ({
                                                    value: unit.id,
                                                    label: unit.name,
                                                    depth: unit.depth,
                                                }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field
                                label={t`Опис`}
                                hint={t`Короткий зміст або коментар для учасників маршруту.`}
                                error={formState.errors.description?.message}
                                className={styles.full}
                            >
                                {(ids) => <Textarea {...ids} {...register("description")} maxLength={4000} />}
                            </Field>
                            <DocumentTypeFields
                                fields={detailFields}
                                values={fieldValues}
                                checked={checked}
                                onChange={setFieldValues}
                                wideClass={styles.full}
                                below={(field) =>
                                    !composing && (
                                        <TypeFieldProposal reading={reading} field={field} values={fieldValues} onChange={setFieldValues} />
                                    )
                                }
                            />
                            <CounterpartiesField
                                counterparties={counterparties}
                                onChange={setCounterparties}
                                className={styles.full}
                                below={
                                    !composing && (
                                        <CounterpartyProposal
                                            reading={reading}
                                            counterparties={counterparties}
                                            onTake={(counterparty) => setCounterparties([...counterparties, counterparty])}
                                        />
                                    )
                                }
                            />
                            <TagsField
                                label={t`Теги`}
                                hint={t`Слова, за якими документ легко знайти в реєстрі. Після кожного натисніть Enter.`}
                                tags={tags}
                                onChange={setTags}
                                className={styles.full}
                            />
                        </div>
                    </Card>

                    {offersContract && (
                        <Card
                            ref={contractCard}
                            title={t`Умови договору`}
                            subtitle={t`Необов'язково. За ними договір потрапляє до реєстру, а кабінет нагадує про строки. Умови можна заповнити й пізніше.`}
                        >
                            {hasContract && contract.isPending ? (
                                <SkeletonList rows={3} media="none" />
                            ) : (
                                <ContractTermsFields
                                    form={contractForm ?? savedTerms}
                                    checked={checked && contractForm !== null}
                                    onChange={changeContract}
                                    below={
                                        composing
                                            ? {}
                                            : {
                                                  number: (
                                                      <CaptureProposal
                                                          reading={reading}
                                                          slot="contract-number"
                                                          field="Number"
                                                          label={t`Номер договору`}
                                                          current={shownTerms.number}
                                                          textOf={within(contractLimits.number)}
                                                          onTake={(number) => changeContract({ ...shownTerms, number })}
                                                      />
                                                  ),
                                                  signedOn: (
                                                      <CaptureProposal
                                                          reading={reading}
                                                          slot="contract-date"
                                                          field="Date"
                                                          label={t`Дата укладення`}
                                                          current={shownTerms.signedOn}
                                                          onTake={(signedOn) => changeContract({ ...shownTerms, signedOn })}
                                                      />
                                                  ),
                                                  amount: (
                                                      <CaptureProposal
                                                          reading={reading}
                                                          slot="contract-amount"
                                                          field="Amount"
                                                          label={t`Сума`}
                                                          current={shownTerms.amount}
                                                          textOf={amountText}
                                                          onTake={(amount) => changeContract({ ...shownTerms, amount })}
                                                      />
                                                  ),
                                                  currency: (
                                                      <CaptureProposal
                                                          reading={reading}
                                                          slot="contract-currency"
                                                          field="Currency"
                                                          label={t`Валюта`}
                                                          current={currencyIsOpen ? "" : shownTerms.currency}
                                                          onTake={(currency) => changeContract({ ...shownTerms, currency })}
                                                      />
                                                  ),
                                              }
                                    }
                                />
                            )}
                        </Card>
                    )}

                    {existing ? (
                        <AnnexesEditor
                            documentId={existing.id}
                            types={types}
                            accept={accept}
                            disabled={saving}
                            onBusyChange={setAnnexesBusy}
                        />
                    ) : (
                        <StagedAnnexes annexes={staged} accept={accept} disabled={saving} onChange={setStaged} />
                    )}

                    {/* The defaults suit nearly every document; the panel unfolds itself when the choice needs attention. */}
                    {(signed || packagingIssue !== null || reformatted) && (
                        <Disclosure
                            icon={Signature}
                            title={t`Формат підпису для всіх підписантів`}
                            hint={international ? `${signatureName(format, level)} · ${t`для ЄС`}` : signatureName(format, level)}
                            open={packagingIssue !== null || reformatted}
                        >
                            <div className={layout.stack}>
                                <p
                                    className={[layout.textSm, layout.muted].join(" ")}
                                >{t`Усі підписи створюють в одному форматі: наприкінці маршруту один файл міститиме документ із підписами всіх підписантів. Алгоритм підпису кожен обирає під час підписання.`}</p>
                                <InternationalSignature checked={international} onChange={setInternational} />
                                <SignatureChoice
                                    international={international}
                                    offered={offered}
                                    format={format}
                                    packaging={signature.packaging}
                                    packagingError={packagingIssue ? t(packagingIssue) : null}
                                    level={level}
                                    recommend={false}
                                    onFormatChange={setFormat}
                                    onPackagingChange={setPackaging}
                                    onLevelChange={setLevel}
                                />
                                <p className={[layout.textSm, layout.muted].join(" ")}>{formatHint(format)}</p>
                                {reformatted && (
                                    <Alert tone="danger" icon={TriangleAlert} title={t`Підписи буде анульовано`}>
                                        {beginsAbroad
                                            ? t`Наявні підписи зроблено без вимоги для отримувачів у ЄС. Після збереження їх буде анульовано (вони лишаться в картці), а всі підписанти підписуватимуть знову.`
                                            : t`Наявні підписи зроблено в іншому форматі або іншого типу, тому нові до них додати не можна. Після збереження їх буде анульовано (вони лишаться в картці), а всі підписанти підписуватимуть знову.`}
                                    </Alert>
                                )}
                            </div>
                        </Disclosure>
                    )}
                </div>

                <div className={layout.stackLg}>
                    <Card
                        ref={routeCard}
                        title={t`Маршрут документа`}
                        subtitle={t`Додайте тих, хто має погодити чи підписати документ, ознайомитися з ним або отримати копію. Наступний етап відкривається, коли завершено попередній.`}
                    >
                        {stages.length === 0 && <SavedRouteChoice routes={savedRoutes} compact={false} onApply={applyRoute} />}
                        {appliedRoute && applied && (
                            <AppliedRoute
                                key={applied.turn}
                                route={appliedRoute}
                                changed={!followed}
                                focus={applied.turn > 0}
                                onUndo={applied.before ? undoRoute : undefined}
                                onUpdate={appliedRoute.canEdit && canKeepRoute ? updateRoute : undefined}
                            />
                        )}
                        <RouteField
                            stages={stages}
                            onChange={changeStages}
                            invites
                            conditionOf={(stage, index) => {
                                const conditions = conditionsOf(stage);
                                return (
                                    conditions.length > 0 && (
                                        <StageConditionState
                                            conditions={conditions}
                                            outlook={outlookOf(conditions, facts)}
                                            onAlways={() => changeStages(conditionStage(stages, index, []))}
                                        />
                                    )
                                );
                            }}
                            noteOf={(member) =>
                                kept.includes(placeOf(member)) && (
                                    <Badge tone="inverse" icon={BadgeCheck}>
                                        {t`Підпис збережеться`}
                                    </Badge>
                                )
                            }
                        />
                        {stages.length > 0 && (
                            <div className={layout.cluster}>
                                <SavedRouteChoice routes={savedRoutes} compact onApply={applyRoute} />
                                {!followed && canKeepRoute && (
                                    <Button variant="ghost" icon={BookmarkPlus} onClick={() => setSavingRoute(true)}>
                                        {t`Зберегти як маршрут`}
                                    </Button>
                                )}
                            </div>
                        )}
                        {hasEuropeanInvitee(stages) && !international && (
                            <Alert tone="danger" icon={TriangleAlert} title={t`Оберіть підпис для отримувачів у ЄС`}>
                                <p>
                                    {t`У маршруті є людина з ключем, виданим у ЄС. Вона зможе підписати, лише якщо підпис усього документа призначено для отримувачів у ЄС (PAdES або ASiC-E).`}
                                </p>
                                <Button variant="secondary" onClick={() => setInternational(true)}>
                                    {t`Обрати підпис для отримувачів у ЄС`}
                                </Button>
                            </Alert>
                        )}
                        {/* Where the signer was taken off, not at the top of the page. */}
                        {chainBroken && !file && !reformatted && (
                            <Alert tone="danger" icon={TriangleAlert} title={t`Усі підписи буде анульовано`}>
                                {t`У маршруті вже не підписує людина, яка поставила підпис, а підписи цього документа зібрано в одному файлі. Після збереження їх усі буде анульовано (вони лишаться в картці), а всі підписанти маршруту підписуватимуть знову.`}
                            </Alert>
                        )}
                        {offRoute > 0 && !chainBroken && !file && !reformatted && (
                            <Alert tone="danger" icon={TriangleAlert} title={t`Частину підписів буде анульовано`}>
                                {t`Підписи тих, хто вже не підписує за маршрутом (${offRoute}), буде анульовано після збереження (вони лишаться в картці).`}
                            </Alert>
                        )}
                    </Card>

                    <Card>
                        <div className={layout.stack}>
                            {composing && !composedNow ? (
                                <>
                                    <Button
                                        block
                                        icon={FileCog}
                                        busy={submitting === "compose"}
                                        disabled={busy || packagingIssue !== null}
                                        onClick={(event) => {
                                            setChecked(true);
                                            void handleSubmit((values) => save(values, "compose"))(event);
                                        }}
                                    >
                                        {t`Сформувати документ`}
                                    </Button>
                                    <p className={[layout.textSm, layout.muted].join(" ")}>
                                        {t`Кабінет збереже чернетку й створить файл. Перегляньте його, а тоді надішліть документ.`}
                                    </p>
                                </>
                            ) : (
                                <Button
                                    block
                                    icon={Send}
                                    busy={submitting === "submit"}
                                    disabled={busy || !canSubmit || packagingIssue !== null}
                                    onClick={(event) => {
                                        setChecked(true);
                                        void handleSubmit((values) => save(values, "submit"))(event);
                                    }}
                                >
                                    {sendText()}
                                </Button>
                            )}
                            {!canSubmit && (
                                <p
                                    className={[layout.textSm, layout.muted].join(" ")}
                                >{t`Щоб надіслати документ, додайте хоча б одного учасника, який підписує, погоджує або ознайомлюється. Чернетку можна зберегти й без нього.`}</p>
                            )}
                            <Button
                                variant="secondary"
                                block
                                icon={Save}
                                busy={submitting === "draft"}
                                disabled={busy || packagingIssue !== null}
                                onClick={(event) => {
                                    setChecked(true);
                                    void handleSubmit((values) => save(values, "draft"))(event);
                                }}
                            >
                                {existing ? t`Зберегти зміни` : t`Зберегти чернетку`}
                            </Button>
                            {existing && (
                                <ButtonLink to={`/documents/${existing.id}`} variant="ghost" block icon={ArrowLeft}>
                                    {t`Скасувати`}
                                </ButtonLink>
                            )}
                            {saving && <Progress />}
                        </div>
                    </Card>
                </div>
            </form>

            {/* It has a form of its own: inside this one the browser would submit it by itself and load the page anew. */}
            <SaveRouteDialog
                open={savingRoute}
                onClose={() => setSavingRoute(false)}
                draft={{
                    stages,
                    signature: signatureToSave(signature, pdf, appliedRoute),
                    // The conditions came with the type of their base route.
                    forTypeId: hasConditions(stages) ? (appliedRoute?.forTypeId ?? typeId) : null,
                }}
                routes={savedRoutes}
                onSaved={(routeId) => setApplied({ routeId, before: null, turn: (applied?.turn ?? 0) + 1 })}
            />
        </>
    );
}
