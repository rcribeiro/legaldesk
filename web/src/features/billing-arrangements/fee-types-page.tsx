import { useState } from "react";

import { failureText, onFields } from "@/api/failure-text";
import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import {
  EmptyState,
  FilterBar,
  ListError,
  ResultCount,
  RowActionsTrigger,
  SkeletonRows,
} from "@/components/list/list-controls";
import type { FilterField } from "@/components/list/list-query";
import { listMessages } from "@/components/list/messages";
import { ExportButton, SortableTh } from "@/components/list/sort-filter";
import { useListUrl } from "@/components/list/use-list-url";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem } from "@/components/ui/dropdown-menu";
import { Field, Input, Select } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { BILLING_METHODS, feeTypeName, type BillingMethod, type FeeType } from "./api";
import { billingMessages } from "./messages";

type Draft = {
  id?: string;
  version?: number;
  code: string;
  name: string;
  nameEn: string;
  nameEs: string;
  method: BillingMethod | "";
  active: boolean;
};

const EMPTY: Draft = { code: "", name: "", nameEn: "", nameEs: "", method: "", active: true };

/**
 * Fee Types (docs/specs/billing-arrangements.md §4): a short Tenant list edited in place, like Activity Types. No delete, only
 * deactivate; the billing method is chosen once, because arrangements are billed by it.
 */
export function FeeTypesPage() {
  const api = useApiClient();
  const { m, locale } = useI18n(billingMessages);
  const { m: lm } = useI18n(listMessages);
  const { m: pm } = useI18n(problemMessages);
  const [refresh, setRefresh] = useState(0);
  const { sort, conditions, go, setSort, isDefaultSort, clearAll, api: listParams } = useListUrl("name,code");
  const methodLabel = (method: BillingMethod) => m[`method.${method}`];
  const advanced: FilterField[] = [
    { key: "code", label: m.code, type: "code" },
    { key: "name", label: m.name, type: "text" },
    {
      key: "method",
      label: m.method,
      type: "enum",
      options: BILLING_METHODS.map((value) => ({ value, label: methodLabel(value) })),
    },
    { key: "active", label: m.active, type: "boolean" },
  ];
  const th = (field: string, label: string) => (
    <SortableTh field={field} label={label} sort={sort} onSort={setSort} isDefault={isDefaultSort} />
  );
  const list = useApi<FeeType[]>(`/api/fee-types?r=${refresh}${listParams}`);
  const [editing, setEditing] = useState<Draft | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const message = (p: ApiProblem) =>
    p.code === "duplicate-code" ? m.duplicateCode : p.code in pm ? pm[p.code as keyof typeof pm] : p.message;

  async function save(type: Draft, done: string) {
    setBusy(true);
    setBanner(null);
    const body = {
      version: type.version,
      code: type.code.trim(),
      name: type.name.trim(),
      nameEn: type.nameEn.trim() || null,
      nameEs: type.nameEs.trim() || null,
      method: type.method || null,
      active: type.active,
    };
    const result = type.id
      ? await api.put<FeeType>(`/api/fee-types/${type.id}`, body)
      : await api.post<FeeType>("/api/fee-types", body);
    setBusy(false);
    if (!result.ok) {
      setErrors(Object.fromEntries(result.problems.map((p) => [p.path, message(p)])));
      setBanner({
        kind: "error",
        text: failureText(result, message, pm, onFields("code", "method", "name", "nameEn", "nameEs")),
      });
      return;
    }
    setErrors({});
    setEditing(null);
    setBanner({ kind: "ok", text: done });
    setRefresh((r) => r + 1);
  }

  const toDraft = (t: FeeType): Draft => ({
    id: t.id,
    version: t.version,
    code: t.code,
    name: t.name,
    nameEn: t.nameEn ?? "",
    nameEs: t.nameEs ?? "",
    method: t.method,
    active: t.active,
  });

  const form = editing && (
    <form
      className="grid gap-3 rounded-lg border p-4 sm:grid-cols-2 lg:grid-cols-3"
      noValidate
      data-tour="fee-type-form"
      onSubmit={(e) => {
        e.preventDefault();
        const missing: Record<string, string> = {};
        if (!editing.code.trim()) missing.code = pm.required;
        if (!editing.name.trim()) missing.name = pm.required;
        if (!editing.method) missing.method = pm.required;
        if (Object.keys(missing).length) return setErrors(missing);
        void save(editing, m.feeTypeSaved);
      }}
    >
      <Field id="fee-type-code" label={m.code} required error={errors.code}>
        <Input
          value={editing.code}
          maxLength={10}
          autoFocus
          onChange={(e) => setEditing({ ...editing, code: e.target.value.toUpperCase() })}
        />
      </Field>
      <Field id="fee-type-name" label={m.namePtBr} required error={errors.name} className="lg:col-span-2">
        <Input
          value={editing.name}
          maxLength={100}
          onChange={(e) => setEditing({ ...editing, name: e.target.value })}
        />
      </Field>
      <Field
        id="fee-type-method"
        label={m.method}
        required
        error={errors.method}
        help={editing.id ? m.methodLocked : m.methodHelp}
      >
        <Select
          value={editing.method}
          disabled={!!editing.id}
          onChange={(e) => setEditing({ ...editing, method: e.target.value as BillingMethod })}
        >
          <option value="" />
          {BILLING_METHODS.map((value) => (
            <option key={value} value={value}>
              {methodLabel(value)}
            </option>
          ))}
        </Select>
      </Field>
      <Field id="fee-type-name-en" label={m.nameEn} error={errors.nameEn} help={m.namesHelp}>
        <Input
          value={editing.nameEn}
          maxLength={100}
          onChange={(e) => setEditing({ ...editing, nameEn: e.target.value })}
        />
      </Field>
      <Field id="fee-type-name-es" label={m.nameEs} error={errors.nameEs}>
        <Input
          value={editing.nameEs}
          maxLength={100}
          onChange={(e) => setEditing({ ...editing, nameEs: e.target.value })}
        />
      </Field>
      <div className="flex gap-2 sm:col-span-2 lg:col-span-3">
        <Button type="submit" disabled={busy}>
          <Icon name="save" /> {m.save}
        </Button>
        <Button
          type="button"
          variant="ghost"
          onClick={() => {
            setEditing(null);
            setErrors({});
          }}
        >
          {m.cancel}
        </Button>
      </div>
    </form>
  );

  return (
    <section className="flex flex-col gap-4" aria-labelledby="fee-types-heading">
      <div className="flex flex-wrap items-center gap-3">
        <h1 id="fee-types-heading" className="mr-auto text-xl font-semibold">
          {m.feeTypes}
        </h1>
        <ExportButton
          list="fee-types"
          query={listParams.replace(/^&/, "")}
          count={list.status === "ok" ? list.data.length : null}
        />
        <Button onClick={() => setEditing({ ...EMPTY })} data-tour="new-fee-type">
          <Icon name="add" /> {m.newFeeType}
        </Button>
      </div>
      <p className="text-sm text-muted-foreground">{m.feeTypesIntro}</p>

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-success"}
        >
          {banner.text}
        </p>
      )}
      {form}

      <FilterBar filters={[]} values={{}} onChange={go} advanced={{ fields: advanced, conditions }} />

      {list.status === "error" && <ListError message={list.message} problems={list.problems} onClear={clearAll} />}
      <ResultCount count={list.status === "ok" ? list.data.length : null} />
      {list.status === "ok" && list.data.length === 0 && !editing && conditions.length === 0 ? (
        <EmptyState
          icon="request_quote"
          title={m.feeTypesEmptyTitle}
          body={m.feeTypesEmptyBody}
          action={
            <Button onClick={() => setEditing({ ...EMPTY })}>
              <Icon name="add" /> {m.newFeeType}
            </Button>
          }
        />
      ) : list.status === "ok" && list.data.length === 0 && conditions.length > 0 ? (
        <EmptyState icon="search_off" title={lm.noResults} />
      ) : (
        <Table data-tour="fee-types-list">
          <thead>
            <tr>
              {th("code", m.code)}
              {th("name", m.name)}
              {th("method", m.method)}
              {th("active", m.status)}
              <Th>
                <span className="sr-only">{lm.actions}</span>
              </Th>
            </tr>
          </thead>
          <tbody>
            {list.status !== "ok"
              ? list.status === "loading" && <SkeletonRows columns={5} />
              : list.data.map((t) => (
                  <tr key={t.id} className={t.active ? "hover:bg-muted" : "text-muted-foreground hover:bg-muted"}>
                    <Td className="font-mono">{t.code}</Td>
                    <Td className="font-semibold">{feeTypeName(t, locale)}</Td>
                    <Td>{methodLabel(t.method)}</Td>
                    <Td>
                      <Badge tone={t.active ? "success" : "neutral"}>{t.active ? m.active : m.inactive}</Badge>
                    </Td>
                    <Td className="text-right">
                      <DropdownMenu>
                        <RowActionsTrigger />
                        <DropdownMenuContent>
                          <DropdownMenuItem onSelect={() => setEditing(toDraft(t))}>
                            <Icon name="edit" size="sm" /> {m.edit}
                          </DropdownMenuItem>
                          <DropdownMenuItem
                            onSelect={() =>
                              void save(
                                { ...toDraft(t), active: !t.active },
                                t.active ? m.feeTypeDeactivated : m.feeTypeActivated,
                              )
                            }
                          >
                            <Icon name={t.active ? "block" : "check_circle"} size="sm" />{" "}
                            {t.active ? m.deactivate : m.activate}
                          </DropdownMenuItem>
                        </DropdownMenuContent>
                      </DropdownMenu>
                    </Td>
                  </tr>
                ))}
          </tbody>
        </Table>
      )}
    </section>
  );
}
