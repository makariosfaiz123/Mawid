"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArchiveIcon, PencilIcon, PlusIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { z } from "zod";
import { ConfirmDialog } from "@/components/confirm-dialog";
import {
  AreaField,
  SelectField,
  TextField,
  showServerErrors,
} from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { nameRule } from "@/features/auth/schemas";
import { useDuration } from "@/hooks/use-duration";
import { useErrorMessage } from "@/hooks/use-error-message";
import {
  archiveService,
  saveService,
  servicesQuery,
  type OwnerService,
} from "@/lib/api/owner";
import { formatPrice } from "@/lib/format";
import { ArchivedList } from "./archived-list";
import { EditorDialog } from "./editor-dialog";
import { EmptyState } from "./empty-state";
import { useOwner } from "./owner-context";
import { PageHeading } from "./page-heading";
import { parsePrice } from "./price";

/** 15 minutes to 8 hours in quarter hours, as the API allows. */
const DURATIONS = Array.from({ length: 32 }, (_, index) => (index + 1) * 15);

const schema = z.object({
  name: nameRule,
  description: z.string().trim().max(300, "serverRejected"),
  durationMinutes: z.string(),
  price: z.string().refine((value) => parsePrice(value) !== null, "price"),
});
type Values = z.infer<typeof schema>;

function ServiceDialog({
  service,
  onClose,
}: {
  service: OwnerService | null;
  onClose: () => void;
}) {
  const t = useTranslations("owner.services");
  const duration = useDuration();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      name: service?.name ?? "",
      description: service?.description ?? "",
      durationMinutes: String(service?.durationMinutes ?? 30),
      price: service ? String(service.price) : "",
    },
  });
  const { errors } = form.formState;

  const save = useMutation({
    mutationFn: saveService,
    networkMode: "always",
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries(servicesQuery);
      toast.success(t("saved", { name: saved.name }));
      onClose();
    },
    onError: (error) =>
      showServerErrors(form, error, [
        "name",
        "description",
        "durationMinutes",
        "price",
      ]),
  });

  return (
    <EditorDialog
      title={service ? t("edit") : t("add")}
      onClose={onClose}
      pending={save.isPending}
      error={save.isError ? errorMessage(save.error) : undefined}
      onSubmit={form.handleSubmit((values) =>
        save.mutate({
          id: service?.id ?? null,
          name: values.name,
          description: values.description || null,
          durationMinutes: Number(values.durationMinutes),
          price: parsePrice(values.price),
          isActive: service?.isActive ?? true,
        }),
      )}
    >
      <TextField
        {...form.register("name")}
        id="service-name"
        label={t("name")}
        error={errors.name?.message}
        maxLength={100}
        autoComplete="off"
      />
      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
        <SelectField
          {...form.register("durationMinutes")}
          id="service-duration"
          label={t("duration")}
          error={errors.durationMinutes?.message}
        >
          {DURATIONS.map((minutes) => (
            <option key={minutes} value={minutes}>
              {duration(minutes)}
            </option>
          ))}
        </SelectField>
        <TextField
          {...form.register("price")}
          id="service-price"
          label={t("price")}
          hint={t("priceHint")}
          error={errors.price?.message}
          ltr
          inputMode="decimal"
          maxLength={12}
          autoComplete="off"
        />
      </div>
      <AreaField
        {...form.register("description")}
        id="service-description"
        label={t("description")}
        hint={t("descriptionHint")}
        error={errors.description?.message}
        maxLength={300}
      />
    </EditorDialog>
  );
}

export function ServicesPage() {
  const t = useTranslations("owner.services");
  const locale = useLocale();
  const duration = useDuration();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const { business } = useOwner();
  const services = useQuery(servicesQuery);
  const [editing, setEditing] = useState<OwnerService | "new" | null>(null);
  const [archiving, setArchiving] = useState<OwnerService | null>(null);

  const refresh = () => queryClient.invalidateQueries(servicesQuery);
  const archive = useMutation({
    mutationFn: archiveService,
    networkMode: "always",
    onSuccess: async () => {
      await refresh();
      toast.success(t("archived", { name: archiving?.name ?? "" }));
      setArchiving(null);
    },
  });
  const restore = useMutation({
    mutationFn: saveService,
    networkMode: "always",
    onSuccess: async (saved) => {
      await refresh();
      toast.success(t("restored", { name: saved.name }));
    },
    onError: (error) => toast.error(errorMessage(error)),
  });

  const active = services.data?.filter((service) => service.isActive) ?? [];
  const archived = services.data?.filter((service) => !service.isActive) ?? [];
  const add = (
    <Button size="lg" variant="sun" onClick={() => setEditing("new")}>
      <PlusIcon aria-hidden />
      {t("add")}
    </Button>
  );

  return (
    <>
      <PageHeading title={t("title")} text={t("text")}>
        {active.length > 0 && add}
      </PageHeading>

      {services.isError && !services.data ? (
        <LoadFailed error={services.error} onRetry={() => services.refetch()} />
      ) : !services.data ? (
        <div aria-busy className="flex flex-col gap-3">
          {Array.from({ length: 3 }, (_, index) => (
            <Skeleton key={index} className="h-20 rounded-2xl" />
          ))}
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
        <ul className="divide-y overflow-hidden rounded-3xl bg-card shadow-card">
          {active.map((service) => (
            <li
              key={service.id}
              className="flex flex-wrap items-center gap-x-4 gap-y-1 px-5 py-4 sm:px-7"
            >
              <div className="min-w-0 flex-1 basis-48">
                <h2 className="font-sans text-lg font-semibold wrap-anywhere">
                  <bdi>{service.name}</bdi>
                </h2>
                <p className="text-sm text-muted-foreground">
                  {duration(service.durationMinutes)}
                </p>
                {service.description && (
                  <p className="mt-1 max-w-prose text-sm wrap-anywhere text-muted-foreground">
                    <bdi>{service.description}</bdi>
                  </p>
                )}
              </div>
              <p className="shrink-0 font-heading text-lg font-bold">
                {formatPrice(service.price, locale)}
              </p>
              <div className="ms-auto -me-2 flex shrink-0">
                <Button
                  variant="ghost"
                  size="icon"
                  aria-label={t("editName", { name: service.name })}
                  title={t("edit")}
                  onClick={() => setEditing(service)}
                >
                  <PencilIcon aria-hidden />
                </Button>
                <Button
                  variant="ghost"
                  size="icon"
                  aria-label={t("archiveName", { name: service.name })}
                  title={t("archive")}
                  onClick={() => {
                    archive.reset();
                    setArchiving(service);
                  }}
                >
                  <ArchiveIcon aria-hidden />
                </Button>
              </div>
            </li>
          ))}
        </ul>
      )}

      <ArchivedList
        title={t("archivedTitle")}
        items={archived}
        busyId={restore.isPending ? (restore.variables.id ?? "") : undefined}
        onRestore={(id) => {
          const service = archived.find((item) => item.id === id);
          if (service) {
            const { name, description, durationMinutes, price } = service;
            restore.mutate({
              id,
              name,
              description,
              durationMinutes,
              price,
              isActive: true,
            });
          }
        }}
      />

      {editing && (
        <ServiceDialog
          service={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
        />
      )}
      <ConfirmDialog
        open={archiving !== null}
        onClose={() => setArchiving(null)}
        title={t("archiveTitle", { name: archiving?.name ?? "" })}
        text={t("archiveText")}
        confirmLabel={t("archive")}
        pendingLabel={t("archiving")}
        pending={archive.isPending}
        error={archive.isError ? errorMessage(archive.error) : undefined}
        onConfirm={() => archiving && archive.mutate(archiving.id)}
      />
    </>
  );
}
