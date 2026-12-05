import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import type { OrthographicCamera, Scene } from "three";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import OfficeScene from "./OfficeScene";
import type { OfficeStation } from "./workbench-api";

const renderer = vi.hoisted(() => ({
  draw: vi.fn<(scene: Scene, camera: OrthographicCamera) => void>(),
  dispose: vi.fn(),
}));

vi.mock("three", async (importOriginal) => {
  const actual = await importOriginal<typeof import("three")>();
  return {
    ...actual,
    WebGLRenderer: class {
      render = renderer.draw;
      dispose = renderer.dispose;
      setPixelRatio() {}
      setSize() {}
    },
  };
});

const stations: OfficeStation[] = [
  { key: "plan", role: "Plan", assignment: "primary", state: "waiting", work: "Sample plan" },
  { key: "verification", role: "Verification", assignment: "backup", state: "blocked", work: "Sample run" },
];

beforeEach(() => {
  renderer.draw.mockClear();
  renderer.dispose.mockClear();
  vi.stubGlobal("WebGL2RenderingContext", vi.fn());
  const context = { isContextLost: () => false } as unknown as WebGL2RenderingContext;
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue(context);
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

it("builds procedural desks, rotates the camera and disposes an old scene", () => {
  const office = render(<OfficeScene stations={stations} focus="plan" angle={0} />);
  const first = renderer.draw.mock.lastCall;
  expect(first?.[0].children.filter((child) => child.type === "Group")).toHaveLength(2);

  office.rerender(<OfficeScene stations={stations} focus="verification" angle={Math.PI / 2} />);

  expect(renderer.draw.mock.lastCall?.[1].position.z).not.toBe(first?.[1].position.z);
  expect(renderer.dispose).toHaveBeenCalledTimes(1);
  office.unmount();
  expect(renderer.dispose).toHaveBeenCalledTimes(2);
});

it("shows the workstation fallback when WebGL is lost", () => {
  const office = render(<OfficeScene stations={stations} focus="plan" angle={0} />);
  const canvas = office.container.querySelector("canvas");
  if (!canvas) throw new Error("Expected a canvas.");

  fireEvent(canvas, new Event("webglcontextlost", { cancelable: true }));

  expect(screen.getByRole("status").textContent).toContain("The 3D view is unavailable.");
  expect(canvas.hidden).toBe(true);
});
