import { describe, expect, it } from "vitest";
import { makeResolution } from "@/features/documents/testing/resolutions";
import { branchesOf, pageOfResolution, rootsOf } from "./resolutionTree";

/** Two of the first level; one handed on twice, the lower ones listed first. */
const tree = [
    makeResolution({ id: "grandchild", parentId: "child", level: 2 }),
    makeResolution({ id: "child", parentId: "second", level: 1 }),
    makeResolution({ id: "first" }),
    makeResolution({ id: "second" }),
];

describe("the tree of resolutions", () => {
    it("keeps with a resolution everything handed on from it", () => {
        const roots = rootsOf(tree);
        expect(roots.map(({ id }) => id)).toEqual(["first", "second"]);
        expect(branchesOf(tree, roots.slice(1)).map(({ id }) => id)).toEqual(["grandchild", "child", "second"]);
        expect(branchesOf(tree, roots.slice(0, 1)).map(({ id }) => id)).toEqual(["first"]);
    });

    it("finds the page by the first level above", () => {
        expect(pageOfResolution(tree, "grandchild", 1)).toBe(2);
        expect(pageOfResolution(tree, "first", 1)).toBe(1);
        expect(pageOfResolution(tree, "gone", 1)).toBeNull();
    });
});
