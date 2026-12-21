import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Eye, EyeOff, ImageUp, Lock, Save, Send, Trash2, X } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { NewsArticleDto, NewsCategory } from "@/shared/api/schema";
import { newsCategoryNames } from "@/shared/i18n/display";
import { imageAccept } from "@/shared/lib/image";
import { revealTop } from "@/shared/lib/reveal";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useOrganization } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { articleForEditQuery, newsApi, newsKeys, newsOrganizationsQuery } from "@/features/news/api/newsApi";
import { RichTextEditor } from "@/features/news/components/RichTextEditor";
import styles from "./news.module.css";

/** The categories, in the order of the list. */
const categories = Object.keys(newsCategoryNames) as NewsCategory[];

/** The largest cover image (matches FileRules.MaxImageSize). */
const maxImageBytes = 15 * 1024 * 1024;

/**
 * A cover chosen on this page and not uploaded yet.
 */
interface ChosenCover {
    /** The picture. */
    readonly file: File;
    /** The address of its preview (an object URL, revoked when the picture is replaced or the page goes). */
    readonly url: string;
}

/**
 * Creates or changes an article: text, publication settings and the cover.
 * @returns The page.
 */
export function NewsEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const organizations = useQuery(newsOrganizationsQuery);
    // An article that cannot be changed (missing, another organization's) is the page's own state; other failures are a toast.
    const existing = useQuery({ ...articleForEditQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });

    if (organizations.isPending || (id !== undefined && existing.isPending)) {
        return <SkeletonPage variant="form" />;
    }

    // Without the article there is nothing to edit; one that only failed to refresh keeps the form and its changes.
    if (id !== undefined && !existing.data) {
        return (
            <>
                <PageHeader
                    title={t`Редагування новини`}
                    breadcrumbs={[{ text: t`Новини`, to: "/news" }, { text: t`Керування`, to: "/news/manage" }, { text: t`Редагування` }]}
                />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState
                            icon={Lock}
                            title={t`Новину не можна змінити`}
                            text={describeError(existing.error, t`Новина не існує або у Вас немає до неї доступу.`)}
                        >
                            <ButtonLink to="/news/manage" variant="secondary" icon={ArrowLeft}>
                                {t`До керування новинами`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <ArticleEditor
            key={id ?? "new"}
            existing={existing.data ?? null}
            organizations={organizations.data?.organizations ?? []}
            cabinetWide={organizations.data?.cabinetWide ?? false}
        />
    );
}

/**
 * Props of {@link ArticleEditor}.
 */
interface ArticleEditorProps {
    readonly existing: NewsArticleDto | null;
    readonly organizations: readonly { readonly id: string; readonly name: string }[];
    readonly cabinetWide: boolean;
}

/**
 * The editor form. Publishing and keeping a draft are two buttons, so nothing goes out by a tick left from before.
 * @param props The props.
 * @returns The form.
 */
function ArticleEditor({ existing, organizations, cabinetWide }: ArticleEditorProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const currentOrganization = useOrganization();
    const [cover, setCover] = useState<ChosenCover | null>(null);
    const text = useRef<HTMLDivElement>(null);
    const [uploading, setUploading] = useState(0);
    /** The button whose save is under way: the one that publishes or the one that leaves a draft. */
    const [saving, setSaving] = useState<"public" | "draft" | null>(null);
    const [published, setPublished] = useState(existing !== null && existing.publishedAt !== null);
    /** The article this form saved: another attempt after a refused cover changes it instead of creating a second one. */
    const savedId = useRef(existing?.id ?? null);
    /** Set right before the page is left on purpose: nothing is lost then. */
    const leaving = useRef(false);
    const busy = saving !== null;

    useEffect(
        () => () => {
            if (cover) {
                URL.revokeObjectURL(cover.url);
            }
        },
        [cover],
    );

    const schema = z.object({
        title: z
            .string()
            .trim()
            .min(1, t`Вкажіть заголовок.`)
            .max(200, t`Заголовок не може бути довшим за 200 символів.`),
        summary: z
            .string()
            .trim()
            .min(1, t`Вкажіть анонс.`)
            .max(500, t`Анонс не може бути довшим за 500 символів.`),
        body: z.string().min(1, t`Напишіть текст новини.`),
        category: z.string(),
        organizationId: z.string(),
        isPinned: z.boolean(),
        allowComments: z.boolean(),
        removeCover: z.boolean(),
    });

    // A new article begins in the organization of the page; the whole cabinet is a deliberate choice.
    const ownOrganization = organizations.find((organization) => organization.id === currentOrganization?.id) ?? organizations[0];
    const { register, control, handleSubmit, formState, setValue, reset } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            title: existing?.title ?? "",
            summary: existing?.summary ?? "",
            body: existing?.bodyHtml ?? "",
            category: existing?.category ?? "News",
            organizationId: (existing ? existing.organization?.id : ownOrganization?.id) ?? "",
            isPinned: existing?.isPinned ?? false,
            allowComments: existing?.allowComments ?? true,
            removeCover: false,
        },
    });
    const removeCover = useWatch({ control, name: "removeCover" });
    const everyone = useWatch({ control, name: "organizationId" }) === "";
    const { isDirty } = formState;
    useUnsavedChanges(() => !leaving.current && (isDirty || cover !== null || uploading > 0));

    /**
     * Leaves the form for the list; what it holds is saved or deleted by now.
     */
    async function leave(): Promise<void> {
        leaving.current = true;
        await navigate("/news/manage", { replace: true });
    }

    /**
     * What a successful save did, for the notification.
     * @param publish Whether the article is public now.
     * @returns The text.
     */
    function outcome(publish: boolean): string {
        if (publish) {
            return published ? t`Новину збережено` : t`Новину опубліковано`;
        }

        return published ? t`Новину знято з публікації` : t`Чернетку збережено`;
    }

    /**
     * Saves the article, then its cover. A refused cover leaves the saved article and the form open for another picture.
     * @param values The form values.
     * @param publish Whether the article is public afterwards.
     */
    async function save(values: z.infer<typeof schema>, publish: boolean): Promise<void> {
        if (uploading > 0) {
            toast(t`Дочекайтеся, поки завантажаться фото.`, { tone: "warning" });
            return;
        }

        setSaving(publish ? "public" : "draft");
        const form = {
            title: values.title,
            summary: values.summary,
            body: values.body,
            category: values.category as NewsCategory,
            isPinned: values.isPinned,
            publish,
            removeCover: values.removeCover,
            organizationId: values.organizationId || null,
            allowComments: values.allowComments,
        };
        try {
            if (savedId.current) {
                await newsApi.update(savedId.current, form);
            } else {
                savedId.current = await newsApi.create(form);
            }
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти новину. Спробуйте ще раз.`), { tone: "error" });
            setSaving(null);
            return;
        }

        try {
            if (cover) {
                await newsApi.cover(savedId.current, cover.file);
            }
        } catch (failure) {
            // The text is saved and, if asked, published: only the picture is left to replace or take back.
            setPublished(publish);
            reset({ ...values, removeCover: false });
            await queryClient.invalidateQueries({ queryKey: newsKeys.all });
            const reason = describeError(failure, t`Спробуйте інше зображення.`);
            toast(t`Новину збережено без обкладинки. ${reason}`, { tone: "warning" });
            setSaving(null);
            return;
        }

        await queryClient.invalidateQueries({ queryKey: newsKeys.all });
        toast(outcome(publish));
        await leave();
    }

    /**
     * Leads to the text when it alone is missing: the editor is no field of the form, so nothing else focuses it.
     * @param errors The fields with errors.
     */
    function showMissing(errors: typeof formState.errors): void {
        if (errors.body && !errors.title && !errors.summary) {
            const editor = text.current?.querySelector<HTMLElement>("[contenteditable]");
            editor?.focus({ preventScroll: true });
            revealTop(text.current);
        }
    }

    /**
     * Deletes the article after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing) {
            return;
        }

        const confirmed = await confirm({
            title: t`Видалити новину?`,
            text: t`Відновити її не можна буде.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        try {
            await newsApi.remove(existing.id);
            await queryClient.invalidateQueries({ queryKey: newsKeys.all });
            toast(t`Новину видалено`);
            await leave();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Takes a chosen cover: shows it, and uploads it with the next save.
     * @param files The chosen files.
     */
    function chooseCover(files: readonly File[]): void {
        const file = files[0];
        if (!file) {
            return;
        }

        if (file.size > maxImageBytes) {
            toast(t`Зображення не може бути більшим за 15 МБ.`, { tone: "warning" });
            return;
        }

        setCover({ file, url: URL.createObjectURL(file) });
    }

    const keptCover = existing?.coverImageUrl && !removeCover ? existing.coverImageUrl : null;

    return (
        <>
            <PageHeader
                title={existing ? t`Редагування новини` : t`Створити новину`}
                breadcrumbs={[
                    { text: t`Новини`, to: "/news" },
                    { text: t`Керування`, to: "/news/manage" },
                    { text: existing ? t`Редагування` : t`Створити новину` },
                ]}
                actions={
                    existing?.publishedAt && (
                        <ButtonLink to={`/news/${existing.slug}`} variant="secondary" icon={Eye}>
                            {t`Переглянути`}
                        </ButtonLink>
                    )
                }
            />

            <form
                className={layout.split}
                noValidate
                onSubmit={(event) => void handleSubmit((values) => save(values, true), showMissing)(event)}
            >
                <div className={layout.stackLg}>
                    <Card>
                        <div className={layout.stack}>
                            <Field label={t`Заголовок`} required error={formState.errors.title?.message}>
                                {(ids) => <TextInput {...ids} {...register("title")} maxLength={200} />}
                            </Field>
                            <Field
                                label={t`Анонс`}
                                required
                                hint={t`1–2 речення для картки новини.`}
                                error={formState.errors.summary?.message}
                            >
                                {(ids) => <Textarea {...ids} {...register("summary")} maxLength={500} rows={3} />}
                            </Field>
                            <Field
                                label={t`Текст`}
                                required
                                hint={t`Заголовки, списки, цитати, таблиці, посилання, фото в тексті та галереї. Фото можна вставити з буфера обміну або перетягнути; вони стиснуться автоматично.`}
                                error={formState.errors.body?.message}
                            >
                                {() => (
                                    <div ref={text}>
                                        <RichTextEditor
                                            initialHtml={existing?.bodyHtml ?? ""}
                                            label={t`Текст новини`}
                                            placeholder={t`Почніть писати новину…`}
                                            invalid={formState.errors.body !== undefined}
                                            onUploadingChange={setUploading}
                                            onChange={(html) =>
                                                setValue("body", html, { shouldDirty: true, shouldValidate: formState.isSubmitted })
                                            }
                                        />
                                    </div>
                                )}
                            </Field>
                        </div>
                    </Card>
                </div>

                <div className={styles.editorSide}>
                    <Card title={t`Публікація`}>
                        <div className={layout.stack}>
                            <Field
                                label={t`Організація`}
                                hint={
                                    everyone
                                        ? t`Новину побачать працівники всіх організацій.`
                                        : t`Новину побачать працівники цієї організації, а редагувати її зможуть фахівці з комунікацій цієї організації.`
                                }
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="organizationId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={[
                                                    ...(cabinetWide ? [{ value: "", label: t`Увесь кабінет (усі організації)` }] : []),
                                                    ...organizations.map((organization) => ({
                                                        value: organization.id,
                                                        label: organization.name,
                                                    })),
                                                ]}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field label={t`Категорія`}>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="category"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={categories.map((category) => ({
                                                    value: category,
                                                    label: t(newsCategoryNames[category]),
                                                }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Checkbox {...register("isPinned")}>{t`Закріпити зверху`}</Checkbox>
                            <Checkbox {...register("allowComments")} hint={t`Реакції доступні завжди.`}>
                                {t`Дозволити коментарі`}
                            </Checkbox>
                        </div>
                    </Card>

                    <Card title={t`Обкладинка`}>
                        <div className={layout.stack}>
                            {cover ? (
                                <>
                                    <img className={styles.editorCover} src={cover.url} alt="" />
                                    <div>
                                        <Button variant="ghost" size="sm" icon={X} disabled={busy} onClick={() => setCover(null)}>
                                            {t`Прибрати`}
                                        </Button>
                                    </div>
                                </>
                            ) : (
                                keptCover && <img className={styles.editorCover} src={keptCover} alt="" />
                            )}
                            {existing?.coverImageUrl && !cover && (
                                <Checkbox {...register("removeCover")}>{t`Прибрати обкладинку`}</Checkbox>
                            )}
                            <FileDrop
                                icon={ImageUp}
                                accept={imageAccept}
                                title={cover?.file.name ?? t`Оберіть зображення`}
                                hint={t`JPEG, PNG, WebP, AVIF або GIF до 15 МБ, бажано 16:9. Зображення стиснеться автоматично.`}
                                compact={cover !== null || keptCover !== null}
                                onFiles={chooseCover}
                            />
                        </div>
                    </Card>

                    <Card className={styles.editorActions}>
                        <div className={layout.stack}>
                            <Button type="submit" block icon={published ? Save : Send} busy={saving === "public"} disabled={busy}>
                                {published ? t`Зберегти зміни` : t`Опублікувати`}
                            </Button>
                            <Button
                                variant="secondary"
                                block
                                icon={published ? EyeOff : Save}
                                busy={saving === "draft"}
                                disabled={busy}
                                onClick={() => void handleSubmit((values) => save(values, false), showMissing)()}
                            >
                                {published ? t`Зняти з публікації` : t`Зберегти чернетку`}
                            </Button>
                            {existing && (
                                <Button variant="dangerQuiet" block icon={Trash2} disabled={busy} onClick={() => void remove()}>
                                    {t`Видалити`}
                                </Button>
                            )}
                        </div>
                    </Card>
                </div>
            </form>
        </>
    );
}
