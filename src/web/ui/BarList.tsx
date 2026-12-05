import { useState } from "react";

export interface Bar {
  label: string;
  value: number;
  display: string;
  details?: string[];
}

export function BarList({ title, bars }: { title: string; bars: Bar[] }) {
  const [active, setActive] = useState<number | null>(null);
  const sorted = [...bars].sort((a, b) => b.value - a.value);
  const max = Math.max(1, ...sorted.map((bar) => bar.value));

  return (
    <figure className="barlist" aria-label={title}>
      <figcaption className="barlist-title">{title}</figcaption>
      <ul className="barlist-rows">
        {sorted.map((bar, index) => (
          <li
            key={bar.label}
            className="barlist-row"
            tabIndex={0}
            aria-label={`${bar.label}: ${bar.display}`}
            onMouseEnter={() => { setActive(index); }}
            onMouseLeave={() => { setActive(null); }}
            onFocus={() => { setActive(index); }}
            onBlur={() => { setActive(null); }}
          >
            <span className="barlist-label">{bar.label}</span>
            <span className="barlist-track">
              <span className="barlist-bar" style={{ width: `${String(Math.max(0.5, (bar.value / max) * 100))}%` }} />
              <span className="barlist-value">{bar.display}</span>
            </span>
            {active === index && bar.details && bar.details.length > 0 && (
              <span className="barlist-tooltip" role="tooltip">
                <strong>{bar.label}</strong>
                {bar.details.map((line) => (
                  <span key={line}>{line}</span>
                ))}
              </span>
            )}
          </li>
        ))}
      </ul>
    </figure>
  );
}
