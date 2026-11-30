import { useCallback } from "react";

import { useApiClient } from "@/api/http";
import { RecordPicker, type PickerOption } from "@/components/record-picker";
import { useI18n } from "@/i18n/i18n";

import { referenceListMessages } from "./messages";
import { entryOption } from "./entry-ref";
import { type ReferenceEntryPage, type ReferenceListSlug } from "./reference-lists";

/**
 * Pick an active entry of a Reference List by name or code (an inactive one can't be chosen, docs/specs/pilot-fields.md §1).
 * `practiceAreaId` limits sub-areas to one area.
 */
export function ReferencePicker({
  list,
  practiceAreaId,
  value,
  onPick,
  readOnly,
  ...input
}: {
  list: ReferenceListSlug;
  practiceAreaId?: string | null;
  value: PickerOption | null;
  onPick: (option: PickerOption | null) => void;
  readOnly?: boolean;
  id?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
}) {
  const api = useApiClient();
  const { m, locale } = useI18n(referenceListMessages);
  const search = useCallback(
    async (text: string) => {
      const area = practiceAreaId ? `&practiceAreaId=${practiceAreaId}` : "";
      const result = await api.get<ReferenceEntryPage>(
        `/api/reference-lists/${list}?active=true&pageSize=10&search=${encodeURIComponent(text)}${area}`,
      );
      return result.ok ? result.data.items.map((e) => entryOption(e, locale)!) : [];
    },
    [api, list, practiceAreaId, locale],
  );
  return (
    <RecordPicker
      {...input}
      value={value}
      onChange={onPick}
      search={search}
      placeholder={m.searchPlaceholder}
      clearLabel={m.clear}
      readOnly={readOnly}
    />
  );
}
