import { useState, type ReactNode } from "react";
import { CheckIcon, ChevronsUpDown } from "lucide-react";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
  CommandSeparator,
} from "@/components/ui/command";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";

const notSetUp = "notSetUp";

const notSetUpLabel = "Stores not set up yet";

export type PickerMerchant = {
  merchantId: number;
  name: string;
};

export type MerchantPickerProps = {
  merchants: PickerMerchant[];
  selected: string | undefined;
  onPick: (merchant: string | undefined) => void;
};

function merchantLabel(merchant: PickerMerchant) {
  return `${merchant.merchantId} – ${merchant.name}`;
}

function selectedLabel(
  merchants: PickerMerchant[],
  selected: string | undefined,
) {
  if (selected === undefined) {
    return "All merchants";
  }
  if (selected === notSetUp) {
    return notSetUpLabel;
  }
  const merchant = merchants.find(
    (candidate) => String(candidate.merchantId) === selected,
  );
  if (merchant === undefined) {
    return `Merchant ${selected}`;
  }
  return merchantLabel(merchant);
}

/** Picks the merchant that scopes the whole page; searched in the browser, no counts (screens spec; dark mode spec, decision 4). */
export function MerchantPicker({
  merchants,
  selected,
  onPick,
}: MerchantPickerProps) {
  const [open, setOpen] = useState(false);

  function pick(merchant: string | undefined) {
    onPick(merchant);
    setOpen(false);
  }

  const items: ReactNode[] = [];
  for (const merchant of merchants) {
    const value = String(merchant.merchantId);
    const isSelected = value === selected;
    items.push(
      <CommandItem
        key={value}
        value={merchantLabel(merchant)}
        onSelect={() => pick(value)}
      >
        {merchantLabel(merchant)}
        {isSelected && <CheckIcon className="ml-auto" />}
      </CommandItem>,
    );
  }
  const allSelected = selected === undefined;
  const notSetUpSelected = selected === notSetUp;
  const label = selectedLabel(merchants, selected);
  let variant: "outline" | "secondary" = "outline";
  let look = "";
  if (!allSelected) {
    variant = "secondary";
    look = "border-primary bg-selection hover:bg-selection border-2 px-[9px]";
  }

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button
          variant={variant}
          size="lg"
          role="combobox"
          aria-expanded={open}
          aria-label={`Merchant, ${label}`}
          className={cn("max-w-full justify-between gap-2", look)}
        >
          <span className="truncate text-base">
            <span className="text-muted-foreground">Merchant</span> ·{" "}
            <span className="font-semibold">{label}</span>
          </span>
          <ChevronsUpDown className="opacity-50" />
        </Button>
      </PopoverTrigger>
      <PopoverContent className="w-80 p-0" align="start">
        <Command>
          <CommandInput placeholder="Search by number or name" />
          <CommandList>
            <CommandEmpty>No merchant matches.</CommandEmpty>
            <CommandGroup>
              <CommandItem
                value="All merchants"
                onSelect={() => pick(undefined)}
              >
                All merchants
                {allSelected && <CheckIcon className="ml-auto" />}
              </CommandItem>
              {items}
            </CommandGroup>
            <CommandSeparator />
            <CommandGroup heading="Not set up">
              <CommandItem
                value={notSetUpLabel}
                onSelect={() => pick(notSetUp)}
              >
                {notSetUpLabel}
                {notSetUpSelected && <CheckIcon className="ml-auto" />}
              </CommandItem>
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
