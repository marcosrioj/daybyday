import { CircleAlert, ExternalLink, TriangleAlert } from "lucide-react";
import { useSession } from "../../providers/session";
import { visit } from "../../shared/lib/route";
import { messageProblem } from "./message-problems";

// What is wrong with an account or with OpenAI, and the way to put it right.
export function ProblemCard({ code }: { code: string }) {
  const { session } = useSession();
  const problem = messageProblem(code);
  // OpenAI belongs to the installation, so only an admin is offered a way there.
  const action =
    problem.action && "admin" in problem.action && session.role !== "admin"
      ? undefined
      : problem.action;
  const Icon = problem.tone === "amber" ? TriangleAlert : CircleAlert;
  return (
    <div role="alert" className={"problem-card " + problem.tone}>
      <Icon aria-hidden />
      <div>
        <strong>{problem.title}</strong>
        <p>{problem.detail}</p>
        {action &&
          ("href" in action ? (
            <a
              className="provider-link"
              href={action.href}
              target="_blank"
              rel="noopener noreferrer"
            >
              {action.label} <ExternalLink aria-hidden />
            </a>
          ) : (
            <button
              onClick={() =>
                "settings" in action
                  ? visit("settings", action.settings)
                  : visit("admin", [action.admin])
              }
            >
              {action.label}
            </button>
          ))}
        <small>
          Code <code>{code}</code>
        </small>
      </div>
    </div>
  );
}
