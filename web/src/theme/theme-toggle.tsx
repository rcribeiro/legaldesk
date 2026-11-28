import { Icon } from "@/components/ui/icon";
import { cn } from "@/lib/utils";
import { type ThemeChoice, useTheme } from "@/theme/theme";

const OPTIONS: { value: ThemeChoice; icon: string; label: string }[] = [
  { value: "light", icon: "light_mode", label: "Tema claro" },
  { value: "dark", icon: "dark_mode", label: "Tema escuro" },
  { value: "system", icon: "brightness_auto", label: "Tema do sistema" },
];

/** DS button-group of toggle buttons (type=clear, content=icon). */
export function ThemeToggle({ className }: { className?: string }) {
  const { choice, setChoice } = useTheme();
  return (
    <div role="group" aria-label="Tema" className={cn("inline-flex rounded-sm border p-0.5", className)}>
      {OPTIONS.map((option) => (
        <button
          key={option.value}
          type="button"
          title={option.label}
          aria-label={option.label}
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
