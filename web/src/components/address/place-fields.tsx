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
 * the API's field names (`address.municipalityCode`, `address.country`...).
 */
export function PlaceFields({
  idPrefix,
  value,
  onChange,
  errors,
}: {
  idPrefix: string;
  value: Place;
  onChange: (change: Partial<Place>) => void;
  errors: Record<string, string>;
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
      <Field id={`${idPrefix}-country`} label={m.country} error={errors["address.country"]}>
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
          <Field id={`${idPrefix}-state`} label={m.state} error={errors["address.state"]}>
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
            required
            help={
              !value.municipalityCode && legacyCity && value.city === legacyCity
                ? format(m.municipalityLegacy, { city: legacyCity })
                : m.municipalityHelp
            }
            error={errors["address.municipalityCode"]}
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
      ) : (
        <>
          <Field id={`${idPrefix}-city`} label={m.city} error={errors["address.city"]}>
            <Input value={value.city ?? ""} onChange={(e) => onChange({ city: e.target.value })} />
          </Field>
          <Field id={`${idPrefix}-state`} label={m.region} error={errors["address.state"]}>
            <Input value={value.state ?? ""} onChange={(e) => onChange({ state: e.target.value })} />
          </Field>
        </>
      )}
    </>
  );
}
