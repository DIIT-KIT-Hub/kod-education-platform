import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import type {
    ApiKeyDto,
    ApiKeyEnd,
    WebhookDeliveryDto,
    WebhookDeliveryStatus,
    WebhookDisabling,
    WebhookFailure,
} from "@/shared/api/schema";
import type { BadgeTone } from "@/shared/ui/Badge";

/**
 * The events a webhook tells of, by their public names in the order of a document's life (WebhookEvents on the server).
 */
export const webhookEvents: readonly { readonly name: string; readonly title: MessageDescriptor }[] = [
    { name: "document.submitted", title: msg`Документ надіслано за маршрутом` },
    { name: "document.signed", title: msg`Підписант підписав документ` },
    { name: "document.sealed", title: msg`На документ накладено печатку організації` },
    { name: "document.approved", title: msg`Учасник погодив документ` },
    { name: "document.acknowledged", title: msg`Учасник ознайомився з документом` },
    { name: "document.completed", title: msg`Маршрут документа завершено` },
    { name: "document.acquaintance-completed", title: msg`Усі працівники ознайомилися з документом` },
    { name: "document.registered", title: msg`Документ зареєстровано в журналі` },
    { name: "document.annulled", title: msg`Документ анульовано за згодою сторін` },
    { name: "document.refused", title: msg`Учасник відмовився підписати чи погодити` },
    { name: "document.withdrawn", title: msg`Автор відкликав документ` },
];

/** The name of the test event. */
const testEvent = msg({ message: "Перевірка", context: "webhook" });

/**
 * Names an event for a person.
 * @param name Its public name.
 * @returns The title, or undefined for an event a newer server brought.
 */
export function eventTitle(name: string): MessageDescriptor | undefined {
    return name === "ping" ? testEvent : webhookEvents.find((event) => event.name === name)?.title;
}

/** How a key ended. */
export const keyEnds: Readonly<Record<ApiKeyEnd, MessageDescriptor>> = {
    Revoked: msg`Відкликано`,
    RevokedByAdministrator: msg`Відкликав адміністратор`,
    Expired: msg`Строк дії минув`,
    AccountChanged: msg`Зупинено через зміну доступу до облікового запису`,
    Restored: msg`Зупинено після відновлення кабінету з копії`,
};

/**
 * Whether a key works by its own dates.
 * @param key The key.
 * @param now The moment.
 * @returns Whether it does.
 */
export function isInForce(key: ApiKeyDto, now: Date = new Date()): boolean {
    return key.endedAt === null && new Date(key.expiresAt) > now;
}

/** Why the cabinet switched a webhook off. */
export const disablingReasons: Readonly<Record<WebhookDisabling, MessageDescriptor>> = {
    TooManyFailures: msg`Кабінет вимкнув вебхук: сервер не приймав подій багато разів поспіль. Перевірте адресу й увімкніть його знову.`,
    Gone: msg`Кабінет вимкнув вебхук: сервер відповів, що адреси більше немає (код 410). Вкажіть нову адресу й увімкніть його знову.`,
};

/** The states of a delivery. */
export const deliveryStates: Readonly<Record<WebhookDeliveryStatus, { readonly title: MessageDescriptor; readonly tone: BadgeTone }>> = {
    Pending: { title: msg`Очікує`, tone: "neutral" },
    Delivered: { title: msg`Доставлено`, tone: "outline" },
    Dead: { title: msg`Не доставлено`, tone: "danger" },
};

/** Why an attempt failed. */
const failures: Readonly<Record<WebhookFailure, MessageDescriptor>> = {
    Status: msg`Сервер не прийняв подію`,
    Timeout: msg`Сервер не відповів вчасно`,
    Connection: msg`Не вдалося з'єднатися`,
    AddressRefused: msg`Адреса веде до закритої мережі`,
    SecretUnreadable: msg`Потрібен новий секрет`,
};

/**
 * Says how the last attempt of a delivery ended.
 * @param delivery The delivery.
 * @returns The reason of a failure, or undefined when there was none.
 */
export function failureOf(delivery: WebhookDeliveryDto): MessageDescriptor | undefined {
    return delivery.lastFailure === null ? undefined : failures[delivery.lastFailure];
}
