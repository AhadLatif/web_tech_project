import { useEffect, useId, useRef } from "react";
import * as Label from "@radix-ui/react-label";
import { Controller, useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { toast } from "sonner";
import { z } from "zod";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { RoleSelect, type SelectOption } from "./RoleSelect";
import {
  extractFieldError,
  getApiErrorMessage,
  type CollaboratorRole,
  type PermissionDto,
  type UpsertPermissionRequest,
} from "./sharingApi";

const inviteSchema = z.object({
  email: z
    .string()
    .trim()
    .min(1, "Enter an email address.")
    .email("Enter a valid email address."),
  role: z.enum(["Viewer", "Editor"]),
});

type InviteFormValues = z.infer<typeof inviteSchema>;

const ROLE_OPTIONS: readonly SelectOption<CollaboratorRole>[] = [
  { value: "Viewer", label: "Viewer" },
  { value: "Editor", label: "Editor" },
];

interface InviteCollaboratorFormProps {
  isPending: boolean;
  onInvite: (payload: UpsertPermissionRequest) => Promise<PermissionDto>;
}

export function InviteCollaboratorForm({
  isPending,
  onInvite,
}: InviteCollaboratorFormProps) {
  const emailId = useId();
  const roleId = useId();
  const emailErrorId = useId();
  const roleErrorId = useId();
  const isMountedRef = useRef(true);

  useEffect(() => {
    isMountedRef.current = true;
    return () => {
      isMountedRef.current = false;
    };
  }, []);

  const {
    register,
    control,
    handleSubmit,
    setError,
    clearErrors,
    reset,
    formState: { errors },
  } = useForm<InviteFormValues>({
    resolver: zodResolver(inviteSchema),
    defaultValues: {
      email: "",
      role: "Viewer",
    },
  });

  const emailError = errors.email?.message ?? errors.root?.message;
  const roleError = errors.role?.message;

  const emailField = register("email", {
    onChange: () => {
      if (errors.root) {
        clearErrors("root");
      }
    },
  });

  async function onSubmit(values: InviteFormValues) {
    clearErrors();
    try {
      const saved = await onInvite({
        email: values.email.trim(),
        role: values.role,
      });
      toast.success(`Shared with ${saved.displayName} as ${saved.role}.`);
      if (isMountedRef.current) {
        reset({ email: "", role: values.role });
      }
    } catch (error) {
      const fallbackMessage = "Could not invite collaborator. Try again.";
      // If the dialog closed before the request settled, surface the failure via toast
      // instead of dropping the error silently.
      if (!isMountedRef.current) {
        toast.error(getApiErrorMessage(error, fallbackMessage));
        return;
      }

      const emailServerError = extractFieldError(error, "email");
      if (emailServerError) {
        setError("email", { type: "server", message: emailServerError });
        return;
      }

      const roleServerError = extractFieldError(error, "role");
      if (roleServerError) {
        setError("role", { type: "server", message: roleServerError });
        return;
      }

      setError("root", {
        type: "server",
        message: getApiErrorMessage(error, fallbackMessage),
      });
    }
  }

  return (
    <form
      noValidate
      onSubmit={(event) => void handleSubmit(onSubmit)(event)}
      className="space-y-2"
      aria-label="Invite collaborator"
    >
      <Label.Root
        htmlFor={emailId}
        className="block text-sm font-medium text-ink"
      >
        Add people
      </Label.Root>
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
        <Input
          id={emailId}
          type="email"
          autoComplete="email"
          placeholder="teammate@university.edu"
          disabled={isPending}
          aria-invalid={Boolean(emailError)}
          aria-describedby={emailError ? emailErrorId : undefined}
          className="flex-1"
          {...emailField}
        />
        <div className="flex items-center gap-2">
          <Controller
            control={control}
            name="role"
            render={({ field }) => (
              <RoleSelect
                id={roleId}
                name={field.name}
                ariaLabel="Collaborator role"
                ariaInvalid={Boolean(roleError)}
                ariaDescribedBy={roleError ? roleErrorId : undefined}
                value={field.value}
                options={ROLE_OPTIONS}
                onValueChange={(nextRole) => {
                  clearErrors("role");
                  field.onChange(nextRole);
                }}
                disabled={isPending}
                className="w-28"
              />
            )}
          />
          <Button type="submit" disabled={isPending} className="shrink-0">
            {isPending ? "Inviting…" : "Invite"}
          </Button>
        </div>
      </div>
      {emailError && (
        <p id={emailErrorId} role="alert" className="text-xs text-danger">
          {emailError}
        </p>
      )}
      {roleError && (
        <p id={roleErrorId} role="alert" className="text-xs text-danger">
          {roleError}
        </p>
      )}
    </form>
  );
}
