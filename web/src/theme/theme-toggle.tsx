import { appMessages } from "@/app-messages";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";
import { type ThemeChoice, useTheme } from "@/theme/theme";

const OPTIONS: { value: ThemeChoice; icon: string; label: "themeLight" | "themeDark" | "themeSystem" }[] = [
  { value: "light", icon: "light_mode", label: "themeLight" },
  { value: "dark", icon: "dark_mode", label: "themeDark" },
  { value: "system", icon: "brightness_auto", label: "themeSystem" },
];

/** DS button-group of toggle buttons (type=clear, content=icon). */
export function ThemeToggle({ className }: { className?: string }) {
  const { choice, setChoice } = useTheme();
  const { m } = useI18n(appMessages);
  return (
    <div role="group" aria-label={m.theme} className={cn("inline-flex rounded-sm border p-0.5", className)}>
      {OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          title={m[option.label]}
          aria-label={m[option.label]}
          aria-pressed={choice === option.value}
          onClick={() => setChoice(option.value)}
          className="inline-flex size-6 items-center justify-center rounded-xs text-muted-foreground outline-none hover:bg-accent hover:text-accent-foreground focus-visible:ring-[3px] focus-visible:ring-ring aria-pressed:bg-secondary aria-pressed:text-secondary-foreground"
        >
          <Icon name={option.icon} />
        </button>
      ))}
    </div>
  );
}
