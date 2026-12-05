import * as THREE from "three";
import { CSS2DObject } from "three/addons/renderers/CSS2DRenderer.js";
import { type AgentVisual, type Visual, visualText } from "../activity/visualState";
import type { Seat } from "../scene/officeScene";

const tone: Record<Visual, { css: string; icon: string; color: number }> = {
  idle: { css: "neutral", icon: "○", color: 0x9c9c9c },
  working: { css: "accent", icon: "●", color: 0x338ced },
  "handing-off": { css: "good", icon: "→", color: 0x0aac23 },
  advising: { css: "accent", icon: "✎", color: 0x338ced },
  waiting: { css: "warning", icon: "⏸", color: 0xfbb315 },
  struggling: { css: "serious", icon: "↻", color: 0xf18a59 },
  blocked: { css: "critical", icon: "■", color: 0xdc3c3d },
};

export class Avatar {
  readonly root = new THREE.Group();
  private readonly body: THREE.Mesh<THREE.CapsuleGeometry, THREE.MeshStandardMaterial>;
  private readonly head: THREE.Mesh;
  private readonly halo: THREE.Mesh<THREE.TorusGeometry, THREE.MeshBasicMaterial>;
  private readonly status: HTMLElement;
  private readonly caption: HTMLElement;
  private visual: Visual = "idle";
  private readonly phase = Math.random() * Math.PI * 2;

  constructor(label: string, private readonly isLead: boolean) {
    this.body = new THREE.Mesh(new THREE.CapsuleGeometry(0.32, 0.7, 4, 12), new THREE.MeshStandardMaterial({ color: isLead ? 0x6b5bd2 : 0x5b708a }));
    this.body.position.y = 0.75;
    this.body.castShadow = true;
    this.head = new THREE.Mesh(new THREE.SphereGeometry(0.26, 20, 16), new THREE.MeshStandardMaterial({ color: 0xe8c9a8 }));
    this.head.position.y = 1.62;
    this.head.castShadow = true;
    this.halo = new THREE.Mesh(new THREE.TorusGeometry(0.5, 0.05, 8, 32), new THREE.MeshBasicMaterial({ color: tone.idle.color }));
    this.halo.rotation.x = Math.PI / 2;
    this.halo.position.y = 0.04;
    this.root.add(this.body, this.head, this.halo);

    const card = document.createElement("div");
    card.className = "agent-label";
    const name = document.createElement("div");
    name.className = "agent-name";
    name.textContent = label;
    this.status = document.createElement("div");
    this.status.className = "agent-status";
    this.caption = document.createElement("div");
    this.caption.className = "agent-caption";
    card.append(name, this.status, this.caption);
    const anchor = new CSS2DObject(card);
    anchor.position.set(0, 2.35, 0);
    this.root.add(anchor);
    this.show({ label, roleKey: "", visual: "idle", caption: "" });
  }

  seat(seat: Seat) {
    this.root.position.copy(seat.position);
    this.root.rotation.y = seat.facing;
  }

  show(visual: AgentVisual) {
    this.visual = visual.visual;
    const look = tone[visual.visual];
    this.status.className = `agent-status tone-${look.css}`;
    this.status.textContent = `${look.icon} ${visualText[visual.visual]}`;
    this.caption.textContent = visual.caption;
    this.caption.hidden = visual.caption.length === 0;
    this.halo.material.color.setHex(look.color);
    this.halo.visible = visual.visual !== "idle" || this.isLead;
  }

  animate(seconds: number) {
    const t = seconds + this.phase;
    let bob = 0;
    let sway = 0;
    let lean = 0;
    switch (this.visual) {
      case "working":
      case "advising":
        bob = Math.abs(Math.sin(t * 6)) * 0.04;
        break;
      case "struggling":
        sway = Math.sin(t * 4) * 0.12;
        break;
      case "blocked":
        lean = 0.25;
        break;
      case "handing-off":
        bob = Math.abs(Math.sin(t * 3)) * 0.12;
        break;
      case "waiting":
        sway = Math.sin(t * 1.2) * 0.05;
        break;
      default:
        break;
    }
    this.body.position.y = 0.75 + bob;
    this.head.position.y = 1.62 + bob - lean * 0.3;
    this.body.rotation.z = sway;
    this.head.rotation.x = lean;
    this.halo.scale.setScalar(this.visual === "idle" ? 1 : 1 + Math.sin(t * 3) * 0.06);
  }
}
