import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Braces, Download, FilePlus2, FileText, Pencil, Trash2, TriangleAlert } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentTemplateDto } from "@/shared/api/schema";
import { formatDateTime, formatDay, formatFileSize } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { momentOf } from "@/shared/lib/sorting";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { Disclosure } from "@/shared/ui/Disclosure";
import { Icon } from "@/shared/ui/Icon";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import {
    documentTemplatesApi,
    managedTemplatesQuery,
    refreshDocumentTemplates,
    templateFieldsQuery,
    templateFileUrl,
} from "@/features/documents/api/documentTemplatesApi";
import { TemplateDialog } from "./TemplateDialog";
import styles from "./DocumentTemplates.module.css";

/**
 * Props of {@link DocumentTemplates}.
 */
export interface DocumentTemplatesProps {
    /** The saved type. */
    readonly typeId: string;
}

/**
 * The templates of a type of documents for its administrator: adding, replacing, switching off and deleting them, what is
 * wrong with each, and the places a template may hold.
 * @param props The props.
 * @returns The section of the type's page.
 */
export function DocumentTemplates({ typeId }: DocumentTemplatesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const templates = useQuery(managedTemplatesQuery(typeId));
    const fields = useQuery(templateFieldsQuery(typeId));
    // The window of a new template (null) or of one being changed; undefined while it is closed.
    const [editing, setEditing] = useState<DocumentTemplateDto | null | undefined>(undefined);
    const [deleting, setDeleting] = useState<string | null>(null);

    /**
     * Deletes a template after a confirmation.
     * @param template The template.
     */
    async function remove(template: DocumentTemplateDto): Promise<void> {
        const name = insideQuotes(template.name);
        const agreed = await confirm({
            title: t`Видалити шаблон?`,
            text: t`Автори більше не зможуть створювати документи з шаблону «${name}».`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setDeleting(template.id);
        try {
            await documentTemplatesApi.remove(template.id);
            await refreshDocumentTemplates(queryClient);
            toast(t`Шаблон видалено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити шаблон. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(null);
        }
    }

    const columns: ListColumn<DocumentTemplateDto>[] = [
        {
            key: "name",
            title: t`Назва`,
            primary: true,
            sortValue: (template) => template.name,
            render: (template) => <TemplateName template={template} />,
        },
        {
            key: "file",
            title: t`Файл`,
            sortValue: (template) => template.fileName,
            render: (template) => template.fileName,
        },
        {
            key: "size",
            title: t`Розмір`,
            end: true,
            sortValue: (template) => template.fileSize,
            render: (template) => formatFileSize(template.fileSize),
        },
        {
            key: "uploaded",
            title: t`Завантажено`,
            sortValue: (template) => momentOf(template.uploadedAt),
            render: (template) => (
                <>
                    <time dateTime={template.uploadedAt} title={formatDateTime(template.uploadedAt)}>
                        {formatDay(template.uploadedAt)}
                    </time>
                    <span className={styles.person}>{template.uploadedBy}</span>
                </>
            ),
        },
        {
            key: "status",
            title: t`Статус`,
            sortValue: (template) => (template.isActive ? t`Активний` : t`Неактивний`),
            render: (template) => (template.isActive ? <Badge>{t`Активний`}</Badge> : <Badge tone="dashed">{t`Неактивний`}</Badge>),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (template) => (
                <TemplateActions
                    template={template}
                    deleting={deleting}
                    onEdit={() => setEditing(template)}
                    onRemove={() => void remove(template)}
                />
            ),
        },
    ];

    return (
        <div className={styles.section}>
            <Card
                title={t`Шаблони документів`}
                subtitle={t`Автор обирає шаблон, заповнює поля, а кабінет створює готовий файл. Зміни шаблонів діють одразу.`}
            >
                <div className={layout.stack}>
                    {templates.isPending && <SkeletonText lines={2} />}
                    {templates.data?.some((template) => template.unknownPlaceholders.length > 0) && (
                        <Alert tone="outline" icon={TriangleAlert}>
                            {t`Автори не бачать шаблонів із невідомими полями. Виправте назви полів у файлі й завантажте його ще раз або додайте такі поля до виду документа.`}
                        </Alert>
                    )}
                    {templates.data && (
                        <DataGrid
                            columns={columns}
                            rows={templates.data}
                            rowKey={(template) => template.id}
                            caption={t`Шаблони документів`}
                            emptyIcon={FileText}
                            emptyTitle={t`Шаблонів ще немає`}
                            emptyText={t`Додайте файл DOCX із полями в подвійних фігурних дужках.`}
                            pageParam="templates"
                        />
                    )}
                    <div>
                        <Button variant="secondary" icon={FilePlus2} disabled={!templates.data} onClick={() => setEditing(null)}>
                            {t`Додати шаблон`}
                        </Button>
                    </div>
                    <Disclosure
                        icon={Braces}
                        title={t`Поля, які можна вставити в шаблон`}
                        hint={t`Напишіть у файлі DOCX позначку разом із подвійними дужками.`}
                    >
                        <dl className={styles.fields}>
                            {fields.data?.map(({ key, label }) => (
                                <div key={key}>
                                    <dt>{`{{${key}}}`}</dt>
                                    <dd>{label}</dd>
                                </div>
                            ))}
                        </dl>
                    </Disclosure>
                </div>
            </Card>
            {editing !== undefined && (
                <TemplateDialog key={editing?.id ?? "new"} typeId={typeId} template={editing} onClose={() => setEditing(undefined)} />
            )}
        </div>
    );
}

/**
 * The name of a template with what is wrong with it: the places nothing fills in.
 * @param props The template.
 * @returns The content of the cell.
 */
function TemplateName({ template }: { readonly template: DocumentTemplateDto }) {
    const { t } = useLingui();
    const unknown = template.unknownPlaceholders.map((key) => `{{${key}}}`).join(", ");
    return (
        <>
            <span className={styles.name}>{template.name}</span>
            {unknown && (
                <span className={styles.problem}>
                    <Icon icon={TriangleAlert} size="sm" />
                    <span className={layout.truncate}>{t`Невідомі поля: ${unknown}`}</span>
                </span>
            )}
        </>
    );
}

/**
 * Props of {@link TemplateActions}.
 */
interface TemplateActionsProps {
    /** The template. */
    readonly template: DocumentTemplateDto;
    /** The template being deleted now, or null. */
    readonly deleting: string | null;
    /** Opens the window of its change. */
    readonly onEdit: () => void;
    /** Called to delete it. */
    readonly onRemove: () => void;
}

/**
 * What may be done with a template.
 * @param props The props.
 * @returns The buttons.
 */
function TemplateActions({ template, deleting, onEdit, onRemove }: TemplateActionsProps) {
    const { t } = useLingui();
    const { name } = template;
    return (
        <>
            <ButtonLink href={templateFileUrl(template.id)} download="" variant="ghost" size="sm" iconOnly icon={Download}>
                {t`Завантажити шаблон «${name}»`}
            </ButtonLink>
            <Button variant="ghost" size="sm" iconOnly icon={Pencil} disabled={deleting !== null} onClick={onEdit}>
                {t`Змінити шаблон «${name}»`}
            </Button>
            {template.canDelete && (
                <Button
                    variant="ghost"
                    size="sm"
                    iconOnly
                    icon={Trash2}
                    busy={deleting === template.id}
                    disabled={deleting !== null}
                    onClick={onRemove}
                >
                    {t`Видалити шаблон «${name}»`}
                </Button>
            )}
        </>
    );
}
