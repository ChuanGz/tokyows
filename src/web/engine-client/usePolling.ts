import { useCallback, useEffect, useRef, useState } from "react";

export interface Polled<T> {
  data: T | undefined;
  error: string | undefined;
  loading: boolean;
  refresh: () => void;
}

export function usePolling<T>(load: () => Promise<T>, key: string, intervalMs = 3000): Polled<T> {
  const [data, setData] = useState<T>();
  const [error, setError] = useState<string>();
  const [loading, setLoading] = useState(true);
  const loadRef = useRef(load);
  useEffect(() => { loadRef.current = load; });

  const refresh = useCallback(() => {
    loadRef.current()
      .then(
        (value) => {
          setData(value);
          setError(undefined);
        },
        (reason: unknown) => { setError(reason instanceof Error ? reason.message : String(reason)); },
      )
      .finally(() => { setLoading(false); });
  }, []);

  useEffect(() => {
    setLoading(true);
    setData(undefined);
    refresh();
    const timer = window.setInterval(() => {
      if (document.visibilityState === "visible") refresh();
    }, intervalMs);
    return () => { window.clearInterval(timer); };
  }, [key, intervalMs, refresh]);

  return { data, error, loading, refresh };
}
