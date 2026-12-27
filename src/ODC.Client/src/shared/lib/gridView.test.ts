import { act, renderHook } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { gridParamNames, readGridView, useGridState } from "./gridView";

describe("gridParamNames", () => {
    it("gives the only grid of a page the plain names", () => {
        expect(gridParamNames()).toEqual({ page: "page", sortBy: "sortBy", descending: "descending" });
        expect(gridParamNames("page")).toEqual({ page: "page", sortBy: "sortBy", descending: "descending" });
    });

    it("gives a second grid names of its own", () => {
        expect(gridParamNames("signatures")).toEqual({
            page: "signatures",
            sortBy: "signaturesSortBy",
            descending: "signaturesDescending",
        });
    });
});

describe("readGridView", () => {
    it("starts unsorted on the first page of ten rows", () => {
        expect(readGridView(new URLSearchParams())).toEqual({ sortBy: null, descending: false, page: 1, pageSize: 10 });
    });

    it("reads the order, the page and the size", () => {
        const params = new URLSearchParams({ sortBy: "name", descending: "true", page: "3", pageSize: "50" });

        expect(readGridView(params)).toEqual({ sortBy: "name", descending: true, page: 3, pageSize: 50 });
    });

    it("reads a second grid from its own parameters and leaves the first one's alone", () => {
        const params = new URLSearchParams({
            sortBy: "name",
            descending: "true",
            page: "3",
            annulled: "2",
            annulledSortBy: "signedAt",
        });

        expect(readGridView(params, "annulled")).toEqual({ sortBy: "signedAt", descending: false, page: 2, pageSize: 10 });
    });

    it("takes a page that is no number, or below one, for the first", () => {
        expect(readGridView(new URLSearchParams({ page: "abc" })).page).toBe(1);
        expect(readGridView(new URLSearchParams({ page: "-4" })).page).toBe(1);
        expect(readGridView(new URLSearchParams({ page: "2.9" })).page).toBe(2);
    });

    it("takes an empty sort key for no order", () => {
        expect(readGridView(new URLSearchParams({ sortBy: "" })).sortBy).toBeNull();
    });
});

describe("useGridState", () => {
    it("keeps the view in the component, starting unsorted at ten rows", () => {
        const { result } = renderHook(() => useGridState());

        expect(result.current.view).toEqual({ sortBy: null, descending: false, page: 1, pageSize: 10 });

        act(() => result.current.change({ sortBy: "name", descending: true, page: 2, pageSize: 10 }));

        expect(result.current.view).toEqual({ sortBy: "name", descending: true, page: 2, pageSize: 10 });
    });

    it("takes another page size", () => {
        const { result } = renderHook(() => useGridState(20));

        expect(result.current.view.pageSize).toBe(20);
    });
});
