import type { ResolutionDto } from "@/shared/api/schema";

/**
 * The resolutions that stand under none: the tree of a document is paged by them, so a resolution is never parted from
 * those handed on from it.
 * @param items Every resolution of the document the reader sees.
 * @returns The first level, in the order of the list.
 */
export function rootsOf(items: readonly ResolutionDto[]): readonly ResolutionDto[] {
    return items.filter((item) => item.parentId === null);
}

/**
 * On which page of the first level a resolution is found, whatever its own level.
 * @param items Every resolution of the document the reader sees.
 * @param id The resolution.
 * @param pageSize How many of the first level a page holds.
 * @returns The 1-based page, or null for a resolution that is not here.
 */
export function pageOfResolution(items: readonly ResolutionDto[], id: string, pageSize: number): number | null {
    let found = items.find((item) => item.id === id);
    // Each step goes a level up, so it ends within the list even if the list were wrong.
    for (let step = 0; found?.parentId && step < items.length; step++) {
        const above = found.parentId;
        found = items.find((item) => item.id === above);
    }

    const place = found ? rootsOf(items).indexOf(found) : -1;
    return place < 0 ? null : Math.floor(place / pageSize) + 1;
}

/**
 * The resolutions of a page: some of the first level with everything that stands under them.
 * @param items Every resolution of the document the reader sees.
 * @param roots Those of the first level on the page.
 * @returns The resolutions, in the order of the list.
 */
export function branchesOf(items: readonly ResolutionDto[], roots: readonly ResolutionDto[]): readonly ResolutionDto[] {
    const kept = new Set(roots.map((root) => root.id));
    let size = 0;
    while (size !== kept.size) {
        size = kept.size;
        for (const item of items) {
            if (item.parentId && kept.has(item.parentId)) {
                kept.add(item.id);
            }
        }
    }

    return items.filter((item) => kept.has(item.id));
}
