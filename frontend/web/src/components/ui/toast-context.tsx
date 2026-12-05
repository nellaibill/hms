import { createContext, useCallback, useContext, useMemo, useRef, useState, type ReactNode } from 'react';

export type ToastVariant = 'default' | 'success' | 'error' | 'warning';

export interface ToastItem {
  id: string;
  title: string;
  description?: string;
  variant: ToastVariant;
  durationMs: number;
}

export interface ToastOptions {
  title: string;
  description?: string;
  variant?: ToastVariant;
  /** Per docs/DesignSystem.md §16, informational toasts auto-dismiss no sooner than 8s, with
   * that section's named exceptions (e.g. a "Visit recorded" toast as billing opens). */
  durationMs?: number;
}

interface ToastContextValue {
  toasts: ToastItem[];
  toast: (options: ToastOptions) => void;
  dismiss: (id: string) => void;
  pause: (id: string) => void;
  resume: (id: string) => void;
}

const ToastContext = createContext<ToastContextValue | undefined>(undefined);

let seq = 0;

const MIN_RESUME_MS = 1000;

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const timers = useRef<Map<string, ReturnType<typeof setTimeout>>>(new Map());
  // When each running timer fires, and how long each paused toast has left — so hovering pauses
  // the countdown rather than restarting it.
  const deadlines = useRef<Map<string, number>>(new Map());
  const remaining = useRef<Map<string, number>>(new Map());

  const dismiss = useCallback((id: string) => {
    const timer = timers.current.get(id);
    if (timer) clearTimeout(timer);
    timers.current.delete(id);
    deadlines.current.delete(id);
    remaining.current.delete(id);
    setToasts((prev) => prev.filter((t) => t.id !== id));
  }, []);

  const schedule = useCallback(
    (id: string, durationMs: number) => {
      const timer = setTimeout(() => dismiss(id), durationMs);
      timers.current.set(id, timer);
      deadlines.current.set(id, Date.now() + durationMs);
    },
    [dismiss],
  );

  const toast = useCallback(
    (options: ToastOptions) => {
      const id = `toast-${++seq}`;
      const durationMs = options.durationMs ?? 8000;
      const item: ToastItem = {
        id,
        title: options.title,
        description: options.description,
        variant: options.variant ?? 'default',
        durationMs,
      };
      // Cap the visible stack at 3 (docs/DesignSystem.md §16) — oldest drops off first.
      setToasts((prev) => [...prev, item].slice(-3));
      schedule(id, durationMs);
    },
    [schedule],
  );

  const pause = useCallback((id: string) => {
    const timer = timers.current.get(id);
    if (!timer) return; // already paused (hover and focus both pause)
    clearTimeout(timer);
    timers.current.delete(id);
    const deadline = deadlines.current.get(id);
    if (deadline !== undefined) remaining.current.set(id, deadline - Date.now());
  }, []);

  // Carries on with the time that was left when it was paused, not a fresh full duration, so
  // moving the mouse over a toast on the way to a button under it doesn't keep it up. A floor of
  // a second stops it vanishing the instant the pointer leaves.
  const resume = useCallback(
    (id: string) => {
      const left = remaining.current.get(id);
      if (left === undefined || timers.current.has(id)) return;
      remaining.current.delete(id);
      schedule(id, Math.max(left, MIN_RESUME_MS));
    },
    [schedule],
  );

  const value = useMemo(() => ({ toasts, toast, dismiss, pause, resume }), [toasts, toast, dismiss, pause, resume]);

  return <ToastContext.Provider value={value}>{children}</ToastContext.Provider>;
}

export function useToast() {
  const ctx = useContext(ToastContext);
  if (!ctx) throw new Error('useToast must be used within a ToastProvider');
  return ctx;
}
