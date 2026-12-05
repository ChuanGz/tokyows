import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { afterEach, describe, expect, it, vi } from "vitest";
import { usePolling } from "../usePolling";

function rejection(value: string): Error {
  return value as unknown as Error;
}

afterEach(() => { cleanup(); vi.useRealTimers(); });

describe("usePolling", () => {
  it("loads data and clears loading", async () => {
    const { result } = renderHook(() => usePolling(() => Promise.resolve(5), "k"));
    expect(result.current.loading).toBe(true);
    await waitFor(() => { expect(result.current.data).toBe(5); });
    expect(result.current.loading).toBe(false);
    expect(result.current.error).toBeUndefined();
  });

  it("reports Error messages and stringifies other failures", async () => {
    const failing = renderHook(() => usePolling(() => Promise.reject(new Error("bad")), "k"));
    await waitFor(() => { expect(failing.result.current.error).toBe("bad"); });
    const odd = renderHook(() => usePolling(() => Promise.reject(rejection("odd")), "k"));
    await waitFor(() => { expect(odd.result.current.error).toBe("odd"); });
  });

  it("polls on the interval while visible and refreshes on demand", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const load = vi.fn(() => Promise.resolve(1));
    const { result, unmount } = renderHook(() => usePolling(load, "k", 1000));
    await waitFor(() => { expect(load).toHaveBeenCalledTimes(1); });
    await act(async () => { await vi.advanceTimersByTimeAsync(1000); });
    expect(load).toHaveBeenCalledTimes(2);
    act(() => { result.current.refresh(); });
    expect(load).toHaveBeenCalledTimes(3);
    unmount();
    await vi.advanceTimersByTimeAsync(2000);
    expect(load).toHaveBeenCalledTimes(3);
  });
});
