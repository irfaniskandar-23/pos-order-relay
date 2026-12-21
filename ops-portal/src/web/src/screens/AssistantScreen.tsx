import { useState } from "react";
import { useTheme } from "next-themes";
import { History, MessageCircle, Sparkles } from "lucide-react";
import { Header } from "@/components/Header";
import { ModeButton } from "@/components/ModeButton";
import { AccountMenu } from "@/components/AccountMenu";
import { AssistantWelcome } from "@/components/AssistantWelcome";
import { AssistantTranscript } from "@/components/AssistantTranscript";
import { AssistantComposer } from "@/components/AssistantComposer";
import { AssistantPresets } from "@/components/AssistantPresets";
import { ConversationList } from "@/components/ConversationList";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet";
import { useAssistantChat } from "@/hooks/useAssistantChat";
import "@/assistant.css";

type AssistantScreenProps = {
  userId: string;
  role: string;
  name: string | null;
  preview?: boolean;
};

export function AssistantScreen({
  userId,
  role,
  name,
  preview = false,
}: AssistantScreenProps) {
  const chat = useAssistantChat(preview);
  const { resolvedTheme, setTheme } = useTheme();
  const [historyOpen, setHistoryOpen] = useState(false);
  const [welcomeId] = useState(chat.current.id);
  const hasMessages = chat.current.turns.length > 0;
  const empty = !hasMessages;
  const firstWelcome = chat.current.id === welcomeId;
  let mode = "Demo data only";
  if (preview) mode = "Layout preview";
  let account = <AccountMenu userId={userId} name={name} role={role} />;
  if (preview) account = <Badge variant="outline">Local preview</Badge>;
  return (
    <div className="pip-app">
      <Header
        assistantActive
        modeButton={<ModeButton showing={resolvedTheme} onPick={setTheme} />}
        account={account}
      />
      <div className="pip-workspace">
        <aside className="pip-sidebar">
          <ConversationList chat={chat} />
        </aside>
        <main className="pip-main">
          <div className="pip-toolbar">
            <div className="flex items-center gap-2">
              <span className="pip-brand-icon">
                <Sparkles size={17} />
              </span>
              <h1>POS Order Relay Assistant</h1>
            </div>
            <Sheet open={historyOpen} onOpenChange={setHistoryOpen}>
              <SheetTrigger asChild>
                <Button variant="ghost" size="sm" className="md:hidden">
                  <History />
                  Chats
                </Button>
              </SheetTrigger>
              <SheetContent side="left" aria-describedby={undefined}>
                <SheetHeader>
                  <SheetTitle>Conversations</SheetTitle>
                </SheetHeader>
                <ConversationList
                  chat={chat}
                  onDone={() => setHistoryOpen(false)}
                />
              </SheetContent>
            </Sheet>
            <span className="pip-mode">
              <MessageCircle size={14} />
              {mode}
            </span>
          </div>
          <div className="pip-conversation" data-empty={empty}>
            {empty && <AssistantWelcome animateGreeting={firstWelcome} />}
            {hasMessages && (
              <div className="pip-scroll">
                <AssistantTranscript conversation={chat.current} />
              </div>
            )}
            <AssistantComposer chat={chat} />
            {empty && (
              <section
                aria-label="Suggested questions"
                className="pip-suggestions"
              >
                <h3>Suggested questions</h3>
                <AssistantPresets disabled={chat.disabled} onAsk={chat.send} />
              </section>
            )}
          </div>
        </main>
      </div>
    </div>
  );
}
