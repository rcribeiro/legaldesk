import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { DENSITIES, isDensity, type Density } from "./grid-model";
import { gridMessages } from "./messages";

/** The density menu (☰): compact, normal or comfortable rows, remembered for the User. */
export function DensityMenu({
  density,
  onChange,
  tour,
}: {
  density: Density;
  onChange: (density: Density) => void;
  tour?: string;
}) {
  const { m, format } = useI18n(gridMessages);
  const current = m[`density.${density}`];
  return (
    <span data-tour={tour}>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button
            variant="ghost"
            size="sm"
            title={format(m.densityTitle, { density: current })}
            aria-label={format(m.densityTitle, { density: current })}
            data-testid="grid-density"
          >
            <Icon name="density_medium" size="sm" />
            <span className="hidden xl:inline">{m.density}</span>
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent>
          <DropdownMenuLabel>{m.density}</DropdownMenuLabel>
          <DropdownMenuRadioGroup value={density} onValueChange={(v) => isDensity(v) && onChange(v)}>
            {DENSITIES.map((d) => (
              <DropdownMenuRadioItem key={d} value={d} data-testid={`grid-density-${d}`}>
                {m[`density.${d}`]}
              </DropdownMenuRadioItem>
            ))}
          </DropdownMenuRadioGroup>
        </DropdownMenuContent>
      </DropdownMenu>
    </span>
  );
}

/** The optional columns menu (Colunas ▾): each one on or off, remembered for the User. */
export function ColumnsMenu({
  columns,
  shown,
  onToggle,
  tour,
}: {
  columns: readonly { id: string; label: string; disabledReason?: string }[];
  shown: ReadonlySet<string>;
  onToggle: (id: string, on: boolean) => void;
  tour?: string;
}) {
  const { m } = useI18n(gridMessages);
  return (
    <span data-tour={tour}>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="sm" title={m.columnsTitle} data-testid="grid-columns">
            <Icon name="view_column" size="sm" /> {m.columns}
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent>
          <DropdownMenuLabel>{m.columnsHint}</DropdownMenuLabel>
          {columns.map((c) => (
            <DropdownMenuCheckboxItem
              key={c.id}
              checked={shown.has(c.id)}
              disabled={c.disabledReason !== undefined}
              title={c.disabledReason}
              onCheckedChange={(on) => onToggle(c.id, on === true)}
              data-testid={`grid-column-${c.id}`}
            >
              {c.label}
              {c.disabledReason && <span className="sr-only">({c.disabledReason})</span>}
            </DropdownMenuCheckboxItem>
          ))}
        </DropdownMenuContent>
      </DropdownMenu>
    </span>
  );
}
