/**
 * Why a Profile changed, as the Profiles history shows it (docs/specs/workflow-templates.md §3.6): a change made by applying a Workflow
 * Template carries the source `workflow-template:<key>@<version>`. Pure, so `node --test` runs it; the Profiles screen imports this
 * file, never the Feature's `api.ts`.
 */
export function templateSource(source: string | null | undefined): { key: string; version: number } | null {
  const match = /^workflow-template:([a-z0-9-]+)@(\d+)$/.exec(source ?? "");
  return match ? { key: match[1]!, version: Number(match[2]) } : null;
}
