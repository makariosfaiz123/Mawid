"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArchiveIcon, ArrowRightIcon, PencilIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useState, type ReactNode } from "react";
import { toast } from "sonner";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { FormAlert } from "@/components/form-alert";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useErrorMessage } from "@/hooks/use-error-message";
import { Link, useRouter } from "@/i18n/navigation";
import {
  archiveStaff,
  businessQuery,
  servicesQuery,
  setStaffServices,
  staffQuery,
  type OwnerService,
  type OwnerStaff,
} from "@/lib/api/owner";
import { HoursEditor } from "./hours-editor";
import { PageHeading } from "./page-heading";
import { SaveBar } from "./save-bar";
import { ServicePicker } from "./service-picker";
import { StaffDialog } from "./staff-dialog";
import { TimeOff } from "./time-off";

function Section({
  title,
  text,
  children,
}: {
  title: string;
  text: string;
  children: ReactNode;
}) {
  return (
    <section className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
      <h2 className="text-xl font-bold sm:text-2xl">{title}</h2>
      <p className="mt-1 mb-5 max-w-prose text-muted-foreground">{text}</p>
      {children}
    </section>
  );
}

function StaffServices({
  person,
  services,
}: {
  person: OwnerStaff;
  services: readonly OwnerService[];
}) {
  const t = useTranslations("owner.staff");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<string[] | null>(null);
  const saved = services
    .map(({ id }) => id)
    .filter((id) => person.serviceIds.includes(id));
  const selected = draft ?? saved;
  const isChanged =
    selected.length !== saved.length ||
    selected.some((id) => !saved.includes(id));

  const save = useMutation({
    mutationFn: (ids: string[]) => setStaffServices(person.id, ids),
    networkMode: "always",
    onSuccess: async () => {
      await queryClient.invalidateQueries(staffQuery);
      setDraft(null);
      toast.success(t("servicesSaved"));
    },
  });

  if (services.length === 0) {
    return (
      <Button asChild variant="outline" className="bg-card">
        <Link href="/dashboard/services">{t("addServicesFirst")}</Link>
      </Button>
    );
  }
  return (
    <>
      <ServicePicker
        label={t("servicesLabel")}
        services={services}
        selected={selected}
        onChange={setDraft}
      />
      {save.isError && draft && (
        <div className="mt-4">
          <FormAlert>{errorMessage(save.error)}</FormAlert>
        </div>
      )}
      <SaveBar
        visible={isChanged}
        pending={save.isPending}
        onSave={() => save.mutate(selected)}
        onReset={() => {
          save.reset();
          setDraft(null);
        }}
      />
    </>
  );
}

export function StaffDetails({ id }: { id: string }) {
  const t = useTranslations("owner.staff");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const router = useRouter();
  const staff = useQuery(staffQuery);
  const services = useQuery(servicesQuery);
  const business = useQuery(businessQuery);
  const [editing, setEditing] = useState(false);
  const [archiving, setArchiving] = useState(false);
  const person = staff.data?.find((item) => item.id === id);

  const archive = useMutation({
    mutationFn: archiveStaff,
    networkMode: "always",
    onSuccess: async () => {
      await queryClient.invalidateQueries(staffQuery);
      toast.success(t("archived", { name: person?.name ?? "" }));
      router.replace("/dashboard/staff");
    },
  });

  const failed = [staff, services, business].find(
    (query) => query.isError && !query.data,
  );
  if (failed) {
    return <LoadFailed error={failed.error} onRetry={() => failed.refetch()} />;
  }
  if (!staff.data || !services.data || !business.data) {
    return (
      <div aria-busy className="flex flex-col gap-5">
        <Skeleton className="h-12 w-64 max-w-full" />
        <Skeleton className="h-40 rounded-3xl" />
        <Skeleton className="h-96 rounded-3xl" />
      </div>
    );
  }

  const back = (
    <Link
      href="/dashboard/staff"
      className="-ms-2 mb-2 inline-flex min-h-11 items-center gap-2 rounded-lg px-2 font-medium text-primary outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50"
    >
      <ArrowRightIcon aria-hidden className="size-4 ltr:-scale-x-100" />
      {t("title")}
    </Link>
  );
  if (!person) {
    return (
      <>
        {back}
        <PageHeading title={t("notFound")} text={t("notFoundText")} />
      </>
    );
  }

  return (
    <>
      {back}
      <PageHeading title={<bdi>{person.name}</bdi>}>
        <div className="flex flex-wrap gap-2">
          <Button
            variant="outline"
            className="bg-card"
            onClick={() => setEditing(true)}
          >
            <PencilIcon aria-hidden />
            {t("edit")}
          </Button>
          {person.isActive && (
            <Button
              variant="ghost"
              onClick={() => {
                archive.reset();
                setArchiving(true);
              }}
            >
              <ArchiveIcon aria-hidden />
              {t("archive")}
            </Button>
          )}
        </div>
      </PageHeading>

      <div className="flex flex-col gap-6">
        {!person.isActive && (
          <FormAlert tone="info">{t("isArchived")}</FormAlert>
        )}
        <Section title={t("servicesTitle")} text={t("servicesText")}>
          <StaffServices
            person={person}
            services={services.data.filter(({ isActive }) => isActive)}
          />
        </Section>
        <Section title={t("hoursTitle")} text={t("hoursText")}>
          <HoursEditor staffId={person.id} />
        </Section>
        <Section title={t("timeOffTitle")} text={t("timeOffText")}>
          <TimeOff staffId={person.id} timeZone={business.data.timeZoneId} />
        </Section>
      </div>

      {editing && (
        <StaffDialog person={person} onClose={() => setEditing(false)} />
      )}
      <ConfirmDialog
        open={archiving}
        onClose={() => setArchiving(false)}
        title={t("archiveTitle", { name: person.name })}
        text={t("archiveText")}
        confirmLabel={t("archive")}
        pendingLabel={t("archiving")}
        pending={archive.isPending}
        error={archive.isError ? errorMessage(archive.error) : undefined}
        onConfirm={() => archive.mutate(person.id)}
      />
    </>
  );
}
