import { Popover } from "radix-ui";

import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { Button } from "./button";
import { Icon } from "./icon";

const messages = defineMessages({
  "pt-BR": { about: "Sobre este campo" },
  en: { about: "About this field" },
  es: { about: "Sobre este campo" },
});

/**
 * A Field's help kept off the row (`Field` `quietHelp`, compact filter bars): an info button next to the label opens it in a
 * popover, by mouse, touch or keyboard (Enter or Space; Esc closes it and focus returns to the button).
 */
export function FieldHelpTip({ help, helpId }: { help: string; helpId: string }) {
  // Named generically, described by the help itself: a name holding the field's label would make the control's label match it.
  const { m } = useI18n(messages);
  return (
    <Popover.Root>
      <Popover.Trigger asChild>
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-5 text-muted-foreground"
          aria-label={m.about}
          aria-describedby={helpId}
          title={help}
        >
          <Icon name="info_outline" size="sm" />
        </Button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content
          side="top"
          align="start"
          sideOffset={4}
          className="z-50 max-w-72 rounded-md border bg-card p-3 text-xs text-card-foreground shadow-[var(--ds-elevation-sm)]"
        >
          {help}
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}
