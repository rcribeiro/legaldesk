import { ExportsList } from "./exports-list";

/** Minhas exportações (user menu, the toast and the notification link here). */
export function MyExportsPage() {
  return <ExportsList scope="mine" />;
}

/** Administração › Exportações (`exports.view-all`): every User's Exports, the record only (ADR-0048 §9). */
export function AllExportsPage() {
  return <ExportsList scope="all" />;
}
