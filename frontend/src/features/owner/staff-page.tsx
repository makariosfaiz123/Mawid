"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronLeftIcon, PlusIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { toast } from "sonner";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useErrorMessage } from "@/hooks/use-error-message";
import { Link, useRouter } from "@/i18n/navigation";
import {
  hoursQuery,
  saveStaff,
  servicesQuery,
  staffQuery,
  type OwnerService,
  type OwnerStaff,
} from "@/lib/api/owner";
import { formatNumber } from "@/lib/format";
import { ArchivedList } from "./archived-list";
import { EmptyState } from "./empty-state";
import { WEEK_DAYS } from "./hours";
import { useOwner } from "./owner-context";
import { PageHeading } from "./page-heading";
import { StaffDialog } from "./staff-dialog";

function StaffCard({
  person,
  services,
}: {
  person: OwnerStaff;
  services: readonly OwnerService[];
}) {
  const t = useTranslations("owner.staff");
  const locale = useLocale();
  const hours = useQuery(hoursQuery(person.id));
  const offered = services.filter(({ id }) => person.serviceIds.includes(id));
  const days = WEEK_DAYS.filter((day) =>
    hours.data?.some(({ dayOfWeek }) => dayOfWeek === day),
  ).length;

  return (
    <Link
      href={`/dashboard/staff/${person.id}`}
      className="flex h-full items-center gap-4 rounded-2xl border-2 border-transparent bg-card p-5 shadow-card transition-[border-color,translate] duration-200 outline-none hover:-translate-y-0.5 hover:border-primary/40 focus-visible:ring-3 focus-visible:ring-ring/50"
    >
      <span
        aria-hidden
        className="flex size-14 shrink-0 items-center justify-center rounded-full bg-tint font-heading text-xl font-bold text-tint-foreground"
      >
        {[...person.name][0]}
      </span>
      <span className="min-w-0 flex-1">
        <bdi className="block text-lg font-semibold wrap-anywhere">
          {person.name}
        </bdi>
        <span className="block text-sm text-muted-foreground">
          {offered.length === 0 ? (
            <span className="font-medium text-destructive">
              {t("noServices")}
            </span>
          ) : (
            t("servicesCount", {
              count: offered.length,
              value: formatNumber(offered.length, locale),
            })
          )}
        </span>
        <span className="block text-sm text-muted-foreground">
          {!hours.data ? (
            "\u00a0"
          ) : days === 0 ? (
            <span className="font-medium text-destructive">{t("noHours")}</span>
          ) : (
            t("daysCount", { count: days, value: formatNumber(days, locale) })
          )}
        </span>
      </span>
      <ChevronLeftIcon
        aria-hidden
        className="size-5 shrink-0 text-muted-foreground ltr:-scale-x-100"
      />
    </Link>
  );
}

export function StaffPage() {
  const t = useTranslations("owner.staff");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const router = useRouter();
  const { business } = useOwner();
  const staff = useQuery(staffQuery);
  const services = useQuery(servicesQuery);
  const [adding, setAdding] = useState(false);

  const restore = useMutation({
    mutationFn: saveStaff,
    networkMode: "always",
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries(staffQuery);
      toast.success(t("restored", { name: saved.name }));
    },
    onError: (error) => toast.error(errorMessage(error)),
  });

  const failed = [staff, services].find(
    (query) => query.isError && !query.data,
  );
  const offered = services.data?.filter(({ isActive }) => isActive) ?? [];
  const active = staff.data?.filter(({ isActive }) => isActive) ?? [];
  const archived = staff.data?.filter(({ isActive }) => !isActive) ?? [];
  const add = (
    <Button size="lg" variant="sun" onClick={() => setAdding(true)}>
      <PlusIcon aria-hidden />
      {t("add")}
    </Button>
  );

  return (
    <>
      <PageHeading title={t("title")} text={t("text")}>
        {active.length > 0 && add}
      </PageHeading>

      {failed ? (
        <LoadFailed error={failed.error} onRetry={() => failed.refetch()} />
      ) : !staff.data || !services.data ? (
        <div aria-busy className="grid gap-4 sm:grid-cols-2">
          <Skeleton className="h-28 rounded-2xl" />
          <Skeleton className="h-28 rounded-2xl" />
        </div>
      ) : active.length === 0 ? (
        <EmptyState
          slug={business.slug}
          title={t("emptyTitle")}
          text={t("emptyText")}
        >
          {add}
        </EmptyState>
      ) : (
        <ul className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          {active.map((person) => (
            <li key={person.id}>
              <StaffCard person={person} services={offered} />
            </li>
          ))}
        </ul>
      )}

      <ArchivedList
        title={t("archivedTitle")}
        items={archived}
        busyId={restore.isPending ? (restore.variables.id ?? "") : undefined}
        onRestore={(id) => {
          const person = archived.find((item) => item.id === id);
          if (person) {
            const { name, phone } = person;
            restore.mutate({ id, name, phone, isActive: true });
          }
        }}
      />

      {adding && (
        <StaffDialog
          person={null}
          services={offered}
          onClose={() => setAdding(false)}
          onCreated={(id) => router.push(`/dashboard/staff/${id}`)}
        />
      )}
    </>
  );
}
