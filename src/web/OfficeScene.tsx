import { useEffect, useRef, useState } from "react";
import { AmbientLight, BoxGeometry, Color, DirectionalLight, Group, Mesh, MeshStandardMaterial,
  OrthographicCamera, Scene, WebGLRenderer } from "three";
import type { OfficeStation } from "./workbench-api";

const colors: Record<OfficeStation["state"], number> = {
  idle: 0x678274,
  waiting: 0xc99348,
  blocked: 0xaa6454,
  complete: 0x447b5d,
  closed: 0x6b7470,
};

export default function OfficeScene({ stations, focus, angle }: {
  stations: OfficeStation[]; focus: string | undefined; angle: number;
}) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const [available, setAvailable] = useState(true);

  useEffect(() => {
    const surface = canvas.current;
    if (!surface || typeof WebGL2RenderingContext === "undefined") {
      setAvailable(false);
      return;
    }

    const context = surface.getContext("webgl2");
    if (!context) {
      setAvailable(false);
      return;
    }

    const gl = context;
    let renderer: WebGLRenderer;
    try {
      renderer = new WebGLRenderer({ canvas: surface, context: gl, antialias: true });
    } catch {
      setAvailable(false);
      return;
    }
    setAvailable(true);
    const scene = new Scene();
    scene.background = new Color(0xe4ebe2);
    scene.add(new AmbientLight(0xffffff, 1.4));
    const light = new DirectionalLight(0xffffff, 2.4);
    light.position.set(3, 7, 4);
    scene.add(light);

    const cube = new BoxGeometry(1, 1, 1);
    const materials = new Map<number, MeshStandardMaterial>();

    function box(parent: Group | Scene, size: [number, number, number], point: [number, number, number], color: number) {
      const material = materials.get(color) ?? new MeshStandardMaterial({ color });
      materials.set(color, material);
      const mesh = new Mesh(cube, material);
      mesh.scale.set(...size);
      mesh.position.set(...point);
      parent.add(mesh);
    }

    box(scene, [8, 0.2, 5.6], [0, -0.15, 0], 0xc2d2c1);

    const spots = stations.map((station, index) => {
      const desk = new Group();
      desk.position.set(((index % 3) - 1) * 2.45, 0, Math.floor(index / 3) * 2.4 - 1.2);
      box(desk, [1.86, 0.08, 1.75], [0, 0.02, 0], focus === station.key ? 0xe1c987 : 0xabbcac);
      box(desk, [1.45, 0.18, 0.75], [0, 0.68, -0.2], 0xf1ddbb);
      box(desk, [1.1, 0.58, 0.48], [0, 0.33, -0.2], 0x586a61);
      box(desk, [0.54, 0.43, 0.11], [0, 0.99, -0.33], colors[station.state]);
      box(desk, [0.42, 0.52, 0.39], [0, 0.28, 0.5], colors[station.state]);
      scene.add(desk);
      return { key: station.key, position: desk.position };
    });
    const target = spots.find((spot) => spot.key === focus)?.position;
    const camera = new OrthographicCamera();
    const rotation = Math.PI / 5 + angle;
    camera.position.set(Math.sin(rotation) * 10, 8, Math.cos(rotation) * 10);
    camera.lookAt((target?.x ?? 0) / 3, 0, (target?.z ?? 0) / 3);

    function render() {
      if (gl.isContextLost()) return;
      const width = surface?.parentElement?.clientWidth || 640;
      const height = Math.min(425, Math.max(280, width * 0.72));
      const aspect = width / height;
      camera.left = -4.8 * aspect;
      camera.right = 4.8 * aspect;
      camera.top = 4.8;
      camera.bottom = -4.8;
      camera.updateProjectionMatrix();
      renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
      renderer.setSize(width, height, false);
      renderer.render(scene, camera);
    }

    function lost(event: Event) {
      event.preventDefault();
      setAvailable(false);
    }

    render();
    window.addEventListener("resize", render);
    surface.addEventListener("webglcontextlost", lost);
    return () => {
      surface.removeEventListener("webglcontextlost", lost);
      window.removeEventListener("resize", render);
      cube.dispose();
      materials.forEach((material) => { material.dispose(); });
      renderer.dispose();
    };
  }, [angle, focus, stations]);

  return <>
    <canvas ref={canvas} className="office-canvas" aria-hidden="true" hidden={!available} />
    {!available && <p role="status">The 3D view is unavailable. Workstation status is listed beside it.</p>}
  </>;
}
