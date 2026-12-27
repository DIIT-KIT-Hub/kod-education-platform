import { useLingui } from "@lingui/react/macro";
import { Link } from "react-router";
import type { AppealDto, AppealRefDto } from "@/shared/api/schema";
import {
    appealKindNames,
    appealOutcomeNames,
    appealReturnReasonNames,
    appealSetAsideReasonNames,
    appealWayNames,
    requestExtensionGroundNames,
} from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PersonName } from "@/shared/ui/PersonName";
import { isOpen, lateDeparture, phoneLinkOf } from "@/features/appeals/lib/appeals";
import { ApplicantLabel } from "./ApplicantLabel";
import styles from "./appeals.module.css";
import { DeadlineNote } from "./DeadlineNote";

/**
 * Props of the cards of an appeal.
 */
export interface AppealCardProps {
    /** The appeal. */
    readonly appeal: AppealDto;
}

/**
 * What an appeal is: how it came, who works on it and how the work ended.
 * @param props The props.
 * @returns The card.
 */
export function AppealFacts({ appeal }: AppealCardProps) {
    const { t } = useLingui();
    const { executor, forwardedNumber, isInTime, previousAppeal, setAside, return: returning } = appeal;
    const late = lateDeparture(appeal);
    const noticeDay = appeal.rights.extensionNoticeBy && formatDay(appeal.rights.extensionNoticeBy);
    const returnDay = returning && formatDay(returning.returnedOn ?? returning.returnBy);
    const returnText = returning && [returnDay, t(appealReturnReasonNames[returning.reason])].join(", ");
    const isReturned = returning !== null && returning.returnedOn !== null;
    const returned = late === "returned" ? t`Повернуто із запізненням` : t({ message: "Повернуто заявнику", context: "appeal" });
    const inTime = isInTime ? t`Вчасно` : t`Із запізненням`;
    const received = appeal.receivedAt ? formatDateTime(appeal.receivedAt) : formatDay(appeal.receivedOn);
    const letter = forwardedNumber ? t`№ ${forwardedNumber}` : null;
    return (
        <Card title={t`Відомості`}>
            <DescriptionList
                items={[
                    [t`Індекс`, <span className={layout.mono}>{appeal.index}</span>],
                    [t`Вид звернення`, t(appealKindNames[appeal.kind])],
                    [t({ message: "Тема", context: "appeal" }), appeal.topic?.name],
                    [t`Спосіб надходження`, t(appealWayNames[appeal.way])],
                    [t`Хто переслав`, appeal.forwardedBy && [appeal.forwardedBy, letter].filter(Boolean).join(", ")],
                    [t`Надійшло`, received],
                    [t`Зареєстровано`, [formatDay(appeal.registeredOn), appeal.registeredBy.fullName].filter(Boolean).join(", ")],
                    [t`Підрозділ реєстрації`, appeal.registrationUnit.name],
                    [t`Відповідальний підрозділ`, appeal.responsibleUnit.name],
                    [t`Виконавець`, executor && <PersonName name={executor.fullName} photoId={executor.photoId} />],
                    [t`Попереднє звернення`, previousAppeal && <PreviousLink id={previousAppeal.id} index={previousAppeal.index} />],
                    [t`Строк розгляду`, <Deadline appeal={appeal} />],
                    [t`Повідомити про продовження`, noticeDay && t`до ${noticeDay}, письмово`],
                    [t`Підстава продовження`, appeal.extensionGround && t(requestExtensionGroundNames[appeal.extensionGround])],
                    [t`Хто вирішив продовжити`, appeal.extensionDecidedBy],
                    [t`Заявника повідомлено про продовження`, appeal.informedOn && formatDay(appeal.informedOn)],
                    [t`Повернути до`, !isReturned && isOpen(appeal) ? returnText : null],
                    [returned, isReturned ? returnText : null],
                    [
                        late === "redirected" ? t`Переслано із запізненням` : t`Переслано`,
                        appeal.redirectedTo &&
                            [appeal.redirectedTo, appeal.redirectedOn && formatDay(appeal.redirectedOn)].filter(Boolean).join(", "),
                    ],
                    [t`Заявника повідомлено про пересилання`, appeal.redirectInformedOn && formatDay(appeal.redirectInformedOn)],
                    [t`Чому не розглядається`, setAside && t(appealSetAsideReasonNames[setAside.reason])],
                    [t`Хто вирішив не розглядати`, setAside?.decidedBy],
                    [t`День рішення`, setAside?.decidedOn && formatDay(setAside.decidedOn)],
                    [t`Заявника повідомлено про рішення`, setAside?.informedOn && formatDay(setAside.informedOn)],
                    [t`Відповідь надано`, appeal.answeredOn && formatDay(appeal.answeredOn)],
                    [t`Дотримання строку`, isInTime === null ? null : inTime],
                    [t`Підсумок розгляду`, appeal.outcome && t(appealOutcomeNames[appeal.outcome])],
                    [t`Закрито`, appeal.closedAt && formatDateTime(appeal.closedAt)],
                ]}
            />
        </Card>
    );
}

/**
 * The appeal an appeal goes on from.
 * @param props The appeal and its index.
 * @returns The link.
 */
function PreviousLink({ id, index }: AppealRefDto) {
    return (
        <Link className={layout.link} to={`/appeals/${id}`}>
            {index}
        </Link>
    );
}

/**
 * The deadline of an appeal; of one in work also the last working day before a deadline nobody works on.
 * @param props The appeal.
 * @returns The day.
 */
function Deadline({ appeal }: AppealCardProps) {
    const day = appeal.isUrgent ? formatDateTime(appeal.dueAt) : formatDay(appeal.dueOn);
    if (!isOpen(appeal) || appeal.lastWorkingDay === null) {
        return day;
    }

    return (
        <span className={layout.stackSm}>
            <span>{day}</span>
            <span className={[layout.textSm, layout.muted].join(" ")}>
                <DeadlineNote dueOn={appeal.dueOn} lastWorkingDay={appeal.lastWorkingDay} />
            </span>
        </span>
    );
}

/**
 * The applicant's phone, which a tap calls; a text that is not one number stays a text.
 * @param props The phone as it was written down.
 * @returns The link, or the text.
 */
function PhoneLink({ phone }: { readonly phone: string }) {
    const href = phoneLinkOf(phone);
    return href ? (
        <a className={[layout.link, styles.contact].join(" ")} href={href}>
            {phone}
        </a>
    ) : (
        phone
    );
}

/**
 * Who appealed and what about. Whoever may not see the applicant is told so; erased data are named as erased.
 * @param props The props.
 * @returns The card.
 */
export function AppealApplicant({ appeal }: AppealCardProps) {
    const { t } = useLingui();
    const { applicant, erasedAt } = appeal;
    const erased = erasedAt ? formatDateTime(erasedAt) : null;
    return (
        <Card
            title={t`Заявник`}
            subtitle={
                appeal.isApplicantHidden
                    ? t`Дані заявника бачать лише ті, хто працює зі зверненням, і відповідальний підрозділ.`
                    : undefined
            }
        >
            <div className={layout.stack}>
                <DescriptionList
                    items={[
                        [
                            t`ПІБ`,
                            <ApplicantLabel
                                name={applicant?.name ?? null}
                                isAnonymous={appeal.isAnonymous}
                                isErased={erasedAt !== null}
                                isHidden={appeal.isApplicantHidden}
                            />,
                        ],
                        [t`Адреса`, applicant?.address],
                        [t`Телефон`, applicant?.phone && <PhoneLink phone={applicant.phone} />],
                        [
                            t`Електронна пошта`,
                            applicant?.email && (
                                <a className={[layout.link, styles.contact].join(" ")} href={`mailto:${applicant.email}`}>
                                    {applicant.email}
                                </a>
                            ),
                        ],
                        [t`Соціальна категорія`, applicant?.socialCategory],
                        [t`Дані видалено`, erased],
                    ]}
                />
                {appeal.summary && (
                    <section className={layout.stackSm}>
                        <h3 className={styles.heading}>{t`Зміст звернення`}</h3>
                        <p className={styles.text}>{appeal.summary}</p>
                    </section>
                )}
            </div>
        </Card>
    );
}
