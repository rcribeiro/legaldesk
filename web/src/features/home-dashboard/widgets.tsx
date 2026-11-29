/**
 * The built-in Widgets' renderers, registered with the Widget registry as their modules ship them
 * (docs/specs/home-dashboard.md §4). Imported once by the board. Wording: docs/terminology.md ("Hours Target" is "Meta de
 * horas" / "Target hours", "Missing Time" is "Timesheets atrasados" / "Missing time" / "Horas faltantes").
 */
import { clock, type BarData, type ProgressData } from "@/components/charts/chart-data";
import { BarWidget, ListWidget, ProgressTarget } from "@/components/charts/visuals";
import { defineMessages, interpolate, INTL_LOCALE } from "@/i18n/locale";

import { registerWidgets } from "./widget-registry";

const time = defineMessages({
  "pt-BR": {
    targetTitle: "Minhas horas x meta",
    targetDescription:
      "As horas que você lançou na semana ou no mês contra a sua meta de horas (dias úteis de segunda a sexta, sem feriados).",
    missingTitle: "Timesheets atrasados",
    missingDescription: "Os dias úteis que já passaram e ainda têm horas faltando no período em aberto.",
    missingNone: "Nenhum dia útil com horas faltando no período em aberto.",
    missingRecorded: "Lançado {time}",
    missingLacks: "faltam {time}",
    missingMore: "+ {count} dias",
    matterTitle: "Minhas horas por caso",
    matterDescription: "As suas horas deste mês por caso, do maior para o menor.",
    matterHeader: "Caso",
    matterCount: "{count} casos",
    matterNone: "Nenhum lançamento neste mês.",
    recordTime: "Lançar horas",
  },
  en: {
    targetTitle: "My hours vs target",
    targetDescription:
      "The hours you recorded this week or month against your target hours (working days Monday to Friday, holidays not excluded).",
    missingTitle: "Missing time",
    missingDescription: "Past working days of the open period that still lack hours.",
    missingNone: "No working days with missing time in the open period.",
    missingRecorded: "Recorded {time}",
    missingLacks: "{time} missing",
    missingMore: "+ {count} days",
    matterTitle: "My hours by matter",
    matterDescription: "Your hours this month by matter, largest first.",
    matterHeader: "Matter",
    matterCount: "{count} matters",
    matterNone: "No time recorded this month.",
    recordTime: "Record time",
  },
  es: {
    targetTitle: "Mis horas vs. meta",
    targetDescription:
      "Las horas que registraste en la semana o el mes frente a tu meta de horas (días hábiles de lunes a viernes, sin feriados).",
    missingTitle: "Horas faltantes",
    missingDescription: "Los días hábiles ya pasados del período abierto a los que aún les faltan horas.",
    missingNone: "Ningún día hábil con horas faltantes en el período abierto.",
    missingRecorded: "Registrado {time}",
    missingLacks: "faltan {time}",
    missingMore: "+ {count} días",
    matterTitle: "Mis horas por asunto",
    matterDescription: "Tus horas de este mes por asunto, de mayor a menor.",
    matterHeader: "Asunto",
    matterCount: "{count} asuntos",
    matterNone: "Ningún registro de horas este mes.",
    recordTime: "Registrar horas",
  },
});

const title = (key: "targetTitle" | "missingTitle" | "matterTitle") => ({
  "pt-BR": time["pt-BR"][key],
  en: time.en[key],
  es: time.es[key],
});
const description = (key: "targetDescription" | "missingDescription" | "matterDescription") => ({
  "pt-BR": time["pt-BR"][key],
  en: time.en[key],
  es: time.es[key],
});

type MissingTimeData = {
  days: { day: string; recordedMinutes: number; missingMinutes: number; link: string }[];
  more: number;
};

/** "qua., 08/12" in the User's language: the weekday helps spot the day in the Timesheet. */
function shortDay(iso: string, locale: keyof typeof INTL_LOCALE) {
  return new Intl.DateTimeFormat(INTL_LOCALE[locale], {
    weekday: "short",
    day: "2-digit",
    month: "2-digit",
    timeZone: "UTC",
  }).format(new Date(`${iso}T00:00:00Z`));
}

registerWidgets({
  "time.my-hours-target": {
    title: title("targetTitle"),
    description: description("targetDescription"),
    hasTable: true,
    render: ({ data, view, title }) => <ProgressTarget data={data as ProgressData} view={view} title={title} />,
  },
  "time.missing-time": {
    title: title("missingTitle"),
    description: description("missingDescription"),
    hasTable: false,
    render: ({ data, locale, count }) => {
      const d = data as MissingTimeData;
      const m = time[locale];
      return (
        <ListWidget
          items={d.days.map((day) => ({
            key: day.day,
            primary: shortDay(day.day, locale),
            secondary: interpolate(m.missingRecorded, { time: clock(day.recordedMinutes) }),
            trailing: interpolate(m.missingLacks, { time: clock(day.missingMinutes) }),
            link: day.link,
          }))}
          more={d.more}
          moreLabel={interpolate(m.missingMore, { count: count(d.more) })}
        />
      );
    },
    empty: ({ data, locale }) =>
      (data as MissingTimeData).days.length === 0 ? { message: time[locale].missingNone } : null,
  },
  "time.my-hours-by-matter": {
    title: title("matterTitle"),
    description: description("matterDescription"),
    hasTable: true,
    render: ({ data, view, title, locale, count }) => (
      <BarWidget
        data={data as BarData}
        view={view}
        title={title}
        categoryHeader={time[locale].matterHeader}
        countLabel={(n) => interpolate(time[locale].matterCount, { count: count(n) })}
      />
    ),
    empty: ({ data, locale }) =>
      (data as BarData).categories.length === 0
        ? { message: time[locale].matterNone, action: { label: time[locale].recordTime, to: "/time-entries/new" } }
        : null,
  },
});
