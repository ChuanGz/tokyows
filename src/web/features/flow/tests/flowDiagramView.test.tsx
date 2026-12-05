import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { StageDefinition } from "../../../engine-client/types";
import { FlowDiagram } from "../components/FlowDiagram";

function stage(number: number, key: string, change: Partial<StageDefinition> = {}): StageDefinition {
  return {
    number, key, name: key.charAt(0).toUpperCase() + key.slice(1), label: key, ownerRole: "owner", assignments: {},
    outputKind: "Analysis", goal: "", purpose: "", expectedOutput: "", needsWorkspace: false, gateAfter: null, reworkTargets: [],
    ...change,
  };
}

const stages = [
  stage(1, "analyze"),
  stage(2, "design", { gateAfter: "design-approval", reworkTargets: ["analyze"] }),
  stage(3, "implement", { ownerRole: null, assignments: { backend: "api", frontend: "ui" }, reworkTargets: ["analyze", "design"] }),
];

const paths = (container: HTMLElement) => container.querySelectorAll("path.fd-rework");
const caption = (container: HTMLElement) => container.querySelector(".fd-caption")?.textContent;
const stageButton = (name: RegExp) => screen.getByRole("button", { name });

afterEach(cleanup);

describe("FlowDiagram", () => {
  it("shows the primary track, gates, and owners without any rework paths", () => {
    const { container } = render(<FlowDiagram stages={stages} ownerOf={(role) => role.toUpperCase()} />);
    expect(paths(container)).toHaveLength(0);
    expect(screen.getByText("Design approval")).toBeTruthy();
    expect(screen.getByText("Operator confirms")).toBeTruthy();
    expect(screen.getByText("API")).toBeTruthy();
    expect(screen.getByText("Backend")).toBeTruthy();
  });

  it("reveals only the hovered stage's rework paths and explains them", () => {
    const { container } = render(<FlowDiagram stages={stages} ownerOf={(role) => role} />);
    fireEvent.pointerEnter(stageButton(/^Stage 2, Design/));
    expect(paths(container)).toHaveLength(2);
    expect(caption(container)).toBe("Design can send work back to Analyze. Can receive rework from Implement.");
    fireEvent.pointerLeave(stageButton(/^Stage 2, Design/));
    expect(paths(container)).toHaveLength(0);
  });

  it("pins a stage on click and releases it on a second click or Escape", () => {
    const { container } = render(<FlowDiagram stages={stages} ownerOf={(role) => role} />);
    const implement = stageButton(/^Stage 3, Implement/);
    fireEvent.click(implement);
    expect(implement.getAttribute("aria-pressed")).toBe("true");
    expect(paths(container)).toHaveLength(2);
    fireEvent.click(implement);
    expect(paths(container)).toHaveLength(0);
    fireEvent.click(implement);
    fireEvent.keyDown(implement, { key: "Escape" });
    expect(implement.getAttribute("aria-pressed")).toBe("false");
  });

  it("shows every rework path from the toggle", () => {
    const { container } = render(<FlowDiagram stages={stages} ownerOf={(role) => role} />);
    const toggle = screen.getByRole("button", { name: "Show rework paths" });
    fireEvent.click(toggle);
    expect(toggle.getAttribute("aria-pressed")).toBe("true");
    expect(paths(container)).toHaveLength(3);
    fireEvent.pointerEnter(stageButton(/^Stage 2, Design/));
    expect(container.querySelectorAll("path.fd-rework.is-muted")).toHaveLength(1);
  });

  it("hides the toggle when no stage can send work back", () => {
    render(<FlowDiagram stages={[stage(1, "a"), stage(2, "b")]} ownerOf={(role) => role} />);
    expect(screen.queryByRole("button", { name: /rework paths/ })).toBeNull();
    expect(screen.getByText("No stage in this flow can send work back.")).toBeTruthy();
    expect(screen.getByText("Operator confirms")).toBeTruthy();
  });
});
