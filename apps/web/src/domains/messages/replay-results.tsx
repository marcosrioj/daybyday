import { useLocale } from "../../providers/preferences";
import type { Schema } from "../../shared/types/contracts";
import { RouteLink } from "../../shared/ui/route-link";
import { actorText, reasonText, resultText, stageText } from "./message-text";
import { threadPath } from "./use-messages";

type Report = Schema["MessageReplayReport"];
type Step = Schema["MessageReplayStageDto"];

function StepResult({ step, channel }: { step: Step; channel: string }) {
  const { stamp } = useLocale();
  return (
    <li>
      <strong>
        {stageText(step.stage)} · {resultText(step)}
      </strong>
      {step.reason && (
        <p>
          {reasonText(step.reason, channel, true)} ({step.reason})
        </p>
      )}
      <small>
        {actorText({ ...step, agent: null })} · {step.eligible ? "Eligible" : "Ineligible"} ·
        Validation {step.validation}
      </small>
      <small>
        {step.modelCalled
          ? ["New OpenAI call", step.model, step.reasoning, step.promptVersion]
              .filter(Boolean)
              .join(" · ")
          : "No model call"}
      </small>
      {step.proposedEffect && <small>Proposed · {step.proposedEffect}</small>}
      <small>
        {step.performed ? "Performed · " + (step.effect ?? step.status) : "No action taken"}
      </small>
      {step.duplicateMatch && <small>Duplicate · {step.duplicateMatch}</small>}
      {step.itemId && (
        <small>
          Target · {[step.itemKind, step.itemId, step.currentVersion].filter(Boolean).join(" · ")}
        </small>
      )}
      {step.targetThreadId && <small>Conversation · {step.targetThreadId}</small>}
      <small>
        <time dateTime={step.startedUtc}>{stamp(step.startedUtc)}</time>
        {" – "}
        <time dateTime={step.finishedUtc}>{stamp(step.finishedUtc)}</time>
      </small>
    </li>
  );
}

export function ReplayResults({ report }: { report: Report }) {
  return (
    <>
      <div role="status">
        <h3>Reprocessing results</h3>
        <p>
          {report.selected} selected · {report.skipped} skipped at arrival · {report.failed} failed
        </p>
        <p>
          OpenAI calls · {report.modelCalls} · Actions · {report.actions} · Created ·{" "}
          {report.created} · Awaiting review · {report.pendingReview}
        </p>
      </div>
      {report.items.map((item, index) => {
        const outcome =
          item.stages.find((step) => step.status === "failed") ??
          item.stages.findLast((step) => step.performed || step.status !== "skipped") ??
          item.stages[0];
        return (
          <details key={index} open={report.items.length === 1} className="message-outcomes">
            <summary>
              Message {index + 1} · {resultText(outcome)}
              {item.needsReview && " · Needs review"}
            </summary>
            {item.remoteId && <small>Mailbox ID · {item.remoteId}</small>}
            {item.messageId && <small>Saved ID · {item.messageId}</small>}
            {item.threadId && (
              <RouteLink className="record-link" page="messages" path={threadPath(item.threadId)}>
                Open conversation
              </RouteLink>
            )}
            <ol className="message-steps">
              {item.stages.map((step) => (
                <StepResult key={step.stage} step={step} channel={report.channel} />
              ))}
            </ol>
            {item.choices.length > 0 && (
              <details>
                <summary>Settings used</summary>
                <ul className="message-steps">
                  {item.choices.map((choice) => (
                    <li key={choice.operation}>
                      {choice.operation} · {choice.value} ({choice.source}) · {choice.state}
                      {choice.reason && (
                        <small>
                          {reasonText(choice.reason, report.channel, true)} ({choice.reason})
                        </small>
                      )}
                    </li>
                  ))}
                </ul>
              </details>
            )}
            <details>
              <summary>Saved message and previous results</summary>
              <p>
                {item.known ? "Previously known" : "New to this account"} ·{" "}
                {item.existingConversation ? "Existing conversation" : "No existing conversation"}
              </p>
              {item.kept != null && <p>{item.kept ? "Saved" : "Not saved"}</p>}
              {item.verified != null && <p>{item.verified ? "Verified" : "Unverified"}</p>}
              {item.deliveryState && <p>Delivery · {item.deliveryState}</p>}
              {item.persistedEffect && <p>Saved effect · {item.persistedEffect}</p>}
              {item.messageVersion != null && <p>Version · {item.messageVersion}</p>}
              <ul className="message-steps">
                {item.previousOutcomes.map((step) => (
                  <li key={step.stage}>
                    {stageText(step.stage)} · {resultText(step)} {actorText(step)}
                    {step.reason && <small>{reasonText(step.reason, report.channel, true)}</small>}
                  </li>
                ))}
              </ul>
            </details>
          </details>
        );
      })}
    </>
  );
}
