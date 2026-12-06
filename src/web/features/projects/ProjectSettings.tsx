import { useCallback, useEffect, useState } from "react";
import { Button, Empty, Notice, Section, Tag } from "../../ui/controls";
import { message, projects } from "./api";
import type { GitHubConnectionReport, GitHubSyncReport, ProjectSettings as Settings, RepositoryAssignment, RepositoryStatus, WorkItemProvider } from "./api";
import { ReloadNotice, useReload } from "./ProjectsPage";

export function ProjectSettings() {
  const [settings, setSettings] = useState<Settings>();
  const [error, setError] = useState<string>();
  const { reloading, failed, reload } = useReload();

  const refresh = useCallback(() => {
    projects.settings().then(setSettings, (reason: unknown) => { setError(message(reason)); });
  }, []);
  useEffect(refresh, [refresh]);

  const act = useCallback(async (action: () => Promise<unknown>) => {
    setError(undefined);
    try {
      await action();
      refresh();
      return true;
    } catch (reason) {
      setError(message(reason));
      return false;
    }
  }, [refresh]);

  async function applyChanges() {
    if (!settings) return;
    if (await act(() => projects.reload())) await reload(settings.project.key, "Applying the saved settings.");
  }

  if (!settings) return error ? <Notice tone="critical">{error}</Notice> : <p className="muted">Loading the project…</p>;

  return (
    <div className="stack">
      <ReloadNotice reloading={reloading} failed={failed} />
      {settings.changesPending && !reloading && (
        <Notice tone="warning">
          Saved changes take effect after TokyoWS reloads the project. <Button variant="primary" onClick={() => { void applyChanges(); }}>Reload to apply</Button>
        </Notice>
      )}
      {error && <Notice tone="critical">{error}</Notice>}
      <Section title="Project">
        <p><strong>{settings.project.key}</strong> · {settings.project.name}</p>
        <p className="small muted">{settings.project.root}</p>
      </Section>
      <Repositories settings={settings} act={act} />
      <WorkItems settings={settings} act={act} />
      <GitHub settings={settings} act={act} />
      <Jira settings={settings} act={act} />
      <Assignments />
      <TeamLead settings={settings} act={act} />
    </div>
  );
}

type Act = (action: () => Promise<unknown>) => Promise<boolean>;

function Repositories({ settings, act }: { settings: Settings; act: Act }) {
  const [key, setKey] = useState("");
  const [path, setPath] = useState("");
  const [url, setUrl] = useState("");
  const [branch, setBranch] = useState("");
  const [status, setStatus] = useState<Record<string, RepositoryStatus | string>>({});

  async function check(repository: string) {
    try {
      const result = await projects.repositoryStatus(repository);
      setStatus((current) => ({ ...current, [repository]: result }));
    } catch (reason) {
      setStatus((current) => ({ ...current, [repository]: message(reason) }));
    }
  }

  async function add() {
    if (await act(() => projects.addRepository(key.trim(), path.trim(), url.trim(), branch.trim()))) {
      setKey(""); setPath(""); setUrl(""); setBranch("");
    }
  }

  return (
    <Section title="Repositories">
      <p className="small muted">Agents work directly in these repositories on a feature/&lt;work item&gt; branch and commit there. Removing a repository here never deletes its folder.</p>
      {settings.repositories.length === 0 ? <Empty>No repository yet.</Empty> : (
        <table className="table">
          <thead><tr><th>Key</th><th>Path</th><th>Default branch</th><th>Status</th><th /></tr></thead>
          <tbody>
            {settings.repositories.map((repository) => (
              <tr key={repository.key}>
                <td><strong>{repository.key}</strong></td>
                <td className="small">{repository.path}</td>
                <td>{repository.defaultBranch ?? "—"}</td>
                <td><RepositoryState value={status[repository.key]} /></td>
                <td className="row">
                  <Button onClick={() => { void check(repository.key); }}>Check</Button>
                  <Button variant="ghost" onClick={() => { void act(() => projects.removeRepository(repository.key)); }}>Remove</Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void add(); }}>
        <div className="row">
          <label className="field">Key<input value={key} onChange={(event) => { setKey(event.target.value); }} placeholder="frontend" required /></label>
          <label className="field">Default branch<input value={branch} onChange={(event) => { setBranch(event.target.value); }} placeholder="Read from the repository" /></label>
        </div>
        <label className="field">Path to a cloned repository<input value={path} onChange={(event) => { setPath(event.target.value); }} placeholder="D:\Work\commerce-system" /></label>
        <label className="field">Or a URL to clone into repos/<input value={url} onChange={(event) => { setUrl(event.target.value); }} placeholder="https://github.com/owner/repository.git" /></label>
        <div><Button type="submit" disabled={!key.trim() || (!path.trim() && !url.trim())}>Add repository</Button></div>
      </form>
    </Section>
  );
}

function RepositoryState({ value }: { value: RepositoryStatus | string | undefined }) {
  if (value === undefined) return <span className="muted small">Not checked</span>;
  if (typeof value === "string") return <Tag tone="critical">{value}</Tag>;
  if (value.problem) return <Tag tone="critical">{value.problem}</Tag>;
  return (
    <span>
      <Tag tone={value.clean ? "good" : "warning"}>{value.clean ? "Clean" : "Uncommitted changes"}</Tag>
      <span className="small muted"> on {value.branch ?? "detached"}</span>
    </span>
  );
}

function WorkItems({ settings, act }: { settings: Settings; act: Act }) {
  const [provider, setProvider] = useState<WorkItemProvider>(settings.workItems.provider);
  const [directory, setDirectory] = useState(settings.workItems.directory);
  const [repository, setRepository] = useState(settings.workItems.repository ?? "");

  return (
    <Section title="Work items" aside={<Tag>{settings.workItems.mode === "offline" ? "Offline" : "Online"}</Tag>}>
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void act(() => projects.saveWorkItems(provider, directory.trim(), repository)); }}>
        <label className="field">
          Source
          <select value={provider} onChange={(event) => { setProvider(event.target.value as WorkItemProvider); }}>
            <option value="local">Offline: Markdown files in a folder</option>
            <option value="github">Online: GitHub Issues</option>
            <option value="jira">Online: Jira</option>
          </select>
        </label>
        {provider === "local" && (
          <label className="field">Folder<input value={directory} onChange={(event) => { setDirectory(event.target.value); }} /></label>
        )}
        <label className="field">
          Repository for every work item
          <select value={repository} onChange={(event) => { setRepository(event.target.value); }}>
            <option value="">Let the agent choose and remember</option>
            {settings.repositories.map((item) => <option key={item.key} value={item.key}>{item.key}</option>)}
          </select>
        </label>
        <div><Button type="submit">Save work items</Button></div>
      </form>
    </Section>
  );
}

function text(settings: Record<string, unknown>, key: string): string {
  const value = settings[key];
  if (typeof value === "string") return value;
  return Array.isArray(value) ? value.filter((item): item is string => typeof item === "string").join(", ") : "";
}

function list(value: string): string[] {
  return value.split(",").map((item) => item.trim()).filter(Boolean);
}

function GitHub({ settings, act }: { settings: Settings; act: Act }) {
  const current = settings.integrations.github ?? { enabled: false, settings: {} };
  const [enabled, setEnabled] = useState(current.enabled);
  const [owner, setOwner] = useState(text(current.settings, "owner"));
  const [repository, setRepository] = useState(text(current.settings, "repository"));
  const [tokenEnv, setTokenEnv] = useState(text(current.settings, "tokenEnv"));
  const [labels, setLabels] = useState(text(current.settings, "labels"));
  const [check, setCheck] = useState<GitHubConnectionReport>();
  const [sync, setSync] = useState<GitHubSyncReport>();
  const [busy, setBusy] = useState(false);

  async function run<T>(action: () => Promise<T>, store: (value: T) => void) {
    setBusy(true);
    await act(async () => { store(await action()); });
    setBusy(false);
  }

  return (
    <Section title="GitHub Issues" aside={<Tag tone={current.enabled ? "good" : "neutral"}>{current.enabled ? "On" : "Off"}</Tag>}>
      <p className="small muted">TokyoWS uses your gh login, or a token from the environment variable you name. It never stores the token.</p>
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void act(() => projects.saveIntegration("github", enabled, { owner: owner.trim(), repository: repository.trim(), tokenEnv: tokenEnv.trim(), labels: list(labels), useGhCli: true })); }}>
        <label className="row"><input type="checkbox" checked={enabled} onChange={(event) => { setEnabled(event.target.checked); }} /> Use GitHub Issues</label>
        <div className="row">
          <label className="field">Owner<input value={owner} onChange={(event) => { setOwner(event.target.value); }} placeholder="your-org" /></label>
          <label className="field">Repository<input value={repository} onChange={(event) => { setRepository(event.target.value); }} placeholder="commerce-system" /></label>
        </div>
        <div className="row">
          <label className="field">Token variable (optional)<input value={tokenEnv} onChange={(event) => { setTokenEnv(event.target.value); }} placeholder="GITHUB_TOKEN" /></label>
          <label className="field">Labels filter, comma separated (optional)<input value={labels} onChange={(event) => { setLabels(event.target.value); }} /></label>
        </div>
        <div className="row">
          <Button type="submit">Save GitHub</Button>
          <Button disabled={busy} onClick={() => { void run(projects.checkGitHub, setCheck); }}>Check connection</Button>
          <Button disabled={busy} onClick={() => { void run(projects.syncGitHub, setSync); }}>Create issues from work items</Button>
        </div>
      </form>
      {check && <GitHubCheck report={check} />}
      {sync && <GitHubSync report={sync} />}
    </Section>
  );
}

function GitHubCheck({ report }: { report: GitHubConnectionReport }) {
  return (
    <div className="stack">
      <Notice tone={report.connected ? "good" : "serious"}>
        {report.connected ? "Connected" : "Not connected"} · {report.issuesFound ?? 0} of {report.expectedIssues} work items found as issues · login: {report.tokenMethod}
      </Notice>
      <ul>
        {report.steps.map((step) => (
          <li key={step.name}><Tag tone={step.status === "Passed" ? "good" : step.status === "Failed" ? "critical" : "neutral"}>{step.status}</Tag> {step.name}: {step.message}</li>
        ))}
      </ul>
    </div>
  );
}

function GitHubSync({ report }: { report: GitHubSyncReport }) {
  return (
    <div className="stack">
      <Notice tone={report.failed > 0 || report.error ? "serious" : "good"}>
        {report.error ?? `${String(report.created)} created, ${String(report.linked)} already on GitHub, ${String(report.failed)} failed.`}
      </Notice>
      <ul>
        {report.items.map((item) => (
          <li key={item.key}>
            <strong>{item.key}</strong> {item.outcome}
            {item.url && <> · <a href={item.url} target="_blank" rel="noreferrer">#{item.number}</a></>}
            {item.outcome === "Failed" && <span className="muted"> · {item.message}</span>}
          </li>
        ))}
      </ul>
    </div>
  );
}

function Jira({ settings, act }: { settings: Settings; act: Act }) {
  const current = settings.integrations.jira ?? { enabled: false, settings: {} };
  const [enabled, setEnabled] = useState(current.enabled);
  const [baseUrl, setBaseUrl] = useState(text(current.settings, "baseUrl"));
  const [spaces, setSpaces] = useState(text(current.settings, "spaces"));
  const [tokenEnv, setTokenEnv] = useState(text(current.settings, "tokenEnv"));

  return (
    <Section title="Jira" aside={<Tag tone={current.enabled ? "good" : "neutral"}>{current.enabled ? "On" : "Off"}</Tag>}>
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void act(() => projects.saveIntegration("jira", enabled, { baseUrl: baseUrl.trim(), spaces: list(spaces), tokenEnv: tokenEnv.trim() })); }}>
        <label className="row"><input type="checkbox" checked={enabled} onChange={(event) => { setEnabled(event.target.checked); }} /> Use Jira</label>
        <div className="row">
          <label className="field">Site URL<input value={baseUrl} onChange={(event) => { setBaseUrl(event.target.value); }} placeholder="https://acme.atlassian.net" /></label>
          <label className="field">Project keys<input value={spaces} onChange={(event) => { setSpaces(event.target.value); }} placeholder="ECOM" /></label>
        </div>
        <div className="row">
          <label className="field">Token variable<input value={tokenEnv} onChange={(event) => { setTokenEnv(event.target.value); }} placeholder="JIRA_TOKEN" /></label>
        </div>
        <div><Button type="submit">Save Jira</Button></div>
      </form>
    </Section>
  );
}

function Assignments() {
  const [items, setItems] = useState<RepositoryAssignment[]>();
  const [error, setError] = useState<string>();
  const refresh = useCallback(() => {
    projects.assignments().then(setItems, (reason: unknown) => { setError(message(reason)); });
  }, []);
  useEffect(refresh, [refresh]);

  async function forget(item: RepositoryAssignment) {
    try {
      await projects.forgetAssignment(item.source, item.workKey);
      refresh();
    } catch (reason) {
      setError(message(reason));
    }
  }

  return (
    <Section title="Which repository each work item uses">
      <p className="small muted">When a project has more than one repository, an agent reads them and picks one for each work item. TokyoWS remembers the choice here.</p>
      {error && <Notice tone="serious">{error}</Notice>}
      {!items ? <p className="muted">Loading…</p> : items.length === 0 ? <Empty>No work item has a repository yet.</Empty> : (
        <table className="table">
          <thead><tr><th>Work item</th><th>Repository</th><th>Chosen by</th><th>Why</th><th /></tr></thead>
          <tbody>
            {items.map((item) => (
              <tr key={`${item.source}/${item.workKey}`}>
                <td><strong>{item.workKey}</strong> <span className="muted small">{item.source}</span></td>
                <td>{item.repositoryKey}</td>
                <td>{item.origin}</td>
                <td className="small">{item.reason}</td>
                <td><Button variant="ghost" onClick={() => { void forget(item); }}>Forget</Button></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Section>
  );
}

function TeamLead({ settings, act }: { settings: Settings; act: Act }) {
  const [selected, setSelected] = useState(settings.teamLead[0]?.name ?? "");
  const document = settings.teamLead.find((item) => item.name === selected);
  const [draft, setDraft] = useState(document?.content ?? "");
  useEffect(() => { setDraft(document?.content ?? ""); }, [document?.content]);

  if (settings.teamLead.length === 0) return null;
  return (
    <Section title="Team Lead guidance">
      <div className="row">
        {settings.teamLead.map((item) => (
          <Button key={item.name} variant={item.name === selected ? "primary" : "secondary"} onClick={() => { setSelected(item.name); }}>{item.name}</Button>
        ))}
      </div>
      <form className="stack" onSubmit={(event) => { event.preventDefault(); void act(() => projects.saveTeamLead(selected, draft)); }}>
        <textarea aria-label={selected} rows={12} value={draft} onChange={(event) => { setDraft(event.target.value); }} />
        <div><Button type="submit" disabled={draft === document?.content}>Save {selected}</Button></div>
      </form>
    </Section>
  );
}
