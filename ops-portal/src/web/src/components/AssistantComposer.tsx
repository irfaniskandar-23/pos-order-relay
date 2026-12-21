import { useId, type FormEvent, type KeyboardEvent } from "react";
import { ArrowUp, Ticket } from "lucide-react";
import {
  InputGroup,
  InputGroupTextarea,
  InputGroupAddon,
  InputGroupButton,
} from "@/components/ui/input-group";
import type { AssistantChat } from "@/hooks/useAssistantChat";

type AssistantComposerProps = { chat: AssistantChat };

function messageStatus(chat: AssistantChat) {
  if (chat.preview)
    return "Open Assistant in the signed-in portal to ask questions.";
  if (chat.checking) return "Checking whether Gemini is available…";
  if (chat.opening) return "Opening saved chat…";
  if (!chat.allowance)
    return "The Assistant couldn't check Gemini availability.";
  if (!chat.allowance.available) return "Gemini isn't enabled for this demo.";

  const { remaining, limit } = chat.allowance;
  if (remaining === 0)
    return "Daily limit reached. Messages reset at midnight Pacific.";
  if (remaining === 1) return "One message left today";
  return `${remaining} of ${limit} messages left today`;
}

export function AssistantComposer({ chat }: AssistantComposerProps) {
  const remaining = chat.allowance?.remaining;
  const exhausted = remaining === 0 || !chat.allowance?.available;
  const low =
    remaining !== undefined && chat.allowance?.available && remaining <= 3;
  const cannotSend = chat.disabled || !chat.draft.trim();
  const context = chat.current.context;
  const questionId = useId();
  function submit(event: FormEvent) {
    event.preventDefault();
    if (!cannotSend) chat.send(chat.draft);
  }
  function onKey(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (
      event.key === "Enter" &&
      !event.shiftKey &&
      !event.nativeEvent.isComposing
    ) {
      event.preventDefault();
      if (!cannotSend) chat.send(chat.draft);
    }
  }
  return (
    <form className="pip-composer" onSubmit={submit}>
      <label className="pip-composer-label" htmlFor={questionId}>
        Ask the assistant
      </label>
      {context && (
        <div className="pip-context">
          <Ticket size={15} aria-hidden="true" />
          Order {context.order}{" "}
          {context.store && <span>· {context.store}</span>}
        </div>
      )}
      <InputGroup className="pip-input">
        <InputGroupTextarea
          id={questionId}
          aria-describedby="pip-allowance"
          placeholder="Ask about orders or store setup…"
          rows={1}
          maxLength={2000}
          disabled={exhausted}
          value={chat.draft}
          onChange={(event) => chat.setDraft(event.target.value)}
          onKeyDown={onKey}
        />
        <InputGroupAddon align="inline-end">
          <InputGroupButton
            type="submit"
            variant="default"
            size="icon-sm"
            className="disabled:bg-muted disabled:text-muted-foreground disabled:opacity-100"
            disabled={cannotSend}
            aria-label="Send message"
          >
            <ArrowUp aria-hidden="true" />
          </InputGroupButton>
        </InputGroupAddon>
      </InputGroup>
      <p
        role="status"
        id="pip-allowance"
        className="pip-allowance"
        data-low={low}
      >
        {messageStatus(chat)}
      </p>
    </form>
  );
}
