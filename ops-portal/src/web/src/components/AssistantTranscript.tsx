import { useEffect, useRef } from "react";
import { ExternalLink, Info } from "lucide-react";
import { CopyButton } from "@/components/CopyButton";
import { AssistantReplyText } from "@/components/AssistantReplyText";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import type { Conversation } from "@/hooks/useAssistantChat";

type AssistantTranscriptProps = {
  conversation: Conversation;
};

export function AssistantTranscript({
  conversation,
}: AssistantTranscriptProps) {
  const latest = useRef<HTMLDivElement>(null);
  useEffect(
    function revealLatestQuestion() {
      latest.current?.scrollIntoView({ block: "start" });
    },
    [conversation.id, conversation.turns.length],
  );
  const last = conversation.turns.at(-1);
  return (
    <div
      role="log"
      aria-label="Conversation"
      aria-live="polite"
      aria-relevant="additions"
      className="pip-transcript"
    >
      {conversation.turns.map((turn) => {
        const answer = turn.answer;
        const waiting = !answer && !turn.error;
        let ref;
        if (turn.id === last?.id) ref = latest;
        return (
          <div key={turn.id} ref={ref} className="pip-turn">
            <div className="pip-user-turn">
              <span className="sr-only">You asked</span>
              {turn.question}
            </div>
            <div className="pip-reply">
              <span className="pip-avatar">
                <img src="/pip.svg" alt="" />
              </span>
              <div className="min-w-0">
                <strong>POS Order Relay Assistant</strong>
                {waiting && <p role="status">Looking up sources…</p>}
                {turn.error && <p role="alert">{turn.error}</p>}
                {answer && (
                  <>
                    <AssistantReplyText
                      text={answer.text}
                      answeredAt={turn.answeredAt ?? 0}
                    />
                    {answer.usageNote && (
                      <Alert role="note" className="pip-usage-note mb-2">
                        <Info aria-hidden="true" />
                        <AlertTitle>Usage note</AlertTitle>
                        <AlertDescription>{answer.usageNote}</AlertDescription>
                      </Alert>
                    )}
                    <div className="pip-references">
                      {answer.sources.map((source) => (
                        <a
                          className="pip-source"
                          href={source.url}
                          target="_blank"
                          rel="noreferrer"
                          key={source.url}
                        >
                          {source.title}
                          <ExternalLink size={13} aria-hidden="true" />
                        </a>
                      ))}
                      <CopyButton
                        label="Copy answer"
                        text={answer.text}
                        size="xs"
                        variant="ghost"
                      />
                    </div>
                  </>
                )}
              </div>
            </div>
          </div>
        );
      })}
    </div>
  );
}
