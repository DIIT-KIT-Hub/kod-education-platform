import type { SavedRouteDto, SavedRouteSignerDto, SignatureProfileDto, SigningMode, UserLookupItemDto } from "@/shared/api/schema";
import { matchesWords } from "@/shared/lib/pagedList";
import { asLevel, effectivePackaging, routeFormats } from "@/shared/signing/formats";

/** The longest name of a saved route (matches SavedRoute.NameMaxLength). */
export const maxRouteNameLength = 100;

/**
 * What a route holds, in a document's form or in the form of the saved route.
 */
export interface RouteDraft {
    /** The signers in signing order. */
    readonly signers: readonly UserLookupItemDto[];
    /** The signing order mode. */
    readonly mode: SigningMode;
    /** The signature every signer makes; null leaves it to the type of the file. */
    readonly signature: SignatureProfileDto | null;
}

/**
 * The people of a saved route who may sign now, as the form of a document keeps them.
 * @param route The saved route.
 * @returns The signers in signing order.
 */
export function signersOf(route: SavedRouteDto): UserLookupItemDto[] {
    return route.signers
        .filter((signer) => signer.canSign)
        .map(({ id, fullName, email, position, photoId }) => ({ id, fullName: fullName ?? "", email: email ?? "", position, photoId }));
}

/**
 * The people of a saved route who may not sign now (blocked, without a position in the organization any more).
 * @param route The saved route.
 * @returns The people, in the order of the route.
 */
export function missingOf(route: SavedRouteDto): SavedRouteSignerDto[] {
    return route.signers.filter((signer) => !signer.canSign);
}

/**
 * The signature a route makes with a file: the saved choice where the file allows it, else the one of its type (a PDF
 * stays a PDF, anything else gets CAdES).
 * @param saved The saved choice, or null.
 * @param pdf Whether the document is a PDF.
 * @returns The signature.
 */
export function signatureFor(saved: SignatureProfileDto | null, pdf: boolean): SignatureProfileDto {
    if (saved && routeFormats(pdf).includes(saved.format)) {
        return saved;
    }

    const format = pdf ? "PAdES" : "CAdES";
    return { format, packaging: effectivePackaging(format, "Enveloped"), level: asLevel(format, null) };
}

/**
 * Whether two signatures are the same choice.
 * @param one A signature.
 * @param other Another one.
 * @returns True for equal ones.
 */
export function sameSignature(one: SignatureProfileDto, other: SignatureProfileDto): boolean {
    return one.format === other.format && one.packaging === other.packaging && one.level === other.level;
}

/**
 * The signature to keep with a route saved from a document: nothing when it is the usual one of the file's type, so the
 * route suits files of any type.
 * @param chosen The signature of the document's form.
 * @param pdf Whether the document is a PDF.
 * @param source The saved route the form was filled from; its choice stays while the form still follows it.
 * @returns The choice, or null for the usual one.
 */
export function signatureToSave(chosen: SignatureProfileDto, pdf: boolean, source: SavedRouteDto | null): SignatureProfileDto | null {
    if (source && sameSignature(chosen, signatureFor(source.signature, pdf))) {
        return source.signature;
    }

    // A route an earlier version set to XAdES or ASiC-S keeps that format only in its document.
    return sameSignature(chosen, signatureFor(null, pdf)) || !routeFormats(pdf).includes(chosen.format) ? null : chosen;
}

/**
 * Whether the form of a document still holds a saved route unchanged.
 * @param route The saved route.
 * @param signers The signers of the form.
 * @param mode The signing order mode of the form.
 * @param signature The signature of the form.
 * @param pdf Whether the document is a PDF.
 * @returns True while nothing differs (a person the route names but the form lacks is a difference).
 */
export function followsRoute(
    route: SavedRouteDto,
    signers: readonly UserLookupItemDto[],
    mode: SigningMode,
    signature: SignatureProfileDto,
    pdf: boolean,
): boolean {
    return (
        route.signingMode === mode &&
        route.signers.length === signers.length &&
        route.signers.every((signer, index) => signer.id === signers[index]?.id) &&
        sameSignature(signature, signatureFor(route.signature, pdf))
    );
}

/**
 * Finds saved routes by their name or by the people on them.
 * @param routes The routes.
 * @param term What was typed.
 * @returns The routes found, in their order.
 */
export function findRoutes(routes: readonly SavedRouteDto[], term: string): readonly SavedRouteDto[] {
    return term
        ? routes.filter((route) => matchesWords([route.name, ...route.signers.map((signer) => signer.fullName ?? "")].join(" "), term))
        : routes;
}

/** How many routes stand in the form of a document itself; the others are in the dialog. */
export const quickRoutes = 4;

/**
 * The routes that stand in the form of a document: the base ones of the organization and the person's own, two of each
 * at least where there are that many, so neither hides the other.
 * @param routes The routes.
 * @returns The first routes of both kinds.
 */
export function quickOf(routes: readonly SavedRouteDto[]): { readonly base: SavedRouteDto[]; readonly own: SavedRouteDto[] } {
    const base = routes.filter((route) => route.isShared);
    const own = routes.filter((route) => !route.isShared);
    const half = quickRoutes / 2;
    const taken = base.slice(0, Math.max(half, quickRoutes - own.length));
    return { base: taken, own: own.slice(0, quickRoutes - taken.length) };
}

/**
 * The route a name already belongs to where it would be saved: names are unique among one's own routes and among the
 * base ones of the organization, whatever their case.
 * @param routes The routes.
 * @param name The typed name.
 * @param shared Whether the route is saved as a base one of the organization.
 * @returns The route, or undefined.
 */
export function routeNamed(routes: readonly SavedRouteDto[], name: string, shared: boolean): SavedRouteDto | undefined {
    const wanted = name.trim().toLocaleLowerCase("uk");
    return routes.find((route) => route.isShared === shared && route.name.toLocaleLowerCase("uk") === wanted);
}

/**
 * A name short enough to stand under a photo: the last name with the initial of the first one.
 * @param fullName The full name, the last name first.
 * @returns The short name.
 */
export function shortName(fullName: string): string {
    const [last = "", first] = fullName.split(" ").filter(Boolean);
    return first ? `${last} ${first.charAt(0)}.` : last;
}
