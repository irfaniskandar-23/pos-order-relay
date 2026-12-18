import { useState } from "react";
import { Calendar } from "@/components/ui/calendar";
import {
  Popover,
  PopoverAnchor,
  PopoverContent,
} from "@/components/ui/popover";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectSeparator,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { periodTitle, type Period } from "@/lib/period";
import { malaysianDate } from "@/lib/time";

const pickADate = "pickADate";

const pickedDate = "pickedDate";

export type PeriodPickerProps = {
  period: Period;
  date: string | undefined;
  countedAt: string | undefined;
  onPeriod: (period: Period) => void;
  onDate: (date: string) => void;
};

/** "2026-12-11" as a calendar day; the page treats calendar days as Malaysian dates. */
function asDay(date: string) {
  const [year, month, day] = date.split("-").map(Number);
  return new Date(year, month - 1, day);
}

function asDate(day: Date) {
  const month = String(day.getMonth() + 1).padStart(2, "0");
  const dayOfMonth = String(day.getDate()).padStart(2, "0");
  return `${day.getFullYear()}-${month}-${dayOfMonth}`;
}

function isPeriod(value: string): value is Period {
  return (
    value === "lastHour" ||
    value === "today" ||
    value === "yesterday" ||
    value === "last7Days"
  );
}

/** The period, or a picked Malaysian date up to today, which replaces it (screens spec, Filters and search). */
export function PeriodPicker({
  period,
  date,
  countedAt,
  onPeriod,
  onDate,
}: PeriodPickerProps) {
  const [calendarOpen, setCalendarOpen] = useState(false);

  let value: string = period;
  let selectedDay: Date | undefined = undefined;
  if (date !== undefined) {
    value = pickedDate;
    selectedDay = asDay(date);
  }
  let laterDays: { after: Date } | undefined = undefined;
  if (countedAt !== undefined) {
    laterDays = { after: asDay(malaysianDate(countedAt)) };
  }
  const hasDate = date !== undefined;
  const isSet = period !== "today" || hasDate;

  function choose(choice: string) {
    if (choice === pickADate) {
      setCalendarOpen(true);
      return;
    }
    if (isPeriod(choice)) {
      onPeriod(choice);
    }
  }

  function pick(day: Date | undefined) {
    if (day === undefined) {
      return;
    }
    onDate(asDate(day));
    setCalendarOpen(false);
  }

  return (
    <Popover open={calendarOpen} onOpenChange={setCalendarOpen}>
      <PopoverAnchor asChild>
        <div>
          <Select value={value} onValueChange={choose}>
            <SelectTrigger
              aria-label="Period"
              data-set={isSet}
              className="w-auto"
            >
              <span className="text-muted-foreground" aria-hidden="true">
                Period ·
              </span>
              <span className="font-semibold">
                <SelectValue />
              </span>
            </SelectTrigger>
            <SelectContent position="popper">
              <SelectItem value="lastHour">Last hour</SelectItem>
              <SelectItem value="today">Today</SelectItem>
              <SelectItem value="yesterday">Yesterday</SelectItem>
              <SelectItem value="last7Days">Last 7 days</SelectItem>
              <SelectSeparator />
              {hasDate && (
                <SelectItem value={pickedDate}>
                  {periodTitle(period, date, undefined)}
                </SelectItem>
              )}
              <SelectItem value={pickADate}>Pick a date…</SelectItem>
            </SelectContent>
          </Select>
        </div>
      </PopoverAnchor>
      <PopoverContent className="w-auto p-0" align="start">
        <Calendar
          mode="single"
          selected={selectedDay}
          onSelect={pick}
          disabled={laterDays}
          defaultMonth={selectedDay}
        />
      </PopoverContent>
    </Popover>
  );
}
