"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CopyIcon, PlusIcon, XIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { toast } from "sonner";
import { FormAlert } from "@/components/form-alert";
import { Select } from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Skeleton } from "@/components/ui/skeleton";
import { Switch } from "@/components/ui/switch";
import { useErrorMessage } from "@/hooks/use-error-message";
import { hoursQuery, saveHours } from "@/lib/api/owner";
import { formatClock, formatWeekday } from "@/lib/format";
import { cn } from "@/lib/utils";
import {
  TIMES,
  USUAL_DAY,
  WEEK_DAYS,
  copyDay,
  intervalProblem,
  isSameWeek,
  isValidWeek,
  minutesOf,
  nextInterval,
  toIntervals,
  toWeek,
  type Interval,
  type Week,
} from "./hours";
import { SaveBar } from "./save-bar";

const FRIDAY = 5;
const percent = (time: string) => (minutesOf(time) / (24 * 60)) * 100;

/** The whole day from midnight to midnight, dark at both ends, with the working hours lit. */
function DayTrack({ intervals }: { intervals: readonly Interval[] }) {
  return (
    <div
      aria-hidden
      className="day-track relative h-3 w-full overflow-hidden rounded-full"
    >
      {intervals
        .filter(({ start, end }) => start < end)
        .map(({ start, end }, index) => (
          <span
            key={index}
            className="absolute inset-y-0 rounded-full bg-sun transition-[inset-inline-start,width] duration-300"
            style={{
              insetInlineStart: `${percent(start)}%`,
              width: `${percent(end) - percent(start)}%`,
            }}
          />
        ))}
    </div>
  );
}

function CopyDialog({
  day,
  onClose,
  onCopy,
}: {
  day: number;
  onClose: () => void;
  onCopy: (days: number[]) => void;
}) {
  const t = useTranslations("owner.hours");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const others = WEEK_DAYS.filter((other) => other !== day);
  const [chosen, setChosen] = useState<number[]>(
    others.filter((other) => other !== FRIDAY),
  );

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent showCloseButton={false}>
        <DialogHeader>
          <DialogTitle className="text-xl font-bold">
            {t("copyTitle", { day: formatWeekday(day, locale) })}
          </DialogTitle>
          <DialogDescription className="text-base">
            {t("copyText")}
          </DialogDescription>
        </DialogHeader>
        <div className="flex flex-wrap gap-2">
          {others.map((other) => {
            const isChosen = chosen.includes(other);
            return (
              <button
                key={other}
                type="button"
                aria-pressed={isChosen}
                onClick={() =>
                  setChosen(
                    isChosen
                      ? chosen.filter((item) => item !== other)
                      : [...chosen, other],
                  )
                }
                className={cn(
                  "min-h-11 rounded-full border-2 px-4 font-medium outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
                  isChosen
                    ? "border-primary bg-tint text-tint-foreground"
                    : "border-border text-muted-foreground",
                )}
              >
                {formatWeekday(other, locale)}
              </button>
            );
          })}
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={onClose}>
            {tCommon("cancel")}
          </Button>
          <Button
            variant="sun"
            disabled={chosen.length === 0}
            onClick={() => onCopy(chosen)}
          >
            {t("copy")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

function DayRow({
  day,
  intervals,
  onChange,
  onCopy,
}: {
  day: number;
  intervals: readonly Interval[];
  onChange: (intervals: readonly Interval[]) => void;
  onCopy: () => void;
}) {
  const t = useTranslations("owner.hours");
  const locale = useLocale();
  const name = formatWeekday(day, locale);
  const isOpen = intervals.length > 0;
  const next = nextInterval(intervals);

  const update = (index: number, change: Partial<Interval>) =>
    onChange(
      intervals.map((interval, position) =>
        position === index ? { ...interval, ...change } : interval,
      ),
    );

  return (
    <li className="grid grid-cols-1 gap-x-6 gap-y-3 py-5 md:grid-cols-[9.5rem_minmax(0,1fr)]">
      <div className="flex items-center justify-between gap-4 md:h-11 md:justify-start">
        <Switch
          checked={isOpen}
          onCheckedChange={(checked) => onChange(checked ? [USUAL_DAY] : [])}
          aria-label={t("works", { day: name })}
        />
        <span
          className={cn(
            "text-lg font-semibold max-md:order-first",
            !isOpen && "text-muted-foreground",
          )}
        >
          {name}
        </span>
      </div>
      {!isOpen ? (
        <p className="flex items-center text-muted-foreground md:h-11">
          {t("off")}
        </p>
      ) : (
        <div className="flex min-w-0 flex-col gap-3">
          {intervals.map((interval, index) => {
            const problem = intervalProblem(intervals, index);
            const noteId = `hours-${day}-${index}`;
            const select = (edge: "start" | "end") => (
              <Select
                value={interval[edge]}
                onChange={(event) =>
                  update(index, { [edge]: event.target.value })
                }
                aria-label={t(edge === "start" ? "from" : "to", { day: name })}
                aria-invalid={problem !== null}
                aria-describedby={problem ? noteId : undefined}
                className="sm:max-w-40"
              >
                {TIMES.map((time) => (
                  <option key={time} value={time}>
                    {formatClock(time, locale)}
                  </option>
                ))}
              </Select>
            );
            return (
              <div key={index}>
                <div className="flex items-center gap-2">
                  {select("start")}
                  <span aria-hidden className="text-muted-foreground">
                    –
                  </span>
                  {select("end")}
                  <Button
                    type="button"
                    variant="ghost"
                    size="icon"
                    aria-label={t("remove", {
                      day: name,
                      from: formatClock(interval.start, locale),
                    })}
                    title={t("removeShort")}
                    onClick={() =>
                      onChange(
                        intervals.filter((_, position) => position !== index),
                      )
                    }
                  >
                    <XIcon aria-hidden />
                  </Button>
                </div>
                {problem && (
                  <p
                    id={noteId}
                    role="alert"
                    className="mt-1 text-sm text-destructive"
                  >
                    {t(problem)}
                  </p>
                )}
              </div>
            );
          })}
          <DayTrack intervals={intervals} />
          <div className="-ms-3 flex flex-wrap">
            {next && (
              <Button
                type="button"
                variant="ghost"
                className="px-3 text-primary"
                onClick={() => onChange([...intervals, next])}
              >
                <PlusIcon aria-hidden />
                {t("add")}
              </Button>
            )}
            <Button
              type="button"
              variant="ghost"
              className="px-3 text-primary"
              aria-label={t("copyTitle", { day: name })}
              onClick={onCopy}
            >
              <CopyIcon aria-hidden />
              {t("copyShort")}
            </Button>
          </div>
        </div>
      )}
    </li>
  );
}

export function HoursEditor({ staffId }: { staffId: string }) {
  const t = useTranslations("owner.hours");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const query = useQuery(hoursQuery(staffId));
  const [draft, setDraft] = useState<Week | null>(null);
  const [copying, setCopying] = useState<number | null>(null);

  const save = useMutation({
    mutationFn: (week: Week) => saveHours(staffId, toIntervals(week)),
    networkMode: "always",
    onSuccess: (saved) => {
      queryClient.setQueryData(hoursQuery(staffId).queryKey, saved);
      setDraft(null);
      toast.success(t("saved"));
    },
  });

  if (query.isError && !query.data) {
    return <LoadFailed error={query.error} onRetry={() => query.refetch()} />;
  }
  if (!query.data) return <Skeleton className="h-96 rounded-2xl" />;

  const saved = toWeek(query.data);
  const week = draft ?? saved;
  const isEmpty = WEEK_DAYS.every((day) => week[day].length === 0);

  return (
    <>
      {isEmpty && (
        <div className="mb-2 flex flex-wrap items-center justify-between gap-3 rounded-2xl bg-tint px-5 py-4 text-tint-foreground">
          <p>{t("emptyText")}</p>
          <Button
            type="button"
            variant="sun"
            onClick={() =>
              setDraft(
                copyDay(
                  { ...week, 0: [USUAL_DAY] },
                  0,
                  WEEK_DAYS.filter((day) => day !== FRIDAY),
                ),
              )
            }
          >
            {t("fill")}
          </Button>
        </div>
      )}
      <ul className="divide-y">
        {WEEK_DAYS.map((day) => (
          <DayRow
            key={day}
            day={day}
            intervals={week[day]}
            onChange={(intervals) => setDraft({ ...week, [day]: intervals })}
            onCopy={() => setCopying(day)}
          />
        ))}
      </ul>
      {save.isError && draft && (
        <div className="mt-4">
          <FormAlert>{errorMessage(save.error)}</FormAlert>
        </div>
      )}
      <SaveBar
        visible={!isSameWeek(week, saved)}
        pending={save.isPending}
        disabled={!isValidWeek(week)}
        onSave={() => save.mutate(week)}
        onReset={() => {
          save.reset();
          setDraft(null);
        }}
      />
      {copying !== null && (
        <CopyDialog
          day={copying}
          onClose={() => setCopying(null)}
          onCopy={(days) => {
            setDraft(copyDay(week, copying, days));
            setCopying(null);
          }}
        />
      )}
    </>
  );
}
