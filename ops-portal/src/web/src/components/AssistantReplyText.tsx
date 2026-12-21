import { useState } from "react";

type AssistantReplyTextProps = {
  text: string;
  answeredAt: number;
};

export function AssistantReplyText({
  text,
  answeredAt,
}: AssistantReplyTextProps) {
  const [elapsed] = useState(() => performance.now() - answeredAt);
  const words = text.match(/\s*\S+\s*/g) ?? [];
  const wordInterval = Math.min(32, 1050 / words.length);
  const revealDuration = wordInterval * words.length + 140;

  if (elapsed >= revealDuration || !words.length) return <p>{text}</p>;

  return (
    <p>
      {words.map((word, index) => (
        <span
          key={index}
          className="pip-reply-word"
          style={{ animationDelay: `${index * wordInterval - elapsed}ms` }}
        >
          {word}
        </span>
      ))}
    </p>
  );
}
