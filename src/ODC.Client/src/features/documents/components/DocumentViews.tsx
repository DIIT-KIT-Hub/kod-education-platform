import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import type { DocumentViewDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Disclosure } from "@/shared/ui/Disclosure";
import { PersonName } from "@/shared/ui/PersonName";
import { documentViewsQuery } from "@/features/documents/api/documentCardApi";
import styles from "./DocumentCard.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * Who opened a document and who of its route has not yet. Only its author and whoever manages it are told; for anyone
 * else, and while nobody could open it, nothing is shown.
 * @param props The document.
 * @returns The card, or nothing.
 */
export function DocumentViews({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const views = useQuery(documentViewsQuery(documentId)).data;
    if (!views || views.totalCount + views.notOpened.length === 0) {
        return null;
    }

    const listed = views.people.length;
    const total = views.totalCount;
    return (
        <Card title={t`Перегляди`} subtitle={t`Бачите лише Ви та ті, хто керує документами. Перегляди автора не враховано.`}>
            {listed === 0 && <p className={layout.muted}>{t`Документ ще ніхто не відкривав.`}</p>}
            {listed > 0 && (
                <Disclosure title={t`Хто відкривав`} count={total} open={total <= 5}>
                    <PagedItems items={views.people}>
                        {(shown) => (
                            <ul className={styles.people}>
                                {shown.map((view) => (
                                    <Viewer key={view.person.id} view={view} />
                                ))}
                            </ul>
                        )}
                    </PagedItems>
                    {total > listed && (
                        <p
                            className={[layout.textSm, layout.muted].join(" ")}
                        >{t`Показано останніх, хто відкривав документ: ${listed} із ${total}.`}</p>
                    )}
                </Disclosure>
            )}
            {views.notOpened.length > 0 && (
                <Disclosure title={t`Ще не відкривали`} hint={t`Люди з маршруту`} count={views.notOpened.length}>
                    <PagedItems items={views.notOpened}>
                        {(shown) => (
                            <ul className={styles.people}>
                                {shown.map((person) => (
                                    <li key={person.id}>
                                        <PersonName name={person.fullName} photoId={person.photoId} />
                                    </li>
                                ))}
                            </ul>
                        )}
                    </PagedItems>
                </Disclosure>
            )}
        </Card>
    );
}

/**
 * A person who opened the document, with the moments.
 * @param props The view.
 * @returns The row.
 */
function Viewer({ view }: { readonly view: DocumentViewDto }) {
    const { t } = useLingui();
    const first = formatDateTime(view.firstViewedAt);
    const last = formatDateTime(view.lastViewedAt);
    const file = formatDateTime(view.lastDownloadedAt);
    return (
        <li className={styles.viewer}>
            <PersonName name={view.person.fullName} photoId={view.person.photoId} meta={view.position} />
            <span className={styles.moments}>
                {view.firstViewedAt && <span>{t`Уперше: ${first}`}</span>}
                {view.viewCount > 1 && <span>{t`Востаннє: ${last}`}</span>}
                {view.lastDownloadedAt && <span>{t`Відкрито або завантажено файл: ${file}`}</span>}
            </span>
        </li>
    );
}
