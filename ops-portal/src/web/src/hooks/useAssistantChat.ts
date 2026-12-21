import { useRef, useState } from "react";
import { api } from "@/api/client";
import type { components } from "@/api/schema";
import { useApi, type ApiCall, type ApiResult } from "@/hooks/useApi";

type Answer = components["schemas"]["AssistantAnswerDto"];
type Status = components["schemas"]["AssistantStatusDto"];
type Transcript = components["schemas"]["AssistantTranscriptDto"];
type Summary = components["schemas"]["AssistantConversationDto"];
type SavedChat = Pick<Summary, "id" | "title">;

export type ChatTurn = {
  id: string;
  question: string;
  answer?: Pick<Answer, "text" | "sources" | "usageNote">;
  answeredAt?: number;
  error?: string;
};
type OrderContext = { key: string; order: string; store: string | null };
export type Conversation = {
  id: string;
  saved: boolean;
  turns: ChatTurn[];
  context: OrderContext | null;
};
type Pending = { turn: ChatTurn; call: ApiCall<Answer> };

function newConversation(context: OrderContext | null): Conversation {
  return { id: crypto.randomUUID(), saved: false, turns: [], context };
}

function initialConversation() {
  const params = new URLSearchParams(location.search);
  const key = params.get("order");
  if (key) {
    const order = key.slice(key.indexOf("/") + 1);
    const store = params.get("storeName");
    return newConversation({ key, order, store });
  }
  return newConversation(null);
}

function readStatus(signal: AbortSignal) {
  return api.GET("/api/assistant/status", { signal });
}

function readChats(signal: AbortSignal) {
  return api.GET("/api/assistant/conversations", { signal });
}

function problemMessage(problem: unknown) {
  if (typeof problem === "object" && problem !== null && "title" in problem) {
    if (typeof problem.title === "string") return problem.title;
  }
  return "The Assistant couldn't get an answer. Try sending the question again.";
}

export function useAssistantChat(preview: boolean) {
  const [current, setCurrent] = useState(initialConversation);
  const [draft, setDraft] = useState("");
  const [pending, setPending] = useState<Pending>();
  const [latestStatus, setLatestStatus] = useState<Status>();
  const [recent, setRecent] = useState<SavedChat[]>([]);
  const [openCall, setOpenCall] = useState<ApiCall<Transcript>>();
  const [openProblem, setOpenProblem] = useState<string>();
  const sending = useRef(false);
  let statusCall;
  let listCall;
  if (!preview) {
    statusCall = readStatus;
    listCall = readChats;
  }

  const status = useApi(statusCall);
  const list = useApi(listCall, storeRecent);
  const transcript = useApi(openCall, openTranscript);
  useApi(pending?.call, finish);
  const allowance = latestStatus ?? status.data;
  const busy = pending !== undefined || transcript.loading;
  const disabled = busy || !allowance?.available || allowance.remaining === 0;
  let historyProblem = openProblem;
  if (!preview && !list.loading && list.data === undefined && !historyProblem) {
    historyProblem = "Saved chats couldn't be loaded.";
  }

  function storeRecent(result: ApiResult<Summary[]>) {
    const chats = result.data;
    if (!chats) return;
    setRecent((previous) => [
      ...previous,
      ...chats.filter(
        (chat) => !previous.some((entry) => entry.id === chat.id),
      ),
    ]);
  }

  function openTranscript(result: ApiResult<Transcript>) {
    const saved = result.data;
    setOpenCall(undefined);
    if (!saved) {
      setOpenProblem("This chat couldn't be opened.");
      return;
    }

    let context: OrderContext | null = null;
    if (saved.conversation.id === current.id) context = current.context;
    const turns = saved.turns.map((turn) => ({
      id: turn.id,
      question: turn.question,
      answer: turn,
    }));
    setCurrent({ id: saved.conversation.id, saved: true, turns, context });
    setDraft("");
  }

  function finish(response: ApiResult<Answer>) {
    const sent = pending;
    if (!sent) return;
    const { id, question } = sent.turn;
    const answer = response.data;
    const persistedId = answer?.conversationId;
    const result: ChatTurn = { id, question };
    let chatId = current.id;
    let saved = current.saved;
    if (answer && persistedId) {
      result.answer = answer;
      result.answeredAt = performance.now();
      chatId = persistedId;
      saved = true;
      setLatestStatus(answer.status);
      const title =
        recent.find((chat) => chat.id === chatId)?.title ??
        question.slice(0, 200);
      setRecent((previous) => [
        { id: persistedId, title },
        ...previous.filter((chat) => chat.id !== persistedId),
      ]);
    } else {
      result.error = problemMessage(response.problem);
      setLatestStatus(undefined);
      status.refresh();
      if (!draft) setDraft(question);
    }

    const turns = current.turns.map((turn) => {
      if (turn.id === id) return result;
      return turn;
    });
    setCurrent({ ...current, id: chatId, saved, turns });
    sending.current = false;
    setPending(undefined);
  }

  function send(text: string) {
    const question = text.trim();
    if (!question || disabled || sending.current) return;
    sending.current = true;
    const last = current.turns.at(-1);
    let turns = current.turns;
    let turnId: string = crypto.randomUUID();
    if (last?.error && last.question === question) {
      turns = turns.slice(0, -1);
      turnId = last.id;
    }

    const turn = { id: turnId, question };
    const order = current.context?.key ?? null;
    let conversationId: string | null = null;
    if (current.saved) conversationId = current.id;
    function call(signal: AbortSignal) {
      return api.POST("/api/assistant", {
        body: { question, order, conversationId, turnId },
        signal,
      });
    }
    setCurrent({ ...current, turns: [...turns, turn] });
    setPending({ turn, call });
    setDraft("");
  }

  function select(id: string) {
    if (busy || sending.current) return;
    function read(signal: AbortSignal) {
      return api.GET("/api/assistant/conversations/{id}", {
        params: { path: { id } },
        signal,
      });
    }
    setOpenProblem(undefined);
    setOpenCall(() => read);
  }

  function start() {
    if (busy || sending.current) return;
    setCurrent(newConversation(null));
    setDraft("");
    setOpenProblem(undefined);
  }

  return {
    current,
    recent,
    draft,
    setDraft,
    select,
    start,
    send,
    allowance,
    disabled,
    busy,
    preview,
    checking: status.loading,
    opening: transcript.loading,
    loadingHistory: list.loading,
    historyProblem,
  };
}

export type AssistantChat = ReturnType<typeof useAssistantChat>;
