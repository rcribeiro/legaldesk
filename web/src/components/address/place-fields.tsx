import { useMemo, useState } from "react";

import { Field, Input, Select } from "@/components/ui/form";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { placeMessages } from "./messages";
import { MunicipalityCombobox } from "./municipality-combobox";

/** Where an address is: a Brazilian one points at its IBGE Municipality (ADR-0032); a foreign one keeps free text. */
export type Place = {
  country?: string | null;
  state?: string | null;
  city?: string | null;
  municipalityCode?: string | null;
};

type State = { uf: string; ibgeCode: string; name: string };
type Country = { isoCode: string; name: string };

/**
 * Country, then for Brazil the UF and the Municipality (searchable list), otherwise free-text city and region. Errors use
 * the API's field names under `errorPrefix` (`address.municipalityCode`, `address.country`...). An Office's place
 * (ADR-0054) has an optional Municipality (`municipalityRequired={false}`).
 */
export function PlaceFields({
  idPrefix,
  value,
  onChange,
  errors,
  errorPrefix = "address",
  municipalityRequired = true,
  foreignFields = true,
}: {
  idPrefix: string;
  value: Place;
  onChange: (change: Partial<Place>) => void;
  errors: Record<string, string>;
  errorPrefix?: string;
  municipalityRequired?: boolean;
  /** Free-text city and region outside Brazil (an address has them; an Office keeps only its country). */
  foreignFields?: boolean;
}) {
  const { m, locale, format } = useI18n(placeMessages);
  const states = useApi<State[]>("/api/localities/states");
  const countries = useApi<Country[]>("/api/localities/countries");
  // A migrated address that matched no Municipality keeps its legacy city text until the User picks one.
  const [legacyCity] = useState(() => (value.municipalityCode ? null : (value.city ?? null)));
  const country = (value.country || "BR").toUpperCase();
  const brazil = country === "BR";

  // English and Spanish names come from the browser (Intl.DisplayNames); the API holds the pt-BR ones.
  const countryOptions = useMemo(() => {
    const list = countries.status === "ok" ? countries.data : [{ isoCode: country, name: country }];
    let names: Intl.DisplayNames | null = null;
    try {
      names = new Intl.DisplayNames([locale], { type: "region" });
    } catch {
      names = null;
    }
    return list
      .map((c) => ({ code: c.isoCode, name: (locale !== "pt-BR" && names?.of(c.isoCode)) || c.name }))
      .sort((a, b) => (a.code === "BR" ? -1 : b.code === "BR" ? 1 : a.name.localeCompare(b.name, locale)));
  }, [countries, country, locale]);

  return (
    <>
      <Field id={`${idPrefix}-country`} label={m.country} error={errors[`${errorPrefix}.country`]}>
        <Select
          value={country}
          onChange={(e) => onChange({ country: e.target.value, municipalityCode: null, city: null, state: null })}
        >
          {countryOptions.map((c) => (
            <option key={c.code} value={c.code}>
              {c.name}
            </option>
          ))}
        </Select>
      </Field>
      {brazil ? (
        <>
          <Field id={`${idPrefix}-state`} label={m.state} error={errors[`${errorPrefix}.state`]}>
            <Select
              value={value.state ?? ""}
              onChange={(e) =>
                onChange(
                  e.target.value === value.state
                    ? {}
                    : {
                        state: e.target.value || null,
                        ...(value.municipalityCode ? { municipalityCode: null, city: null } : {}),
                      },
                )
              }
            >
              <option value="">{m.statePlaceholder}</option>
              {states.status === "ok" &&
                states.data.map((s) => (
                  <option key={s.uf} value={s.uf}>
                    {s.uf}
                  </option>
                ))}
            </Select>
          </Field>
          <Field
            id={`${idPrefix}-municipalityCode`}
            label={m.municipality}
            required={municipalityRequired}
            help={
              !value.municipalityCode && legacyCity && value.city === legacyCity
                ? format(m.municipalityLegacy, { city: legacyCity })
                : m.municipalityHelp
            }
            error={errors[`${errorPrefix}.municipalityCode`]}
            className="sm:col-span-2"
          >
            <MunicipalityCombobox
              uf={value.state}
              text={value.city ?? ""}
              onTextChange={(text) => onChange({ city: text, municipalityCode: null })}
              onSelect={(municipality) =>
                onChange({ municipalityCode: municipality.ibgeCode, city: municipality.name, state: municipality.uf })
              }
            />
          </Field>
        </>
      ) : !foreignFields ? null : (
        <>
          <Field id={`${idPrefix}-city`} label={m.city} error={errors[`${errorPrefix}.city`]}>
            <Input value={value.city ?? ""} onChange={(e) => onChange({ city: e.target.value })} />
          </Field>
          <Field id={`${idPrefix}-state`} label={m.region} error={errors[`${errorPrefix}.state`]}>
            <Input value={value.state ?? ""} onChange={(e) => onChange({ state: e.target.value })} />
          </Field>
        </>
      )}
    </>
  );
}
