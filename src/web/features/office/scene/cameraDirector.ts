export type CameraMode = "cinematic" | "follow" | "manual";

export type CameraCueKind = "human-gate" | "urgent-alert" | "handoff" | "review" | "active-agent" | "overview";

export interface CameraCue {
  id: string;
  kind: CameraCueKind;
  targetId: string;
  createdAtMs: number;
  expiresAtMs: number;
}

export interface CameraDecision {
  mode: CameraMode;
  targetId: string;
  kind: CameraCueKind;
  priority: number;
}

const PRIORITY: Record<CameraCueKind, number> = {
  "human-gate": 0,
  "urgent-alert": 0,
  handoff: 1,
  review: 1,
  "active-agent": 2,
  overview: 3,
};

export class CameraDirector {
  private mode: CameraMode;
  private followTargetId: string | null = null;
  private readonly cues = new Map<string, CameraCue>();
  private activeCueId: string | null = null;
  private activeSinceMs = 0;

  constructor(
    private readonly reducedMotion = false,
    private readonly minDwellMs = 3_000,
    initialMode: CameraMode = "cinematic",
  ) {
    this.mode = reducedMotion ? "manual" : initialMode;
  }

  getMode(): CameraMode {
    return this.reducedMotion ? "manual" : this.mode;
  }

  setMode(mode: CameraMode, followTargetId?: string): void {
    if (this.reducedMotion) {
      this.mode = "manual";
      this.followTargetId = null;
      return;
    }

    this.mode = mode;
    this.followTargetId = mode === "follow" ? (followTargetId ?? this.followTargetId) : null;
  }

  pushCue(cue: CameraCue): void {
    this.cues.set(cue.id, cue);
  }

  clearCue(id: string): void {
    this.cues.delete(id);
    if (this.activeCueId === id) {
      this.activeCueId = null;
    }
  }

  resolve(nowMs: number): CameraDecision {
    if (this.reducedMotion || this.mode === "manual") {
      return { mode: "manual", targetId: "overview", kind: "overview", priority: PRIORITY.overview };
    }

    if (this.mode === "follow" && this.followTargetId) {
      return { mode: "follow", targetId: this.followTargetId, kind: "active-agent", priority: PRIORITY["active-agent"] };
    }

    this.dropExpired(nowMs);
    const active = this.activeCueId ? this.cues.get(this.activeCueId) : undefined;
    const top = [...this.cues.values()].sort(
      (a, b) => PRIORITY[a.kind] - PRIORITY[b.kind] || b.createdAtMs - a.createdAtMs,
    )[0];

    if (!top) {
      this.activeCueId = null;
      return { mode: "cinematic", targetId: "overview", kind: "overview", priority: PRIORITY.overview };
    }

    if (active && this.holds(active, top, nowMs)) {
      return { mode: "cinematic", targetId: active.targetId, kind: active.kind, priority: PRIORITY[active.kind] };
    }

    if (this.activeCueId !== top.id) {
      this.activeCueId = top.id;
      this.activeSinceMs = nowMs;
    }

    return { mode: "cinematic", targetId: top.targetId, kind: top.kind, priority: PRIORITY[top.kind] };
  }

  private holds(active: CameraCue, top: CameraCue, nowMs: number): boolean {
    return active.id !== top.id && PRIORITY[top.kind] >= PRIORITY[active.kind] && nowMs - this.activeSinceMs < this.minDwellMs;
  }

  private dropExpired(nowMs: number): void {
    for (const [id, cue] of this.cues.entries()) {
      if (cue.expiresAtMs <= nowMs) this.clearCue(id);
    }
  }
}
