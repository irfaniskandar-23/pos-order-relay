import { ChoiceSelect, type Choice } from "@/components/ChoiceSelect";
import { PeriodPicker } from "@/components/PeriodPicker";
import { SearchBox } from "@/components/SearchBox";
import { Button } from "@/components/ui/button";
import type { Period } from "@/lib/period";
import {
  allowsReason,
  reasonsFor,
  statusChoices,
  toneStroke,
} from "@/lib/statuses";

export type FilterMerchant = {
  merchantId: number;
  stores: { storeId: string; name: string }[];
};

export type FilterReason = {
  code: string;
  title: string;
  statuses: string[];
};

export type FiltersBarProps = {
  period: Period;
  date: string | undefined;
  countedAt: string | undefined;
  merchant: string | undefined;
  merchants: FilterMerchant[];
  store: string | undefined;
  platform: string | undefined;
  status: string[];
  reasons: FilterReason[];
  cause: string[];
  orderId: string | undefined;
  onPeriod: (period: Period) => void;
  onDate: (date: string) => void;
  onPlatform: (platform: string | undefined) => void;
  onStore: (store: string | undefined) => void;
  onStatus: (status: string[]) => void;
  onCause: (cause: string[]) => void;
  onSearch: (orderId: string | undefined) => void;
  onClear: () => void;
};

const platformChoices: Choice[] = [
  {
    value: "grab",
    label: "GrabFood",
    icon: null,
    separatorBefore: false,
    indented: false,
  },
];

const kindsOfNeedsAttention = ["FAILED", "REJECTED", "REQUIRE_SETUP", "stuck"];

function statusChoiceList(): Choice[] {
  const choices: Choice[] = [];
  for (const choice of statusChoices) {
    const isKind = kindsOfNeedsAttention.includes(choice.value);
    const Icon = choice.icon;
    choices.push({
      value: choice.value,
      label: choice.label,
      icon: <Icon aria-hidden="true" className={toneStroke[choice.tone]} />,
      separatorBefore: choice.value === "needsAttention",
      indented: isKind,
    });
  }
  return choices;
}

function storeChoices(
  merchants: FilterMerchant[],
  merchant: string | undefined,
): Choice[] {
  const picked = merchants.find(
    (candidate) => String(candidate.merchantId) === merchant,
  );
  if (picked === undefined) {
    return [];
  }
  const choices: Choice[] = [];
  for (const store of picked.stores) {
    choices.push({
      value: store.storeId,
      label: store.name,
      icon: null,
      separatorBefore: false,
      indented: false,
    });
  }
  return choices;
}

function reasonChoices(reasons: FilterReason[]): Choice[] {
  const choices: Choice[] = [];
  for (const reason of reasons) {
    choices.push({
      value: reason.code,
      label: reason.title,
      icon: null,
      separatorBefore: false,
      indented: false,
    });
  }
  return choices;
}

/** Search and the filters, always visible, in the spec's order (screens spec, Filters and search). */
export function FiltersBar(props: FiltersBarProps) {
  let storeDisabledText: string | undefined = undefined;
  const hasMerchant =
    props.merchant !== undefined && props.merchant !== "notSetUp";
  if (!hasMerchant) {
    storeDisabledText = "Pick a merchant at the top first";
  }
  let status: string | undefined = undefined;
  if (props.status.length > 0) {
    status = props.status[0];
  }

  let reasonDisabledText: string | undefined = undefined;
  if (!allowsReason(props.status)) {
    reasonDisabledText = "Pick Needs attention or Retrying first";
  }
  const fittingReasons = reasonsFor(props.status, props.reasons);
  let cause: string | undefined = undefined;
  if (props.cause.length > 0) {
    cause = props.cause[0];
  }

  function pickCause(value: string | undefined) {
    if (value === undefined) {
      props.onCause([]);
      return;
    }
    props.onCause([value]);
  }

  function pickStatus(value: string | undefined) {
    if (value === undefined) {
      props.onStatus([]);
      return;
    }
    props.onStatus([value]);
  }

  return (
    <section aria-label="Filters" className="flex flex-wrap items-center gap-2">
      <SearchBox
        key={props.orderId}
        orderId={props.orderId}
        onSearch={props.onSearch}
      />
      <PeriodPicker
        period={props.period}
        date={props.date}
        countedAt={props.countedAt}
        onPeriod={props.onPeriod}
        onDate={props.onDate}
      />
      <ChoiceSelect
        label="Platform"
        allLabel="All platforms"
        value={props.platform}
        choices={platformChoices}
        disabledText={undefined}
        onChange={props.onPlatform}
      />
      <ChoiceSelect
        label="Store"
        allLabel="All stores"
        value={props.store}
        choices={storeChoices(props.merchants, props.merchant)}
        disabledText={storeDisabledText}
        onChange={props.onStore}
      />
      <ChoiceSelect
        label="Status"
        allLabel="All statuses"
        value={status}
        choices={statusChoiceList()}
        disabledText={undefined}
        onChange={pickStatus}
      />
      <ChoiceSelect
        label="Reason"
        allLabel="All reasons"
        value={cause}
        choices={reasonChoices(fittingReasons)}
        disabledText={reasonDisabledText}
        onChange={pickCause}
      />
      <Button variant="ghost" onClick={props.onClear}>
        Clear filters
      </Button>
    </section>
  );
}
