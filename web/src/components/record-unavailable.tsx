import { Link } from "react-router";

import { EmptyState } from "@/components/list/list-controls";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

const messages = defineMessages({
  "pt-BR": {
    forbiddenTitle: "Sem acesso",
    notFoundTitle: "Não encontrado",
    failedTitle: "Não foi possível abrir",
    failedBody: "O registro não pôde ser carregado agora. Tente de novo em instantes.",
  },
  en: {
    forbiddenTitle: "No access",
    notFoundTitle: "Not found",
    failedTitle: "Couldn't open this record",
    failedBody: "The record couldn't be loaded right now. Try again in a moment.",
  },
  es: {
    forbiddenTitle: "Sin acceso",
    notFoundTitle: "No encontrado",
    failedTitle: "No se pudo abrir",
    failedBody: "No se pudo cargar el registro ahora. Inténtalo de nuevo en un momento.",
  },
});

/**
 * What a record's page shows when the API doesn't return the record: a heading, why, and the way back to its list. A 403
 * (the User's Profile may not see such records) is told apart from a 404 (no such record), so the User knows whether to ask
 * an administrator or check the link.
 */
export function RecordUnavailable({
  status,
  forbiddenReason,
  notFound,
  backTo,
  backLabel,
}: {
  /** The API's HTTP status (0 when the network failed). */
  status: number;
  /** Why the Profile can't see it, e.g. "Seu perfil não permite ver regras de faturamento." */
  forbiddenReason: string;
  /** e.g. "Regra de faturamento não encontrada." */
  notFound: string;
  backTo: string;
  backLabel: string;
}) {
  const { m } = useI18n(messages);
  const [icon, title, body] =
    status === 403
      ? ["lock", m.forbiddenTitle, forbiddenReason]
      : status === 404
        ? ["search_off", m.notFoundTitle, notFound]
        : ["error_outline", m.failedTitle, m.failedBody];
  return (
    <div className="flex flex-col gap-4" data-testid="record-unavailable" data-status={status}>
      <h1 className="text-xl font-semibold">{title}</h1>
      {/* Only the reason is announced; the heading is what the shell focuses on a new page. */}
      <div role="status">
        <EmptyState
          icon={icon}
          title={body}
          action={
            <Link to={backTo} className="text-primary underline-offset-2 hover:underline">
              <Icon name="arrow_back" size="sm" /> {backLabel}
            </Link>
          }
        />
      </div>
    </div>
  );
}
