import type { NewsCommentDto } from "@/shared/api/schema";

/**
 * Finds a comment anywhere in the threads with the comments it stands under.
 * @param comments The threads.
 * @param id The comment.
 * @returns The comments from the start of the thread down to the comment itself; empty when it is not there.
 */
export function findPath(comments: readonly NewsCommentDto[], id: string): readonly NewsCommentDto[] {
    for (const comment of comments) {
        if (comment.id === id) {
            return [comment];
        }

        const below = findPath(comment.replies, id);
        if (below.length > 0) {
            return [comment, ...below];
        }
    }

    return [];
}

/**
 * Counts the replies of a branch that are loaded (deleted ones excluded, as in the server's numbers).
 * @param comment The start of the branch.
 * @returns The number.
 */
export function countLoadedReplies(comment: NewsCommentDto): number {
    return comment.replies.reduce((sum, reply) => sum + (reply.isDeleted ? 0 : 1) + countLoadedReplies(reply), 0);
}

/**
 * Puts the next part of a long thread into its tree: every reply under the comment it answers.
 * @param thread The thread with the replies loaded before.
 * @param replies The next replies, in the order they were written.
 * @param moreAfter Where the part after them begins; null when the thread is whole now.
 * @returns The thread.
 */
export function addReplies(thread: NewsCommentDto, replies: readonly NewsCommentDto[], moreAfter: string | null): NewsCommentDto {
    const nodes = new Map<string, NewsCommentDto>();
    const root = copy(thread, nodes);
    for (const reply of replies) {
        if (!nodes.has(reply.id)) {
            const node = { ...reply, replies: [] };
            nodes.set(reply.id, node);
            (nodes.get(reply.parentId ?? thread.id) ?? root).replies.push(node);
        }
    }

    // The server counted the replies of the whole thread; those of its branches are known as far as they are loaded.
    return { ...settle(root, moreAfter === null), replyCount: thread.replyCount, moreAfter };
}

/**
 * Copies a branch and remembers its comments by their identifiers.
 * @param comment The start of the branch.
 * @param nodes The copies by their identifiers.
 * @returns The copy.
 */
function copy(comment: NewsCommentDto, nodes: Map<string, NewsCommentDto>): NewsCommentDto {
    const node = { ...comment, replies: comment.replies.map((reply) => copy(reply, nodes)) };
    nodes.set(node.id, node);
    return node;
}

/**
 * Counts the replies of every branch again and, once the thread is whole, drops the deleted comments nobody answered
 * (their replies might have been in the next part until then).
 * @param comment The start of the branch.
 * @param whole Whether the thread is loaded to its end.
 * @returns The branch.
 */
function settle(comment: NewsCommentDto, whole: boolean): NewsCommentDto {
    const replies = comment.replies
        .map((reply) => settle(reply, whole))
        .filter((reply) => !whole || !reply.isDeleted || reply.replies.length > 0);
    return { ...comment, replies, replyCount: replies.reduce((sum, reply) => sum + reply.replyCount + (reply.isDeleted ? 0 : 1), 0) };
}
