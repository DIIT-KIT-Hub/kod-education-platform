import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type { CommentSort, MediaDto, NewsCommentDto, NewsDiscussionDto, ReactionKind } from "@/shared/api/schema";
import { shrinkImage } from "@/shared/lib/image";
import { addReplies, findPath } from "@/features/news/lib/discussionTree";

/**
 * The filters and paging of a news list (from the address).
 */
export interface NewsFilters {
    /** The code of a category. */
    readonly category?: string | undefined;
    readonly search?: string | undefined;
    readonly page: number;
    readonly pageSize: number;
    /** Drafts too (the management list). */
    readonly includeDrafts?: boolean;
    readonly sortBy?: string | undefined;
    readonly descending?: boolean;
}

/**
 * The keys of the news queries (invalidated after changes).
 */
export const newsKeys = {
    all: ["news"] as const,
    discussion: (articleId: string) => ["news", "discussion", articleId] as const,
};

/**
 * The categories of the news in their order (the server's table, named in the reader's language).
 * @returns The query.
 */
export function newsCategoriesQuery() {
    return queryOptions({
        queryKey: ["news", "categories"],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/news-categories", { signal })),
        staleTime: 60 * 60 * 1000,
    });
}

/**
 * A page of articles.
 * @param filters The filters.
 * @returns The query.
 */
export function newsListQuery(filters: NewsFilters) {
    return queryOptions({
        queryKey: ["news", "list", filters],
        queryFn: ({ signal }) =>
            unwrap(
                api.GET("/api/v1/news", {
                    signal,
                    params: {
                        query: {
                            Category: filters.category,
                            Search: filters.search,
                            Page: filters.page,
                            PageSize: filters.pageSize,
                            IncludeDrafts: filters.includeDrafts,
                            SortBy: filters.sortBy,
                            Descending: filters.descending,
                        },
                    },
                }),
            ),
        placeholderData: (previous) => previous,
    });
}

/**
 * An article by its address.
 * @param slug The URL identifier.
 * @returns The query.
 */
export function articleQuery(slug: string) {
    return queryOptions({
        queryKey: ["news", "article", slug],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/news/{slug}", { signal, params: { path: { slug } } })),
    });
}

/**
 * An article for editing.
 * @param id The article.
 * @returns The query.
 */
export function articleForEditQuery(id: string) {
    return queryOptions({
        queryKey: ["news", "edit", id],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/news/{id}", { signal, params: { path: { id } } })),
        staleTime: 0,
        // The form takes the article only when it opens: a kept copy would open with a text somebody has changed since,
        // and saving it would undo their change.
        gcTime: 0,
    });
}

/**
 * What of a discussion the reader sees.
 */
export interface DiscussionView {
    /** The page of threads. */
    readonly page: number;
    /** The order of the threads. */
    readonly sort: CommentSort;
    /** How many further parts of a long thread the reader opened, by the thread. */
    readonly parts: Readonly<Record<string, number>>;
    /** The comments that must be there (the one of a link, the reader's own reply), wherever in their threads they are. */
    readonly wanted: readonly string[];
}

/**
 * A discussion with the further parts of its long threads.
 */
export interface LoadedDiscussion extends NewsDiscussionDto {
    /** How many further parts of each thread are in the tree. */
    readonly loadedParts: Readonly<Record<string, number>>;
}

/** The most parts loaded to find a wanted comment: it may be on another page of threads. */
const maxSearchedParts = 10;

/**
 * Loads a page of the discussion, then the further parts of its long threads: the server answers only their first
 * replies. Everything is read together, so a refresh shows one state of the whole tree.
 * @param articleId The article.
 * @param view What of it is seen.
 * @param signal Cancels the calls.
 * @returns The discussion.
 */
async function loadDiscussion(articleId: string, view: DiscussionView, signal: AbortSignal): Promise<LoadedDiscussion> {
    const data = await unwrap(
        api.GET("/api/v1/news/{articleId}/discussion", {
            signal,
            params: { path: { articleId }, query: { page: view.page, pageSize: 10, sort: view.sort } },
        }),
    );
    const loadedParts: Record<string, number> = {};

    /**
     * Loads the next part of a thread.
     * @param thread The thread as loaded so far.
     * @param after Where the part begins.
     * @returns The thread with it.
     */
    async function extend(thread: NewsCommentDto, after: string): Promise<NewsCommentDto> {
        const part = await unwrap(
            api.GET("/api/v1/news/{articleId}/comments/{commentId}/replies", {
                signal,
                params: { path: { articleId, commentId: thread.id }, query: { after } },
            }),
        );
        loadedParts[thread.id] = (loadedParts[thread.id] ?? 0) + 1;
        return addReplies(thread, part.replies, part.moreAfter);
    }

    const comments = await Promise.all(
        data.comments.map(async (thread) => {
            let current = thread;
            for (let left = view.parts[thread.id] ?? 0; left > 0 && current.moreAfter !== null; left--) {
                current = await extend(current, current.moreAfter);
            }

            return current;
        }),
    );

    let searched = 0;
    for (const id of view.wanted) {
        for (let index = 0; index < comments.length && findPath(comments, id).length === 0; index++) {
            let thread = comments[index];
            while (thread && thread.moreAfter !== null && searched < maxSearchedParts && findPath([thread], id).length === 0) {
                thread = await extend(thread, thread.moreAfter);
                comments[index] = thread;
                searched++;
            }
        }
    }

    return { ...data, comments, loadedParts };
}

/**
 * The reactions to an article and one page of its comment threads.
 * @param articleId The article.
 * @param view What of it is seen.
 * @returns The query.
 */
export function discussionQuery(articleId: string, view: DiscussionView) {
    return queryOptions({
        queryKey: [...newsKeys.discussion(articleId), view],
        queryFn: ({ signal }) => loadDiscussion(articleId, view, signal),
        placeholderData: (previous) => previous,
        // No live updates: a reader returning to the tab sees what others wrote meanwhile.
        staleTime: 0,
        refetchOnWindowFocus: true,
    });
}

/**
 * The fields of an article.
 */
export interface ArticleForm {
    readonly title: string;
    readonly summary: string;
    readonly body: string;
    /** The code of the category. */
    readonly category: string;
    readonly isPinned: boolean;
    readonly publish: boolean;
    readonly removeCover: boolean;
    readonly allowComments: boolean;
}

/**
 * The changes of articles and their discussion.
 */
export const newsApi = {
    create: async (form: ArticleForm): Promise<string> => (await unwrap(api.POST("/api/v1/news", { body: form }))).id,
    update: (id: string, form: ArticleForm) => unwrap(api.PUT("/api/v1/news/{id}", { params: { path: { id } }, body: form })),
    cover: (id: string, file: File) =>
        unwrap(api.PUT("/api/v1/news/{id}/cover", { params: { path: { id } }, body: { file }, bodySerializer: toFormData })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/news/{id}", { params: { path: { id } } })),
    recordView: async (id: string): Promise<number> =>
        (await unwrap(api.POST("/api/v1/news/{id}/views", { params: { path: { id } } }))).viewCount,
    react: (articleId: string, commentId: string | null, kind: ReactionKind) =>
        commentId
            ? unwrap(
                  api.POST("/api/v1/news/{articleId}/comments/{commentId}/reactions/{kind}", {
                      params: { path: { articleId, commentId, kind } },
                  }),
              )
            : unwrap(api.POST("/api/v1/news/{articleId}/reactions/{kind}", { params: { path: { articleId, kind } } })),
    comment: (articleId: string, parentId: string | null, body: string) =>
        unwrap(api.POST("/api/v1/news/{articleId}/comments", { params: { path: { articleId } }, body: { body, parentId } })),
    editComment: (articleId: string, commentId: string, body: string) =>
        unwrap(api.PUT("/api/v1/news/{articleId}/comments/{commentId}", { params: { path: { articleId, commentId } }, body: { body } })),
    deleteComment: (articleId: string, commentId: string) =>
        unwrap(api.DELETE("/api/v1/news/{articleId}/comments/{commentId}", { params: { path: { articleId, commentId } } })),
};

/**
 * Uploads an image of an article text (a large photo is shrunk first; the server stores AVIF).
 * @param file The image.
 * @returns The stored image.
 */
export async function uploadImage(file: File): Promise<MediaDto> {
    const shrunk = await shrinkImage(file, 2400);
    return unwrap(api.POST("/api/v1/media", { body: { file: shrunk }, bodySerializer: toFormData }));
}
