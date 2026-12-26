import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Braces, Download, FilePlus2, Pencil, Trash2, TriangleAlert } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentTemplateDto } from "@/shared/api/schema";
import { formatDate, formatFileSize } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Disclosure } from "@/shared/ui/Disclosure";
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

    return (
        <div className={styles.section}>
            <Card
                title={t`Шаблони документів`}
                subtitle={t`Автор обирає шаблон, заповнює поля, а кабінет створює готовий файл. Зміни шаблонів діють одразу.`}
            >
                <div className={layout.stack}>
                    {templates.isPending && <SkeletonText lines={2} />}
                    {templates.data?.length === 0 && (
                        <p className={layout.muted}>{t`Шаблонів ще немає. Додайте файл DOCX із полями в подвійних фігурних дужках.`}</p>
                    )}
                    {templates.data && templates.data.length > 0 && (
                        <ul className={styles.list}>
                            {templates.data.map((template) => {
                                const { name, unknownPlaceholders } = template;
                                const unknown = unknownPlaceholders.map((key) => `{{${key}}}`).join(", ");
                                const uploaded = formatDate(template.uploadedAt);
                                const person = template.uploadedBy;
                                return (
                                    <li key={template.id} className={styles.template}>
                                        <div className={styles.row}>
                                            <div className={styles.text}>
                                                <span className={styles.name}>{name}</span>
                                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                                    {template.fileName} · {formatFileSize(template.fileSize)} ·{" "}
                                                    {t`завантажено ${uploaded}, ${person}`}
                                                </span>
                                            </div>
                                            {!template.isActive && <Badge tone="dashed">{t`Неактивний`}</Badge>}
                                            <div className={layout.cluster}>
                                                <ButtonLink
                                                    href={templateFileUrl(template.id)}
                                                    download=""
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={Download}
                                                >
                                                    {t`Завантажити шаблон «${name}»`}
                                                </ButtonLink>
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={Pencil}
                                                    disabled={deleting !== null}
                                                    onClick={() => setEditing(template)}
                                                >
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
                                                        onClick={() => void remove(template)}
                                                    >
                                                        {t`Видалити шаблон «${name}»`}
                                                    </Button>
                                                )}
                                            </div>
                                        </div>
                                        {unknown && (
                                            <Alert tone="danger" icon={TriangleAlert} title={t`Невідомі поля: ${unknown}`}>
                                                {t`Автори не бачать цього шаблону. Виправте назви полів у файлі й завантажте його ще раз або додайте такі поля до виду документа.`}
                                            </Alert>
                                        )}
                                    </li>
                                );
                            })}
                        </ul>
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
