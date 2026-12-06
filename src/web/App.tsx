import { Component, lazy, Suspense, useEffect, useState } from "react";
import type { ErrorInfo, ReactNode } from "react";
import { engineFlags, loadFlags } from "./api";
import type { EngineFlag, Flags, ProjectSummary } from "./api";
import { engine } from "./engine-client/client";
import { usePolling } from "./engine-client/usePolling";
import { ConnectPage } from "./features/connect/pages/ConnectPage";
import { FlowPage } from "./features/flow/pages/FlowPage";
import { GrowthPage } from "./features/growth/pages/GrowthPage";
import { HomePage } from "./features/dashboard/pages/HomePage";
import { KnowledgePage } from "./features/knowledge/pages/KnowledgePage";
import { PoolPage } from "./features/pool/pages/PoolPage";
import { RunListPage } from "./features/run/pages/RunListPage";
import { RunPage } from "./features/run/pages/RunPage";
import { SettingsPage } from "./features/checks/SettingsPage";
import { SkillsPage } from "./features/skills/pages/SkillsPage";
import { TeamPage } from "./features/team/pages/TeamPage";
import { WorkPage } from "./features/work/pages/WorkPage";
import { ProjectsPage } from "./features/projects/ProjectsPage";
import { useResource } from "./resource";

const OfficePage = lazy(() => import("./features/office/OfficePage"));

interface Section {
  key: string;
  label: string;
  flag: EngineFlag;
  page: (id: string | undefined) => ReactNode;
}

const sections: Section[] = [
  { key: "home", label: "Home", flag: "home", page: () => <HomePage /> },
  { key: "runs", label: "Runs", flag: "runs", page: (id) => id ? <RunPage runId={id} /> : <RunListPage /> },
  { key: "flow", label: "Flow", flag: "flow", page: () => <FlowPage /> },
  { key: "knowledge", label: "Knowledge", flag: "knowledge", page: () => <KnowledgePage /> },
  { key: "team", label: "Team", flag: "team", page: () => <TeamPage /> },
  { key: "skills", label: "Skills", flag: "skills", page: () => <SkillsPage /> },
  { key: "work", label: "Work", flag: "work", page: () => <WorkPage /> },
  { key: "connect", label: "Connect", flag: "connect", page: () => <ConnectPage /> },
  { key: "growth", label: "Growth", flag: "growth", page: () => <GrowthPage /> },
  { key: "pool", label: "Pool", flag: "pool", page: () => <PoolPage /> },
  { key: "office", label: "Office", flag: "office", page: () => <Suspense fallback={<p role="status">Loading the Office…</p>}><OfficePage /></Suspense> },
  { key: "settings", label: "Settings", flag: "settings", page: () => <SettingsPage /> },
];

function readRoute(): string[] {
  return window.location.hash.replace(/^#\/?/, "").split("/").filter(Boolean).map(decodeURIComponent);
}

function useRoute(): string[] {
  const [route, setRoute] = useState(readRoute);
  useEffect(() => {
    const onChange = () => { setRoute(readRoute()); };
    window.addEventListener("hashchange", onChange);
    return () => { window.removeEventListener("hashchange", onChange); };
  }, []);
  return route;
}

export function App() {
  const { state, refresh } = useResource(loadFlags);
  if (state.kind === "loading") return <p className="main" role="status">Loading TokyoWS…</p>;
  if (state.kind !== "ready") return <main className="main"><Status title="Couldn’t reach TokyoWS" action={refresh} /></main>;
  return <Shell flags={state.value} />;
}

function Status({ title, action }: { title: string; action: () => void }) {
  return (
    <section className="panel message">
      <h2 role="status">{title}</h2>
      <button type="button" className="outline" onClick={action}>Check again</button>
    </section>
  );
}

function resolvePage(flags: Flags, section: string | undefined, id: string | undefined): { key: string; content: ReactNode } {
  const enabled = sections.filter((item) => flags[item.flag]);
  const fallback = enabled[0];
  if (section === "projects" || flags.project === null || !fallback) return { key: "projects", content: <ProjectsPage current={flags.project} /> };
  const match = section === undefined ? fallback : enabled.find((item) => item.key === section);
  if (!match) return { key: "missing", content: <p>Page not found. <a href="#/">Go to {fallback.label}</a>.</p> };
  return { key: match.key, content: match.page(id) };
}

function Shell({ flags }: { flags: Flags }) {
  const [section, id] = useRoute();
  const enabled = sections.filter((item) => flags[item.flag]);
  const page = resolvePage(flags, section, id);

  return (
    <div className="shell">
      <nav className="nav" aria-label="Main">
        <div className="nav-brand">
          TokyoWS
          <small>Engineering team control room</small>
        </div>
        <ProjectLink project={flags.project} current={page.key === "projects"} />
        {enabled.map((item) => (
          <a key={item.key} href={`#/${item.key}`} aria-current={item.key === page.key ? "page" : undefined}>
            {item.label}
          </a>
        ))}
        {engineFlags.some((flag) => flags[flag]) && <EngineStatus />}
      </nav>
      <main className="main">
        <ErrorBoundary key={`${page.key}/${id ?? ""}`}>
          {page.content}
        </ErrorBoundary>
      </main>
    </div>
  );
}

function ProjectLink({ project, current }: { project: ProjectSummary | null; current: boolean }) {
  return (
    <a href="#/projects" className="nav-project" aria-current={current ? "page" : undefined} title={project?.root}>
      {project ? `${project.key} · ${project.name}${project.demo ? " (demo)" : ""}` : "Choose a project"}
    </a>
  );
}

function EngineStatus() {
  const health = usePolling(engine.health, "", 15000);
  const problems = health.data ? [...health.data.flowProblems, ...health.data.teamProblems] : [];
  return (
    <div className="nav-footer">
      {health.error && <span>Engine not reachable</span>}
      {health.data && (
        <span title={problems.map((problem) => `${problem.subject}: ${problem.message}`).join("\n")}>
          {health.data.operator}
          <br />
          Engine {health.data.status}
        </span>
      )}
    </div>
  );
}

class ErrorBoundary extends Component<{ children: ReactNode }, { error?: Error }> {
  override state: { error?: Error } = {};

  static getDerivedStateFromError(error: Error) {
    return { error };
  }

  override componentDidCatch(error: Error, info: ErrorInfo) {
    console.error(error, info.componentStack);
  }

  override render() {
    if (this.state.error) {
      return (
        <div className="error-page">
          <h1>This screen failed to render</h1>
          <p className="muted">{this.state.error.message}</p>
          <a href="#/">Back to the first screen</a>
        </div>
      );
    }
    return this.props.children;
  }
}
