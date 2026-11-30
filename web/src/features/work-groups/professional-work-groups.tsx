import { Link } from "react-router";

import { Badge } from "@/components/ui/badge";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { ordered, PURPOSES, type ProfessionalWorkGroup } from "./api";
import { workGroupMessages } from "./messages";

/** The Professional screen's "Grupos de trabalho" section: the groups they are in, their role, and links to each group. */
export function ProfessionalWorkGroups({ professionalId }: { professionalId: string }) {
  const { m, format } = useI18n(workGroupMessages);
  const labels = m as unknown as Record<string, string>;
  const groups = useApi<ProfessionalWorkGroup[]>(`/api/professionals/${professionalId}/work-groups`);
  return (
    <section
      className="flex flex-col gap-2"
      aria-labelledby="professional-work-groups"
      data-tour="professional-work-groups"
    >
      <h2 id="professional-work-groups" className="text-sm font-semibold">
        {m.professionalTab}
      </h2>
      {groups.status === "ok" && groups.data.length === 0 ? (
        <p className="text-sm text-muted-foreground">{m.professionalTabEmpty}</p>
      ) : (
        <Table>
          <thead>
            <tr>
              <Th>{m.name}</Th>
              <Th>{m.role}</Th>
              <Th>{m.purposes}</Th>
            </tr>
          </thead>
          <tbody>
            {groups.status === "ok" &&
              groups.data.map((g) => (
                <tr key={g.id} className={g.active ? undefined : "text-muted-foreground"}>
                  <Td>
                    <Link
                      to={`/work-groups/${g.id}`}
                      aria-label={format(m.openGroup, { name: g.name })}
                      className="font-semibold text-[var(--ds-foreground-brand)] hover:underline"
                    >
                      {g.name}
                    </Link>
                    {!g.active && (
                      <Badge tone="neutral" className="ml-2">
                        {m.inactive}
                      </Badge>
                    )}
                  </Td>
                  <Td>{labels[`role.${g.role}`]}</Td>
                  <Td>
                    {ordered(g.purposes, PURPOSES)
                      .map((p) => labels[`purpose.${p}`])
                      .join(", ")}
                  </Td>
                </tr>
              ))}
          </tbody>
        </Table>
      )}
    </section>
  );
}
