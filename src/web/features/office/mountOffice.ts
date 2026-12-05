import { toVisuals, visualText } from "./activity/visualState";
import type { AgentVisual, Visual } from "./activity/visualState";
import { Avatar } from "./avatars/avatar";
import { startFeed } from "./feed/engineFeed";
import type { FeedEvent, FeedSnapshot, FeedStatus } from "./feed/engineFeed";
import { CameraDirector } from "./scene/cameraDirector";
import type { CameraCueKind, CameraMode } from "./scene/cameraDirector";
import { createOfficeScene } from "./scene/officeScene";
import type { OfficeScene } from "./scene/officeScene";

const staleMs = 10_000;

const cues: Partial<Record<Visual, { kind: CameraCueKind; holdMs: number }>> = {
  waiting: { kind: "human-gate", holdMs: 10_000 },
  blocked: { kind: "urgent-alert", holdMs: 10_000 },
  "handing-off": { kind: "handoff", holdMs: 8_000 },
  working: { kind: "active-agent", holdMs: 8_000 },
};

const layout = `
  <div class="stage"></div>
  <header class="bar">
    <div><strong>TokyoWS Office</strong> <span class="muted">· live view of the Agent team (read-only)</span></div>
    <div class="bar-controls">
      <label class="muted" for="camera-mode">Camera</label>
      <select id="camera-mode" aria-label="Camera mode">
        <option value="cinematic">Cinematic</option>
        <option value="follow">Follow</option>
        <option value="manual">Manual</option>
      </select>
      <select id="camera-agent" aria-label="Agent to follow" hidden></select>
    </div>
  </header>
  <div class="banner" role="status" hidden></div>
  <ul class="roster" aria-label="Agent status" hidden></ul>
  <aside class="ticker" aria-label="Recent events"><h2>Recent events</h2><ol></ol></aside>
`;

function part<T extends Element>(root: HTMLElement, selector: string, type: new () => T): T {
  const element = root.querySelector(selector);
  if (!(element instanceof type)) throw new Error(`The Office layout has no ${selector}.`);
  return element;
}

function tryScene(stage: HTMLElement): OfficeScene | null {
  if (typeof WebGL2RenderingContext === "undefined") return null;
  try {
    return createOfficeScene(stage);
  } catch {
    return null;
  }
}

function eventItem(event: FeedEvent): HTMLLIElement {
  const item = document.createElement("li");
  const time = document.createElement("time");
  time.dateTime = event.at;
  time.textContent = new Date(event.at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
  const text = document.createElement("span");
  text.textContent = event.summary;
  text.title = `${event.actor}: ${event.summary}`;
  item.append(time, text);
  return item;
}

function rosterItem(visual: AgentVisual): HTMLLIElement {
  const item = document.createElement("li");
  const caption = visual.caption ? ` · ${visual.caption}` : "";
  item.textContent = `${visual.label}: ${visualText[visual.visual]}${caption}`;
  return item;
}

class OfficeView {
  private readonly banner: HTMLElement;
  private readonly eventList: HTMLOListElement;
  private readonly roster: HTMLUListElement;
  private readonly modeSelect: HTMLSelectElement;
  private readonly agentSelect: HTMLSelectElement;
  private readonly director: CameraDirector;
  private readonly office: OfficeScene | null;
  private readonly avatars = new Map<string, Avatar>();
  private lastSnapshot: FeedSnapshot | undefined;
  private lastFocusedTarget = "overview";

  constructor(private readonly root: HTMLElement) {
    root.innerHTML = layout;
    this.banner = part(root, ".banner", HTMLElement);
    this.eventList = part(root, ".ticker ol", HTMLOListElement);
    this.roster = part(root, ".roster", HTMLUListElement);
    this.modeSelect = part(root, "#camera-mode", HTMLSelectElement);
    this.agentSelect = part(root, "#camera-agent", HTMLSelectElement);
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    this.director = new CameraDirector(reducedMotion);
    this.office = tryScene(part(root, ".stage", HTMLElement));
    this.modeSelect.value = this.director.getMode();
    this.modeSelect.disabled = reducedMotion || !this.office;
    if (reducedMotion) this.modeSelect.title = "Locked to Manual overview because prefers-reduced-motion is enabled.";
    this.roster.hidden = this.office !== null;
    this.modeSelect.addEventListener("change", this.onModeChange);
    this.agentSelect.addEventListener("change", this.onAgentChange);
    this.office?.onFrame((seconds) => { this.avatars.forEach((avatar) => { avatar.animate(seconds); }); });
  }

  readonly render = (status: FeedStatus) => {
    if (status.kind === "connecting") {
      this.showBanner("Connecting to the engine…");
      return;
    }
    if (status.kind === "unavailable") {
      const since = status.last ? ` Showing the state from ${status.last.receivedAt.toLocaleTimeString()}.` : "";
      this.showBanner(`The engine is not reachable (${status.reason}).${since} Work continues in the engine; this view will catch up.`);
      return;
    }

    this.showBanner(null);
    this.lastSnapshot = status.snapshot;
    this.placeAgents(status.snapshot);
    this.showAgents(status.snapshot);
    this.applyCameraDecision();
    this.showEvents(status.snapshot);
  };

  readonly checkStale = () => {
    const last = this.lastSnapshot;
    if (last && Date.now() - last.receivedAt.getTime() > staleMs && this.banner.hidden) {
      this.showBanner(`No update since ${last.receivedAt.toLocaleTimeString()}. The view may be out of date.`);
    }
  };

  dispose() {
    this.modeSelect.removeEventListener("change", this.onModeChange);
    this.agentSelect.removeEventListener("change", this.onAgentChange);
    this.office?.dispose();
    this.root.replaceChildren();
  }

  private readonly onModeChange = () => {
    const mode = this.modeSelect.value as CameraMode;
    this.agentSelect.hidden = mode !== "follow";
    this.director.setMode(mode, this.agentSelect.value || undefined);
    this.refocus();
  };

  private readonly onAgentChange = () => {
    if (this.director.getMode() !== "follow") return;
    this.director.setMode("follow", this.agentSelect.value);
    this.refocus();
  };

  private showBanner(text: string | null) {
    const message = text ?? (this.office ? null : "The 3D view is unavailable. Agent status is listed below.");
    this.banner.hidden = message === null;
    this.banner.textContent = message ?? "";
  }

  private applyCameraDecision() {
    const decision = this.director.resolve(Date.now());
    if (!this.office || decision.targetId === this.lastFocusedTarget) return;
    this.lastFocusedTarget = decision.targetId;
    this.office.focus(decision.targetId === "overview" ? undefined : this.avatars.get(decision.targetId)?.root.position);
  }

  private refocus() {
    this.lastFocusedTarget = "";
    this.applyCameraDecision();
  }

  private placeTeam(scene: OfficeScene, snapshot: FeedSnapshot) {
    this.avatars.forEach((avatar) => scene.scene.remove(avatar.root));
    this.avatars.clear();
    const leadIndex = snapshot.agents.findIndex((agent) => agent.roleKey === "team-lead");
    const seats = scene.seats(snapshot.agents.length, leadIndex);
    snapshot.agents.forEach((agent, index) => {
      const avatar = new Avatar(agent.label, index === leadIndex);
      const seat = seats[index];
      if (seat) avatar.seat(seat);
      scene.scene.add(avatar.root);
      this.avatars.set(agent.id, avatar);
    });
  }

  private placeAgents(snapshot: FeedSnapshot) {
    const ids = snapshot.agents.map((agent) => agent.id).join(",");
    if (ids === this.agentIds()) return;
    if (this.office) this.placeTeam(this.office, snapshot);
    this.agentSelect.replaceChildren(...snapshot.agents.map((agent) => new Option(agent.label, agent.id)));
  }

  private agentIds(): string {
    return [...this.agentSelect.options].map((option) => option.value).join(",");
  }

  private showEvents(snapshot: FeedSnapshot) {
    const recent = snapshot.events.slice(-12).reverse();
    this.eventList.replaceChildren(...recent.map(eventItem));
    if (recent.length > 0) return;
    const empty = document.createElement("li");
    empty.className = "muted";
    empty.textContent = "No active runs.";
    this.eventList.append(empty);
  }

  private cue(agentId: string, visual: Visual, now: number) {
    const choice = cues[visual];
    if (choice) this.director.pushCue({ id: `agent:${agentId}`, kind: choice.kind, targetId: agentId, createdAtMs: now, expiresAtMs: now + choice.holdMs });
  }

  private showAgents(snapshot: FeedSnapshot) {
    const visuals = toVisuals(snapshot);
    const byLabel = new Map(visuals.map((visual) => [visual.label, visual]));
    const now = Date.now();
    for (const agent of snapshot.agents) {
      const visual = byLabel.get(agent.label);
      if (!visual) continue;
      this.avatars.get(agent.id)?.show(visual);
      this.cue(agent.id, visual.visual, now);
    }
    this.roster.replaceChildren(...visuals.map(rosterItem));
  }
}

export function mountOffice(root: HTMLElement): () => void {
  const view = new OfficeView(root);
  view.render({ kind: "connecting" });
  const stopFeed = startFeed(view.render);
  const staleTimer = window.setInterval(view.checkStale, 2000);
  return () => {
    stopFeed();
    window.clearInterval(staleTimer);
    view.dispose();
  };
}
