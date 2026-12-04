import { Popover } from "radix-ui";

import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { Button } from "./button";
import { Icon } from "./icon";

const messages = defineMessages({
  "pt-BR": { about: "Sobre {label}" },
  en: { about: "About {label}" },
  es: { about: "Sobre {label}" },
});

/**
 * A Field's help kept off the row (`Field` `quietHelp`, compact filter bars): an info button next to the label opens it in a
 * popover, by mouse, touch or keyboard (Enter or Space; Esc closes it and focus returns to the button).
 */
export function FieldHelpTip({ label, help }: { label: string; help: string }) {
  const { m, format } = useI18n(messages);
  const name = format(m.about, { label });
  return (
    <Popover.Root>
      <Popover.Trigger asChild>
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-5 text-muted-foreground"
          aria-label={name}
          title={name}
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
