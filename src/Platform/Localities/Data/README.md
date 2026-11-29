# Localities reference data (ADR-0032)

Public reference data, loaded into every Tenant schema by the Localities migrations. Each file is a release: its name
carries the date it was taken, and a migration loads one release. A file is never edited after its migration ships; a new
IBGE release is a new set of files and a new migration (`LocalitiesRelease.Load`), which updates names, adds new
municipalities and marks the ones missing from the release inactive. Municipalities are never deleted.

| File | Rows | Source |
| --- | --- | --- |
| `states-2026-11-28.csv` | 27 | IBGE, `https://servicodados.ibge.gov.br/api/v1/localidades/estados` |
| `municipalities-2026-11-28.csv` | 5,571 | IBGE, `https://servicodados.ibge.gov.br/api/v1/localidades/municipios` (UF from `microrregiao.mesorregiao.UF`, else `regiao-imediata.regiao-intermediaria.UF`) |
| `countries-2026-11-28.csv` | 249 | Codes: ISO 3166-1 alpha-2, from the IANA tz database's `iso3166.tab` (public domain). pt-BR names: IBGE, `https://servicodados.ibge.gov.br/api/v1/localidades/paises` (`name_source` = `ibge`), or Unicode CLDR through ICU where IBGE has none (`cldr`, e.g. territories such as HK, PR) |

- **Reference date:** 2026-11-28, the day the IBGE API was queried. The API serves IBGE's current territorial division
  (DTB); it does not state the DTB edition in the response.
- **Licence:** IBGE data is public information published by the Brazilian government (Lei 12.527/2011, open data); tzdata's
  `iso3166.tab` is in the public domain; CLDR is under the Unicode licence (OSI-approved).
- **Format:** UTF-8, comma-separated, a header row, RFC 4180 quoting. Codes are text (`ibge_code` keeps its leading digits).
- English and Spanish country names are not stored: the web app renders them with `Intl.DisplayNames`.

To refresh: query the same endpoints with `curl`, write new dated files with the same columns, and add a migration (both
providers) that calls `LocalitiesRelease.Load` with the new date.
