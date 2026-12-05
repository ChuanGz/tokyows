import * as THREE from "three";
import { OrbitControls } from "three/addons/controls/OrbitControls.js";
import { CSS2DRenderer } from "three/addons/renderers/CSS2DRenderer.js";

export interface Seat {
  position: THREE.Vector3;
  facing: number;
}

export interface OfficeScene {
  scene: THREE.Scene;
  seats(count: number, leadIndex: number): Seat[];
  focus(target?: THREE.Vector3): void;
  onFrame(callback: (seconds: number) => void): void;
  dispose(): void;
}

const deskSpacing = 3.2;
const rowGap = 4.2;

function palette() {
  const dark = window.matchMedia("(prefers-color-scheme: dark)").matches;
  return dark
    ? { background: 0x14181f, floor: 0x1d232c, desk: 0x3a4350, screen: 0x0d1117, grid: 0x2a313b }
    : { background: 0xeef1f5, floor: 0xf8f9fb, desk: 0xc9d0d9, screen: 0x2b323c, grid: 0xdde2e8 };
}

export function createOfficeScene(host: HTMLElement): OfficeScene {
  const colors = palette();
  const scene = new THREE.Scene();
  scene.background = new THREE.Color(colors.background);

  const camera = new THREE.PerspectiveCamera(40, 1, 0.1, 200);
  camera.position.set(0, 11, 14);

  const renderer = new THREE.WebGLRenderer({ antialias: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  renderer.shadowMap.enabled = true;
  host.appendChild(renderer.domElement);

  const labels = new CSS2DRenderer();
  labels.domElement.className = "labels";
  host.appendChild(labels.domElement);

  const controls = new OrbitControls(camera, labels.domElement);
  controls.target.set(0, 0.8, 0);
  controls.enableDamping = true;
  controls.maxPolarAngle = Math.PI * 0.45;
  controls.minDistance = 6;
  controls.maxDistance = 40;

  scene.add(new THREE.HemisphereLight(0xffffff, 0x8899aa, 1.6));
  const sun = new THREE.DirectionalLight(0xffffff, 1.4);
  sun.position.set(6, 14, 8);
  sun.castShadow = true;
  sun.shadow.mapSize.set(1024, 1024);
  Object.assign(sun.shadow.camera, { left: -16, right: 16, top: 16, bottom: -16 });
  scene.add(sun);

  const floor = new THREE.Mesh(new THREE.PlaneGeometry(60, 60), new THREE.MeshStandardMaterial({ color: colors.floor }));
  floor.rotation.x = -Math.PI / 2;
  floor.receiveShadow = true;
  scene.add(floor);
  const grid = new THREE.GridHelper(60, 30, colors.grid, colors.grid);
  grid.position.y = 0.001;
  scene.add(grid);

  const furniture = new THREE.Group();
  scene.add(furniture);
  const deskMaterial = new THREE.MeshStandardMaterial({ color: colors.desk });
  const screenMaterial = new THREE.MeshStandardMaterial({ color: colors.screen, emissive: 0x1a3a5c, emissiveIntensity: 0.4 });

  function addDesk(seat: Seat) {
    const desk = new THREE.Group();
    const top = new THREE.Mesh(new THREE.BoxGeometry(2.2, 0.12, 1.1), deskMaterial);
    top.position.y = 1.0;
    top.castShadow = true;
    top.receiveShadow = true;
    const legs = new THREE.Mesh(new THREE.BoxGeometry(2.0, 0.95, 0.9), deskMaterial);
    legs.position.y = 0.48;
    legs.scale.set(1, 1, 0.1);
    const screen = new THREE.Mesh(new THREE.BoxGeometry(1.1, 0.65, 0.06), screenMaterial);
    screen.position.set(0, 1.45, 0.3);
    screen.castShadow = true;
    desk.add(top, legs, screen);
    desk.position.copy(seat.position).add(new THREE.Vector3(Math.sin(seat.facing), 0, Math.cos(seat.facing)).multiplyScalar(0.9));
    desk.rotation.y = seat.facing;
    furniture.add(desk);
  }

  let laidOut = -1;
  function seats(count: number, leadIndex: number): Seat[] {
    const engineers = count - (leadIndex >= 0 ? 1 : 0);
    const perRow = Math.max(1, Math.ceil(engineers / 2));
    const result: Seat[] = [];
    let placed = 0;
    for (let index = 0; index < count; index++) {
      if (index === leadIndex) {
        result.push({ position: new THREE.Vector3(0, 0, rowGap + 1.5), facing: Math.PI });
        continue;
      }
      const row = Math.floor(placed / perRow);
      const inRow = placed % perRow;
      const rowCount = Math.min(perRow, engineers - row * perRow);
      const x = (inRow - (rowCount - 1) / 2) * deskSpacing;
      result.push({ position: new THREE.Vector3(x, 0, row === 0 ? -rowGap / 2 : rowGap / 2 - 0.4), facing: Math.PI });
      placed++;
    }
    if (laidOut !== count) {
      furniture.clear();
      result.forEach(addDesk);
      laidOut = count;
    }
    return result;
  }

  function resize() {
    const { clientWidth: width, clientHeight: height } = host;
    camera.aspect = width / Math.max(1, height);
    camera.updateProjectionMatrix();
    renderer.setSize(width, height);
    labels.setSize(width, height);
  }
  const observer = new ResizeObserver(resize);
  observer.observe(host);
  resize();

  const callbacks: ((seconds: number) => void)[] = [];
  const timer = new THREE.Timer();
  renderer.setAnimationLoop((timestamp) => {
    timer.update(timestamp);
    const seconds = timer.getElapsed();
    callbacks.forEach((callback) => { callback(seconds); });
    controls.update();
    renderer.render(scene, camera);
    labels.render(scene, camera);
  });

  return {
    scene,
    seats,
    focus(target?: THREE.Vector3) {
      if (!target) {
        controls.target.set(0, 0.8, 0);
        camera.position.set(0, 11, 14);
        return;
      }

      controls.target.set(target.x, 1.1, target.z);
      camera.position.set(target.x, 5.5, target.z + 6.5);
    },
    onFrame: (callback) => callbacks.push(callback),
    dispose() {
      renderer.setAnimationLoop(null);
      observer.disconnect();
      controls.dispose();
      renderer.dispose();
    },
  };
}
