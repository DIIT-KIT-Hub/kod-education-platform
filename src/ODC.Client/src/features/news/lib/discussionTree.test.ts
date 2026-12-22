import { describe, expect, it } from "vitest";
import { makeComment } from "@/features/news/testing/helpers";
import { addReplies, countLoadedReplies, findPath } from "./discussionTree";

describe("addReplies", () => {
    it("puts every reply under the comment it answers, the parents of an earlier part too", () => {
        const first = makeComment({ depth: 1 });
        const thread = makeComment({ replies: [first], replyCount: 3, moreAfter: "place" });
        const answer = makeComment({ parentId: first.id, depth: 2 });
        const deeper = makeComment({ parentId: answer.id, depth: 3 });

        const whole = addReplies(thread, [answer, deeper], null);

        expect(whole.moreAfter).toBeNull();
        expect(whole.replyCount).toBe(3);
        expect(countLoadedReplies(whole)).toBe(3);
        expect(findPath([whole], deeper.id).map((comment) => comment.id)).toEqual([thread.id, first.id, answer.id, deeper.id]);
        expect(whole.replies[0]?.replyCount).toBe(2);
        // The tree in the query cache is not changed in place.
        expect(thread.replies[0]?.replies).toEqual([]);
    });

    it("keeps a deleted comment without replies until the thread is whole", () => {
        const deleted = makeComment({ depth: 1, isDeleted: true });
        const thread = makeComment({ replies: [], replyCount: 1, moreAfter: "place" });

        const part = addReplies(thread, [deleted], "next");
        expect(part.replies).toHaveLength(1);
        expect(addReplies(part, [], null).replies).toHaveLength(0);
        expect(addReplies(part, [makeComment({ parentId: deleted.id, depth: 2 })], null).replies).toHaveLength(1);
    });

    it("takes a reply once", () => {
        const reply = makeComment({ depth: 1 });
        const thread = makeComment({ replies: [reply] });

        expect(addReplies(thread, [reply], null).replies).toHaveLength(1);
    });
});

describe("findPath", () => {
    it("is empty for a comment that is not loaded", () => {
        expect(findPath([makeComment()], "missing")).toEqual([]);
    });
});
