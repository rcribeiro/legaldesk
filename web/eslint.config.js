import js from "@eslint/js";
import reactHooks from "eslint-plugin-react-hooks";
import reactRefresh from "eslint-plugin-react-refresh";
import { defineConfig, globalIgnores } from "eslint/config";
import globals from "globals";
import tseslint from "typescript-eslint";

const nativeDialogs = ["alert", "confirm", "prompt"];
const utcDayRule = {
  selector:
    "CallExpression[callee.property.name=/^(slice|substring)$/][callee.object.callee.property.name='toISOString']",
  message:
    "toISOString() is UTC: from 21:00 in Brasília its day and month are one ahead. For the firm's today/month use firmToday()/firmMonth() " +
    "(features/billing-arrangements/firm-month.ts). For arithmetic on a date-only value, disable this line with the reason.",
};
const dialogMessage =
  "Never use the browser's native dialogs: use useConfirm()/<ConfirmDialog> from @/components/ui/confirm-dialog.";

export default defineConfig([
  globalIgnores(["dist", "node_modules", "test-results", "playwright-report"]),
  {
    files: ["**/*.{ts,tsx}"],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommended,
      reactHooks.configs.flat["recommended-latest"],
      reactRefresh.configs.vite,
    ],
    languageOptions: { ecmaVersion: 2023, globals: globals.browser },
    rules: {
      // The browser's own dialogs are never used: ask with the design system's ConfirmDialog (useConfirm) and tell with
      // a banner or toast (components/ui/confirm-dialog.tsx).
      "no-restricted-globals": ["error", ...nativeDialogs.map((name) => ({ name, message: dialogMessage }))],
      "no-restricted-syntax": ["error", utcDayRule],
      "no-restricted-properties": [
        "error",
        ...["window", "globalThis", "self"].flatMap((object) =>
          nativeDialogs.map((property) => ({ object, property, message: dialogMessage })),
        ),
      ],
    },
  },
  {
    files: ["e2e/**/*.ts", "*.config.ts", "src/**/*.test.ts"],
    languageOptions: { globals: globals.node },
  },
  {
    // The app never opens a native dialog, so no spec accepts one: click the ConfirmDialog's buttons instead.
    files: ["e2e/**/*.ts"],
    rules: {
      "no-restricted-syntax": [
        "error",
        utcDayRule,
        {
          selector: "CallExpression[callee.property.name=/^(on|once|waitForEvent)$/][arguments.0.value='dialog']",
          message:
            "The app has no native dialogs: find the ConfirmDialog with getByRole('alertdialog') and click its button.",
        },
      ],
    },
  },
  {
    // No screen branches on the Workflow Template a Tenant applied (ADR-0059 §1; docs/specs/workflow-templates.md §4): only the Feature
    // reads its API shapes (the `applied` field); behaviour comes from Permissions and Tenant Settings.
    files: ["src/**/*.{ts,tsx}"],
    ignores: ["src/features/workflow-templates/**"],
    rules: {
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              group: ["@/features/workflow-templates/api", "**/workflow-templates/api"],
              message:
                "Only features/workflow-templates reads the applied template: decide by Permissions (useAccess().can) or Tenant Settings.",
            },
          ],
        },
      ],
    },
  },
  {
    // shadcn/ui components export variants next to components by design.
    files: ["src/components/ui/**/*.tsx"],
    rules: { "react-refresh/only-export-components": "off" },
  },
]);
