import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { RecordPicker, type PickerOption } from "@/components/record-picker";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { professionalOption, type ProfessionalItem } from "./professional-ref";

const messages = defineMessages({
  "pt-BR": { search: "Buscar por sigla ou nome", clear: "Limpar" },
  en: { search: "Search by initials or name", clear: "Clear" },
  es: { search: "Buscar por sigla o nombre", clear: "Borrar" },
});

/**
 * Pick an active Professional by initials or name. `responsible` offers only those who may be a Responsible Partner or a
 * Matter Reviewer: partners this month, or flagged Reviewer (ADR-0051 §4); the server checks it again on save.
 */
export function ProfessionalPicker({
  responsible,
  value,
  onPick,
  readOnly,
  ...input
}: {
  responsible?: boolean;
  value: PickerOption | null;
  onPick: (option: PickerOption | null) => void;
  readOnly?: boolean;
  id?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const { m } = useI18n(messages);
  const search = useCallback(
    async (text: string) => {
      const result = await api.get<{ items: ProfessionalItem[] }>(
        `/api/professionals?status=Active&pageSize=10${responsible ? "&responsible=true" : ""}&search=${encodeURIComponent(text)}`,
      );
      return result.ok
        ? result.data.items.map((p) =>
            professionalOption({ id: p.id, initials: p.initials, name: p.displayName || p.name })!,
          )
        : [];
    },
    [api, responsible],
  );
  return (
    <RecordPicker
      {...input}
      value={value}
      onChange={onPick}
      search={search}
      placeholder={m.search}
      clearLabel={m.clear}
      readOnly={readOnly}
    />
  );
}
