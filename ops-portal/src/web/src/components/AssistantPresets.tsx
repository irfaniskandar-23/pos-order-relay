import { ArrowUpRight, BookOpen, Route, Store, TimerReset } from "lucide-react";
import { Button } from "@/components/ui/button";
import { assistantTopics } from "@/lib/assistantTopics";

const icons = [Store, TimerReset, BookOpen, Route];

type AssistantPresetsProps = {
  disabled: boolean;
  onAsk: (question: string) => void;
};

export function AssistantPresets({ disabled, onAsk }: AssistantPresetsProps) {
  return (
    <div className="pip-presets">
      {assistantTopics.map((topic, index) => {
        const Icon = icons[index];
        return (
          <Button
            key={topic.id}
            className="pip-preset"
            variant="outline"
            disabled={disabled}
            onClick={() => onAsk(topic.question)}
          >
            <span className="pip-preset-top">
              <span className="pip-topic-icon" data-topic={topic.id}>
                <Icon aria-hidden="true" />
              </span>
              <span>{topic.title}</span>
              <ArrowUpRight className="pip-launch" aria-hidden="true" />
            </span>
            <span className="pip-question">{topic.question}</span>
          </Button>
        );
      })}
    </div>
  );
}
