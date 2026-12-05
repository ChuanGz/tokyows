import type { ButtonHTMLAttributes, ReactNode } from "react";

export type Tone = "neutral" | "info" | "good" | "warning" | "serious" | "critical";

const toneIcon: Record<Tone, string> = {
  neutral: "○",
  info: "●",
  good: "✓",
  warning: "!",
  serious: "▲",
  critical: "■",
};

export function Tag({ tone = "neutral", children }: { tone?: Tone; children: ReactNode }) {
  return (
    <span className={`tag tag-${tone}`}>
      <span aria-hidden="true" className="tag-icon">
        {toneIcon[tone]}
      </span>
      {children}
    </span>
  );
}

export function Button({ variant = "secondary", ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: "primary" | "secondary" | "danger" | "ghost" }) {
  return <button type="button" {...props} className={`button button-${variant} ${props.className ?? ""}`} />;
}

export function Section({ title, aside, children, id }: { title: string; aside?: ReactNode; children: ReactNode; id?: string }) {
  return (
    <section className="section" id={id}>
      <header className="section-header">
        <h2>{title}</h2>
        {aside}
      </header>
      {children}
    </section>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="empty">{children}</p>;
}

export function Notice({ tone = "info", children }: { tone?: Tone; children: ReactNode }) {
  return (
    <div className={`notice notice-${tone}`} role={tone === "critical" || tone === "serious" ? "alert" : "status"}>
      {children}
    </div>
  );
}

export function Details({ summary, children, open = false }: { summary: ReactNode; children: ReactNode; open?: boolean }) {
  return (
    <details className="details" open={open}>
      <summary>{summary}</summary>
      <div className="details-body">{children}</div>
    </details>
  );
}

export function Pre({ children }: { children: string }) {
  return <pre className="pre">{children}</pre>;
}
