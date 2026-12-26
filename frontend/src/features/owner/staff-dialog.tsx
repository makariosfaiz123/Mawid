"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { z } from "zod";
import { TextField, showServerErrors } from "@/components/form-fields";
import { nameRule } from "@/features/auth/schemas";
import { useErrorMessage } from "@/hooks/use-error-message";
import {
  saveStaff,
  setStaffServices,
  staffQuery,
  type OwnerService,
  type OwnerStaff,
} from "@/lib/api/owner";
import { EditorDialog } from "./editor-dialog";
import { ServicePicker } from "./service-picker";

const schema = z.object({
  name: nameRule,
  phone: z.string().trim().max(20, "serverRejected"),
});
type Values = z.infer<typeof schema>;

/** Adds a person with their services, or edits the name and phone of an existing one. */
export function StaffDialog({
  person,
  services = [],
  onClose,
  onCreated,
}: {
  person: OwnerStaff | null;
  services?: readonly OwnerService[];
  onClose: () => void;
  onCreated?: (id: string) => void;
}) {
  const t = useTranslations("owner.staff");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  // Most small shops have people who do everything, so everything starts selected.
  const [selected, setSelected] = useState(services.map(({ id }) => id));
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { name: person?.name ?? "", phone: person?.phone ?? "" },
  });
  const { errors } = form.formState;

  const save = useMutation({
    mutationFn: async (values: Values) => {
      const saved = await saveStaff({
        id: person?.id ?? null,
        name: values.name,
        phone: values.phone || null,
        isActive: person?.isActive ?? true,
      });
      if (!person && selected.length > 0) {
        // The person exists by now. If this part fails, their own page shows the services as not chosen yet.
        await setStaffServices(saved.id, selected).catch((error: unknown) =>
          toast.error(errorMessage(error)),
        );
      }
      return saved;
    },
    networkMode: "always",
    onSuccess: async (saved) => {
      await queryClient.invalidateQueries(staffQuery);
      toast.success(t("saved", { name: saved.name }));
      onClose();
      if (!person) onCreated?.(saved.id);
    },
    onError: (error) => showServerErrors(form, error, ["name", "phone"]),
  });

  return (
    <EditorDialog
      title={person ? t("edit") : t("add")}
      onClose={onClose}
      pending={save.isPending}
      error={save.isError ? errorMessage(save.error) : undefined}
      onSubmit={form.handleSubmit((values) => save.mutate(values))}
    >
      <TextField
        {...form.register("name")}
        id="staff-name"
        label={t("name")}
        hint={t("nameHint")}
        error={errors.name?.message}
        maxLength={100}
        autoComplete="off"
      />
      <TextField
        {...form.register("phone")}
        id="staff-phone"
        label={t("phone")}
        hint={t("phoneHint")}
        error={errors.phone?.message}
        ltr
        type="tel"
        inputMode="tel"
        maxLength={20}
        autoComplete="off"
      />
      {!person && services.length > 0 && (
        <div>
          <p className="mb-3 text-sm font-medium">{t("servicesLabel")}</p>
          <ServicePicker
            label={t("servicesLabel")}
            services={services}
            selected={selected}
            onChange={setSelected}
          />
        </div>
      )}
    </EditorDialog>
  );
}
