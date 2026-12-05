import type { KnowledgeHit } from "../../../engine-client/types";
import { Tag } from "../../../ui/controls";
import { timeAgo } from "../../../ui/format";

export function HitList({ hits }: { hits: KnowledgeHit[] }) {
  return (
    <ul className="stack" style={{ listStyle: "none", padding: 0, margin: 0 }}>
      {hits.map((hit) => (
        <li key={`${hit.source}-${hit.title}`} className="card">
          <div className="spread">
            <div className="row">
              <Tag tone="neutral">{hit.source}</Tag>
              {hit.url ? (
                <a className="strong" href={hit.url} target="_blank" rel="noreferrer">
                  {hit.title}
                </a>
              ) : (
                <span className="strong">{hit.title}</span>
              )}
            </div>
            {hit.updated && <span className="muted small">{timeAgo(hit.updated)}</span>}
          </div>
          <p className="small" style={{ margin: "0.4rem 0 0" }}>
            {hit.excerpt}
          </p>
        </li>
      ))}
    </ul>
  );
}
