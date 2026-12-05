import type { FlowDefinition, StageDefinition } from "../../../engine-client/types";

export function renumber(stages: StageDefinition[]): StageDefinition[] {
  return stages.map((stage, index) => ({ ...stage, number: index + 1, label: `${String(index + 1)} · ${stage.name}` }));
}

export function moveStage(stages: StageDefinition[], index: number, offset: -1 | 1): StageDefinition[] {
  const target = index + offset;
  if (target < 0 || target >= stages.length) return stages;
  const next = [...stages];
  const [moved] = next.splice(index, 1);
  if (!moved) return stages;
  next.splice(target, 0, moved);
  return renumber(dropForwardRework(next));
}

export function removeStage(stages: StageDefinition[], key: string): StageDefinition[] {
  return renumber(stages.filter((stage) => stage.key !== key).map((stage) => ({ ...stage, reworkTargets: stage.reworkTargets.filter((target) => target !== key) })));
}

export function addStage(stages: StageDefinition[], ownerRole: string): StageDefinition[] {
  let n = stages.length + 1;
  while (stages.some((stage) => stage.key === `stage-${String(n)}`)) n += 1;
  const stage: StageDefinition = {
    number: stages.length + 1,
    key: `stage-${String(n)}`,
    name: `Stage ${String(n)}`,
    label: "",
    ownerRole,
    assignments: {},
    outputKind: "Review",
    goal: "",
    purpose: "",
    expectedOutput: "",
    needsWorkspace: false,
    gateAfter: null,
    reworkTargets: [],
  };
  return renumber([...stages, stage]);
}

function dropForwardRework(stages: StageDefinition[]): StageDefinition[] {
  return stages.map((stage, index) => {
    const earlier = new Set(stages.slice(0, index).map((candidate) => candidate.key));
    return { ...stage, reworkTargets: stage.reworkTargets.filter((target) => earlier.has(target)) };
  });
}

export function sameFlow(a: FlowDefinition, b: FlowDefinition): boolean {
  const strip = (flow: FlowDefinition) => JSON.stringify({ ...flow, version: "", stages: flow.stages.map((stage) => ({ ...stage, label: "" })) });
  return strip(a) === strip(b);
}
