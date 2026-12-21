import { MessageSquare, SquarePen } from "lucide-react";
import { Button } from "@/components/ui/button";
import type { AssistantChat } from "@/hooks/useAssistantChat";

type ConversationListProps = {
  chat: AssistantChat;
  onDone?: () => void;
};

export function ConversationList({ chat, onDone }: ConversationListProps) {
  const empty =
    !chat.loadingHistory && !chat.historyProblem && chat.recent.length === 0;
  function start() {
    chat.start();
    onDone?.();
  }
  function open(id: string) {
    chat.select(id);
    onDone?.();
  }
  return (
    <nav aria-label="Chat history" className="pip-history">
      <Button
        onClick={start}
        variant="outline"
        className="pip-new"
        disabled={chat.busy}
      >
        <SquarePen />
        New chat
      </Button>
      <h2>Recent chats</h2>
      {chat.loadingHistory && <p role="status">Loading saved chats…</p>}
      {chat.historyProblem && <p role="alert">{chat.historyProblem}</p>}
      {empty && <p>No saved chats yet.</p>}
      {chat.recent.map((thread) => {
        const selected = chat.current.id === thread.id;
        return (
          <Button
            variant="ghost"
            key={thread.id}
            onClick={() => open(thread.id)}
            disabled={chat.busy}
            aria-current={selected}
            className="pip-history-item"
            title={thread.title}
          >
            <MessageSquare aria-hidden="true" />
            <span className="truncate">{thread.title}</span>
          </Button>
        );
      })}
    </nav>
  );
}
