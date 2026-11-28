import { appMessages } from "@/app-messages";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { LOCALE_NAMES, LOCALES, type Locale } from "@/i18n/locale";
import { cn } from "@/lib/utils";

/** Language picker: a native select (keyboard and screen-reader friendly), each language named in itself. */
export function LanguageSelect({ className }: { className?: string }) {
  const { locale, setLocale, m } = useI18n(appMessages);
  return (
    <label className={cn("relative inline-flex items-center", className)}>
      <span className="sr-only">{m.language}</span>
      <Icon name="language" className="pointer-events-none absolute left-1.5 text-muted-foreground" />
      <select
        value={locale}
        onChange={(e) => setLocale(e.target.value as Locale)}
        className="h-7 appearance-none rounded-sm border bg-background pr-2 pl-7 text-xs outline-none focus-visible:ring-[3px] focus-visible:ring-ring"
      >
        {LOCALES.map((l) => (
          <option key={l} value={l} lang={l}>
            {LOCALE_NAMES[l]}
          </option>
        ))}
      </select>
    </label>
  );
}
