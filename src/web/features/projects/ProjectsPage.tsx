import { useCallback, useEffect, useState } from "react";
import type { ProjectSummary } from "../../api";
import { Button, Empty, Notice, Section, Tag } from "../../ui/controls";
import { message, projects, waitForProject } from "./api";
import type { ProjectList } from "./api";

export function useReload() {
  const [reloading, setReloading] = useState<string>();
  const [failed, setFailed] = useState(false);

  const reload = useCallback(async (target: string | null, label: string) => {
    setReloading(label);
    setFailed(false);
    if (await waitForProject(target)) {
      window.location.hash = "#/";
      window.location.reload();
      return;
    }
    setFailed(true);
  }, []);

  return { reloading, failed, reload };
}

export function ReloadNotice({ reloading, failed }: { reloading: string | undefined; failed: boolean }) {
  if (!reloading) return null;
  return failed
    ? <Notice tone="serious">TokyoWS did not come back. Start it again (scripts/start-workbench), then refresh this page.</Notice>
    : <Notice tone="info">{reloading} TokyoWS is restarting with the project…</Notice>;
}

export function ProjectsPage({ current }: { current: ProjectSummary | null }) {
  const [list, setList] = useState<ProjectList>();
  const [error, setError] = useState<string>();
  const { reloading, failed, reload } = useReload();

  const refresh = useCallback(() => {
    projects.list().then(setList, (reason: unknown) => { setError(message(reason)); });
  }, []);
  useEffect(refresh, [refresh]);

  async function run(action: () => Promise<unknown>, target: string | null, label: string) {
    setError(undefined);
    try {
      await action();
      await reload(target, label);
    } catch (reason) {
      setError(message(reason));
    }
  }

  return (
    <div className="stack">
      <header className="page-header">
        <div>
          <h1>Projects</h1>
          <p>A project points TokyoWS at its repositories and work items. Its data lives in the project folder, never inside TokyoWS.</p>
        </div>
      </header>
      <ReloadNotice reloading={reloading} failed={failed} />
      {error && <Notice tone="critical">{error}</Notice>}
      <Section title="Registered projects">
        {!list ? <p className="muted">Loading…</p> : list.projects.length === 0 ? <Empty>No project yet. Create one below.</Empty> : (
          <table className="table">
            <thead><tr><th>Key</th><th>Name</th><th>Folder</th><th /></tr></thead>
            <tbody>
              {list.projects.map((project) => (
                <tr key={project.key}>
                  <td><strong>{project.key}</strong> {current?.key === project.key && <Tag tone="good">Open</Tag>}</td>
                  <td>{project.name}</td>
                  <td className="small">{project.root}</td>
                  <td className="row">
                    {current?.key !== project.key && <Button onClick={() => { void run(() => projects.open(project.key, null), project.key, `Opening ${project.key}.`); }}>Open</Button>}
                    <Button variant="ghost" onClick={() => { void run(() => projects.forget(project.key), current?.key === project.key ? null : current?.key ?? null, `Removing ${project.key} from the list.`); }}>Remove from list</Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Section>
      {list && <CreateProject parent={list.defaultParent} onCreate={(key, name, root) => run(() => projects.create(key, name, root), key, `Creating ${key}.`)} />}
      <OpenFolder onOpen={(root, key) => run(() => projects.open(null, root), key, "Opening the folder.")} />
    </div>
  );
}

function CreateProject({ parent, onCreate }: { parent: string; onCreate: (key: string, name: string, root: string) => Promise<void> }) {
  const [key, setKey] = useState("");
  const [name, setName] = useState("");
  const [root, setRoot] = useState("");
  const normalized = key.trim().toUpperCase();
  const separator = parent.includes("\\") ? "\\" : "/";
  return (
    <Section title="Create a project">
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void onCreate(normalized, name.trim(), root.trim()); }}>
        <div className="row">
          <label className="field">Project key<input value={key} onChange={(event) => { setKey(event.target.value); }} placeholder="ECOM" required /></label>
          <label className="field">Project name<input value={name} onChange={(event) => { setName(event.target.value); }} placeholder="Commerce System" required /></label>
        </div>
        <label className="field">
          Project folder
          <input value={root} onChange={(event) => { setRoot(event.target.value); }} placeholder={`${parent}${separator}${normalized || "KEY"}`} />
        </label>
        <p className="small muted">TokyoWS creates project.db, repos/ and work-items/ in this folder.</p>
        <div><Button variant="primary" type="submit" disabled={!normalized || !name.trim()}>Create and open</Button></div>
      </form>
    </Section>
  );
}

function OpenFolder({ onOpen }: { onOpen: (root: string, key: string | null) => Promise<void> }) {
  const [root, setRoot] = useState("");
  const [key, setKey] = useState("");
  return (
    <Section title="Open an existing project folder">
      <form className="row" style={{ alignItems: "end" }} onSubmit={(event) => { event.preventDefault(); void onOpen(root.trim(), key.trim().toUpperCase() || null); }}>
        <label className="field" style={{ flex: 1 }}>Folder with project.db<input value={root} onChange={(event) => { setRoot(event.target.value); }} required /></label>
        <label className="field">Its project key<input value={key} onChange={(event) => { setKey(event.target.value); }} placeholder="ECOM" required /></label>
        <Button type="submit" disabled={!root.trim() || !key.trim()}>Open folder</Button>
      </form>
    </Section>
  );
}
