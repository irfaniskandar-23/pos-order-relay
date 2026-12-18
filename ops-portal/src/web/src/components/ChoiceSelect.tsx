import type { ReactNode } from "react";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectSeparator,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";

/** Radix's Select can't hold an empty value, so "all" stands for no filter. */
const all = "all";

export type Choice = {
  value: string;
  label: string;
  icon: ReactNode;
  separatorBefore: boolean;
  indented: boolean;
};

export type ChoiceSelectProps = {
  label: string;
  allLabel: string;
  value: string | undefined;
  choices: Choice[];
  disabledText: string | undefined;
  onChange: (value: string | undefined) => void;
};

/** One filter list, with "All …" first; disabled, it says what to pick first (screens spec, Filters and search). */
export function ChoiceSelect({
  label,
  allLabel,
  value,
  choices,
  disabledText,
  onChange,
}: ChoiceSelectProps) {
  let selected = all;
  if (value !== undefined) {
    selected = value;
  }
  const disabled = disabledText !== undefined;
  if (disabled) {
    selected = "";
  }
  const isSet = value !== undefined && !disabled;

  function change(next: string) {
    if (next === all) {
      onChange(undefined);
      return;
    }
    onChange(next);
  }

  const items: ReactNode[] = [];
  for (const choice of choices) {
    if (choice.separatorBefore) {
      items.push(<SelectSeparator key={`${choice.value}-separator`} />);
    }
    let className: string | undefined = undefined;
    if (choice.indented) {
      className = "pl-6";
    }
    items.push(
      <SelectItem key={choice.value} value={choice.value} className={className}>
        {choice.icon}
        {choice.label}
      </SelectItem>,
    );
  }

  return (
    <Select value={selected} onValueChange={change} disabled={disabled}>
      <SelectTrigger aria-label={label} data-set={isSet} className="w-auto">
        <span className="text-muted-foreground" aria-hidden="true">
          {label} ·
        </span>
        <span className="font-semibold *:data-[slot=select-value]:flex *:data-[slot=select-value]:items-center *:data-[slot=select-value]:gap-1.5">
          <SelectValue placeholder={disabledText} />
        </span>
      </SelectTrigger>
      <SelectContent position="popper">
        <SelectItem value={all}>{allLabel}</SelectItem>
        {items}
      </SelectContent>
    </Select>
  );
}
