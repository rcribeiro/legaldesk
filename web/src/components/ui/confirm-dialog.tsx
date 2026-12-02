import { AlertDialog } from "radix-ui";
import { useCallback, useRef, useState, type ReactNode } from "react";

import { Button } from "@/components/ui/button";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

const confirmMessages = defineMessages({
  "pt-BR": { cancel: "Cancelar" },
  en: { cancel: "Cancel" },
  es: { cancel: "Cancelar" },
});

export type ConfirmOptions = {
  /** A question naming the action and its object, e.g. "Excluir o perfil Estagiário?" */
  title: string;
  /** What happens next, e.g. "Esta ação não pode ser desfeita." */
  description: ReactNode;
  /** The verb on the confirming button ("Excluir", "Restaurar"); never "OK" or "Sim". */
  confirmLabel: string;
  cancelLabel?: string;
  /** Deletes or discards: the confirming button uses the DS danger colour. */
  destructive?: boolean;
};

type Props = ConfirmOptions & {
  open: boolean;
  onAnswer: (confirmed: boolean) => void;
  /** Where focus goes back when the dialog closes (Radix returns it only to its own Trigger). */
  returnFocus?: HTMLElement | null;
};

/**
 * The design system's confirmation dialog (WCAG 2.2 AA): a modal alert dialog with an accessible title and description,
 * focus trapped inside and starting on Cancel, Esc cancels, focus returns to where it was. Use it (usually through
 * {@link useConfirm}) instead of the browser's `window.confirm`, `alert` or `prompt`, which are never used in LegalDesk.
 */
export function ConfirmDialog(props: Props) {
  const { open, onAnswer, title, description, confirmLabel, cancelLabel, destructive, returnFocus } = props;
  const { m } = useI18n(confirmMessages);
  return (
    <AlertDialog.Root open={open} onOpenChange={(next) => !next && onAnswer(false)}>
      <AlertDialog.Portal>
        <AlertDialog.Overlay className="fixed inset-0 z-50 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)]" />
        <AlertDialog.Content
          data-testid="confirm-dialog"
          onCloseAutoFocus={(event) => {
            if (!returnFocus?.isConnected) return;
            event.preventDefault();
            returnFocus.focus();
          }}
          className="fixed top-1/2 left-1/2 z-50 flex w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 flex-col gap-4 rounded-sm border bg-background p-6 text-foreground shadow-[var(--ds-elevation-sm)] outline-none"
        >
          <AlertDialog.Title className="text-base font-semibold">{title}</AlertDialog.Title>
          {/* A div, not Radix's default <p>: a description may hold a table (the instalments preview). */}
          <AlertDialog.Description asChild>
            <div className="text-sm text-muted-foreground">{description}</div>
          </AlertDialog.Description>
          <div className="flex flex-wrap justify-end gap-2">
            <AlertDialog.Cancel asChild>
              <Button variant="outline">{cancelLabel ?? m.cancel}</Button>
            </AlertDialog.Cancel>
            <AlertDialog.Action asChild>
              <Button variant={destructive ? "destructive" : "default"} onClick={() => onAnswer(true)}>
                {confirmLabel}
              </Button>
            </AlertDialog.Action>
          </div>
        </AlertDialog.Content>
      </AlertDialog.Portal>
    </AlertDialog.Root>
  );
}

/**
 * Asks for confirmation with a {@link ConfirmDialog}: `if (!(await confirm({ ... }))) return;`. Render `dialog` once in the
 * component that calls it.
 */
export function useConfirm() {
  const [request, setRequest] = useState<(ConfirmOptions & { open: boolean; returnFocus: HTMLElement | null }) | null>(
    null,
  );
  const resolver = useRef<((confirmed: boolean) => void) | null>(null);

  const confirm = useCallback(
    (options: ConfirmOptions) =>
      new Promise<boolean>((resolve) => {
        resolver.current?.(false);
        resolver.current = resolve;
        // Opened on the next task, so a menu item that asked first closes and hands focus back to its trigger; the dialog
        // then returns focus there when it closes.
        window.setTimeout(() => {
          const focused = document.activeElement instanceof HTMLElement ? document.activeElement : null;
          setRequest({ ...options, open: true, returnFocus: focused });
        }, 0);
      }),
    [],
  );

  const onAnswer = useCallback((confirmed: boolean) => {
    resolver.current?.(confirmed);
    resolver.current = null;
    setRequest((r) => (r ? { ...r, open: false } : r));
  }, []);

  const dialog = request ? <ConfirmDialog {...request} onAnswer={onAnswer} /> : null;
  return { confirm, dialog };
}
