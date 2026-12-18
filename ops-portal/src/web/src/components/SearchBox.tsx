import { useState, type FormEvent } from "react";
import { SearchIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

export type SearchBoxProps = {
  orderId: string | undefined;
  onSearch: (orderId: string | undefined) => void;
};

/** Finds one order by its short no., platform order ID or POS order no. (screens spec, Filters and search). */
export function SearchBox({ orderId, onSearch }: SearchBoxProps) {
  let startText = "";
  if (orderId !== undefined) {
    startText = orderId;
  }
  const [text, setText] = useState(startText);

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmed = text.trim();
    if (trimmed === "") {
      onSearch(undefined);
      return;
    }
    onSearch(trimmed);
  }

  return (
    <form
      role="search"
      onSubmit={submit}
      className="flex w-full max-w-[34rem] shrink-0 gap-2"
    >
      <Input
        className="tabular-nums"
        aria-label="Search orders"
        placeholder="Order no. (GF-720), platform order ID or POS order no."
        value={text}
        onChange={(event) => setText(event.target.value)}
      />
      <Button type="submit" variant="outline">
        <SearchIcon aria-hidden="true" />
        Search
      </Button>
    </form>
  );
}
