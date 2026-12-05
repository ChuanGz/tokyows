import { Section, Tag } from "../../../ui/controls";
import "./team-lead-cards.css";

const cards = [
  {
    title: "Team Lead principles",
    summary: "Back claims with evidence, prefer small reversible changes, and leave consequential decisions to the operator.",
    tags: ["Evidence first", "Small changes", "Human decides"],
  },
  {
    title: "Decision examples",
    summary: "Record the situation, choice, and reason. When an acceptance criterion conflicts with a business rule, return to Analyze and ask the product owner.",
    tags: ["Decision log", "Acceptance criteria", "Escalation"],
  },
  {
    title: "Goal Tracker sprint",
    summary: "Demo mode replays a sprint of four work items with scripted Agent replies: questions between Agents, an operator decision, Team Lead guidance, rework from Verify, a rejected design, lessons, and Growth proposals. The last run waits for you at the design gate.",
    tags: ["Goal Tracker", "Demo mode", "Rework and learning"],
  },
  {
    title: "Reproducible builds",
    summary: "Restore from lock files, build once, and run the same checks as CI before handing work on.",
    tags: ["Lock files", "Same checks as CI", "Repeatable"],
  },
  {
    title: "First-pass execution",
    summary: "Gather context in one pass, check contracts before coding, and verify the evidence before drafting.",
    tags: ["Discovery", "Contract first", "Token efficiency"],
  },
  {
    title: "Filter Agent context early",
    summary: "Filter dependencies, build and test outputs, caches, and generated files before reading. Retrieve assets and support files when relevant. Prioritize business rules, application logic, and contracts, and use targeted excerpts.",
    tags: ["Filter early", "Less noise", "Fewer input tokens"],
  },
];

export function TeamLeadCards() {
  return (
    <Section title="Team Lead knowledge">
      <div className="team-lead-cards">
        {cards.map(({ title, summary, tags }) => (
          <article className="card team-lead-card" key={title}>
            <h3>{title}</h3>
            <p>{summary}</p>
            <div className="row">
              {tags.map((tag) => <Tag tone="info" key={tag}>{tag}</Tag>)}
            </div>
          </article>
        ))}
      </div>
    </Section>
  );
}
