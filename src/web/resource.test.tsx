import { act, cleanup, renderHook, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { FeatureDisabledError } from "./api";
import { useAction, useResource } from "./resource";

afterEach(cleanup);

describe("useResource", () => {
  it("loads a value and reloads on refresh", async () => {
    let n = 0;
    const load = vi.fn(() => Promise.resolve(++n));
    const { result } = renderHook(() => useResource(load));
    expect(result.current.state.kind).toBe("loading");
    await waitFor(() => { expect(result.current.state).toEqual({ kind: "ready", value: 1 }); });
    act(() => { result.current.refresh(); });
    expect(result.current.state.kind).toBe("loading");
    await waitFor(() => { expect(result.current.state).toEqual({ kind: "ready", value: 2 }); });
  });

  it("distinguishes disabled features from errors", async () => {
    const disabled = renderHook(() => useResource(() => Promise.reject(new FeatureDisabledError())));
    await waitFor(() => { expect(disabled.result.current.state.kind).toBe("disabled"); });
    const failed = renderHook(() => useResource(() => Promise.reject(new Error("x"))));
    await waitFor(() => { expect(failed.result.current.state.kind).toBe("error"); });
  });

  it("ignores results that arrive after unmount", async () => {
    let resolve: (value: number) => void = () => undefined;
    const { result, unmount } = renderHook(() => useResource(() => new Promise<number>((done) => { resolve = done; })));
    unmount();
    resolve(1);
    await Promise.resolve();
    expect(result.current.state.kind).toBe("loading");
  });
});

describe("useAction", () => {
  it("runs the action and reports success", async () => {
    const onSuccess = vi.fn();
    const { result } = renderHook(() => useAction(onSuccess));
    await act(async () => { await result.current.submit(() => Promise.resolve()); });
    expect(onSuccess).toHaveBeenCalled();
    expect(result.current.busy).toBe(false);
    expect(result.current.problem).toBe("");
  });

  it("explains failures", async () => {
    const { result } = renderHook(() => useAction(vi.fn()));
    await act(async () => { await result.current.submit(() => Promise.reject(new Error("x"))); });
    expect(result.current.problem).toMatch(/Couldn’t save/);
    await act(async () => { await result.current.submit(() => Promise.reject(new FeatureDisabledError())); });
    expect(result.current.problem).toBe("This feature is turned off.");
  });

  it("drops the outcome of a superseded or unmounted action", async () => {
    const onSuccess = vi.fn();
    const { result, unmount } = renderHook(() => useAction(onSuccess));
    let finish: () => void = () => undefined;
    let pending: Promise<void> = Promise.resolve();
    act(() => { pending = result.current.submit(() => new Promise((done) => { finish = () => { done(undefined); }; })); });
    unmount();
    finish();
    await pending;
    expect(onSuccess).not.toHaveBeenCalled();
  });
});
