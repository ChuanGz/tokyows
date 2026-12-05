import { describe, expect, it } from "vitest";
import { CameraDirector } from "../../scene/cameraDirector";

describe("CameraDirector", () => {
  it("prioritizes human gates and urgent alerts over handoffs and active agents", () => {
    const director = new CameraDirector(false, 2_000, "cinematic");
    director.pushCue({ id: "agent", kind: "active-agent", targetId: "kai", createdAtMs: 100, expiresAtMs: 10_000 });
    director.pushCue({ id: "handoff", kind: "handoff", targetId: "rei", createdAtMs: 200, expiresAtMs: 10_000 });
    director.pushCue({ id: "gate", kind: "human-gate", targetId: "gate-design", createdAtMs: 300, expiresAtMs: 10_000 });

    const decision = director.resolve(500);
    expect(decision.targetId).toBe("gate-design");
    expect(decision.priority).toBe(0);
  });

  it("supports follow mode for a specific agent", () => {
    const director = new CameraDirector(false, 2_000, "cinematic");
    director.setMode("follow", "sora");

    const decision = director.resolve(1_000);
    expect(decision.mode).toBe("follow");
    expect(decision.targetId).toBe("sora");
  });

  it("forces static manual overview when prefers-reduced-motion is enabled", () => {
    const director = new CameraDirector(true, 2_000, "cinematic");
    director.pushCue({ id: "alert", kind: "urgent-alert", targetId: "alert-1", createdAtMs: 100, expiresAtMs: 10_000 });
    director.setMode("follow", "kai");

    expect(director.getMode()).toBe("manual");
    const decision = director.resolve(500);
    expect(decision.mode).toBe("manual");
    expect(decision.targetId).toBe("overview");
  });
});
