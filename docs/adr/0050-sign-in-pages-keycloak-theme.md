# Sign-in pages: a plain Keycloak theme that extends keycloak.v2

> **Note (2026-12-05):** a mention of another product as a UX reference was removed from this ADR. The decision is unchanged; the interaction patterns are now described as LegalDesk's own in `docs/ux/reference-patterns.md`.

Extends ADR-0010 (Keycloak signs Users in). Decided on 2026-11-29 after the product owner's feedback that the sign-in page "doesn't follow the Design System".

Keycloak renders the sign-in pages (sign in, forgot password, new password, two-step verification, errors, information, sign out), not the React app. With its stock theme they showed the Keycloak artwork, PatternFly's blue and Red Hat fonts, and Keycloak's wording ("Sign In", "Nome de usuário"), so the first screen a User sees looked like a different product.

## Decision

1. **A plain Keycloak login theme, `legaldesk`, in `infra/keycloak/themes/legaldesk/login`, with `parent=keycloak.v2`.** It holds:
   - `template.ftl`, keycloak.v2's page frame with marked changes: the favicon, the preloaded font, and the `<body>` (decision 7). The `<head>` scripts and the nested sections the page templates fill are keycloak.v2's;
   - `resources/css/legaldesk.css`, which maps PatternFly 5's variables to the DS tokens and restyles the card, inputs, buttons, links and alerts like the app;
   - `resources/css/tokens.css` and the Open Sans files (SIL OFL 1.1), **generated** from `web/src/theme/tokens.css` and the app's `@fontsource-variable/open-sans` by `web/scripts/sync-login-theme.mjs`. `make lint` fails when they are stale and `make format` rewrites them, so the sign-in pages can't drift from the app's colours or font;
   - `messages/messages_{pt_BR,en,es}.properties`: the app's wording (`docs/terminology.md`; Spanish with *tú*), overriding only the keys Users see. Every other key keeps Keycloak's own translation.

   Every other template (OTP, required actions, errors, WebAuthn, identity provider links) is keycloak.v2's, so it gets the theme through the CSS and keeps working when Keycloak adds pages.
2. **Light and dark follow the system** (`prefers-color-scheme`): the sign-in page has no theme switch, and the User's theme choice in the app is not known before sign-in. keycloak.v2's `darkMode` adds PatternFly's dark class on the same media query.
3. **WCAG 2.2 AA:** the theme uses only token pairs that `web/scripts/check-contrast.mjs` checks in both themes; the pairs specific to these pages (links and alerts on the card, input and outlined-button borders) are listed there. Fields keep Keycloak's ids and labels (`#username`, `#password`, `#kc-login`), which the e2e sign-in relies on.
4. **Realms select it with `loginTheme: legaldesk`**: `realm-dev.json` does, and every realm we provision (Tenant realms, the Operations Console realm) must. Locally `compose.yaml` mounts the folder into `/opt/keycloak/themes/legaldesk`; `start-dev` doesn't cache themes, so edits show on reload.
5. **Production ships the theme inside our Keycloak image.** `infra/keycloak/Dockerfile` copies the folder into the pinned upstream image (same version as `compose.yaml`). CI will build and push it to the registry with the app images (ADR-0004, one artifact for SaaS and on-premises), and the Helm chart will reference that image instead of `quay.io/keycloak/keycloak`. On-premises installs get the same image. No volume or init container is needed, and the theme version always matches the release.
6. **Account console and e-mails are not covered yet.** The account console (keycloak.v3, React) and e-mail templates keep Keycloak's look until a later slice; Users reach the account console only through Keycloak links today.
7. **Page frame (revised 2026-11-29, after the product owner found the first version "a bare card on an empty page").** A split sign-in layout with the DS look (`docs/ux/ds-fidelity.md`, "Sign-in pages"): a **form panel** (product mark, a quiet language control in the corner, title and a one-line subtitle per page, 44 px fields with the password toggle inside the field, "Lembrar de mim" on the left and "Esqueceu a senha?" on the right, a full-width primary button, and a footer with Help, Privacy and the version) beside a **brand panel** (the app header's brand colours as a gradient, the wordmark, a one-line value proposition and an abstract SVG drawn for us; no photos or third-party art). Below 900 px the brand panel becomes a 56 px header. Every Keycloak page (forgot password, new password, OTP, error, info, sign out) uses the same frame.
   - The footer's links and version come from the Keycloak container's environment (`LEGALDESK_HELP_URL`, `LEGALDESK_PRIVACY_URL`, `LEGALDESK_VERSION`, read by `theme.properties`); a link without a URL is not shown. `compose.yaml` sets placeholders; the image takes the version as a build argument.
   - Fields and the primary button are 44 px (the app's DS buttons are 34 px): sign-in is often on a phone, and 44 px is the platform touch-target convention. The radius is DS `radius/md` (6 px).

## Considered options

- **keycloakify (MIT):** the pages would be React components sharing code with the app (shadcn components, `tokens.css` directly). Rejected for now: it adds a Vite build and a JAR to the Keycloak image pipeline, a dependency whose release cadence must follow Keycloak's, and every Keycloak page becomes our code to maintain, while our needs (colours, font, header, wording) are met by CSS and one template. Revisit if the sign-in pages need behaviour the FreeMarker templates can't give (for example a Tenant picker before sign-in).
- **Extending the `base` theme instead of `keycloak.v2`:** we would rewrite every template and its markup for accessibility ourselves. keycloak.v2 already gives accessible PatternFly 5 markup, dark mode and the RTL and password-visibility scripts.
- **Copying the DS values into the theme by hand:** simpler, but they would drift from `tokens.css`; the generator plus the lint check cost little.
- **Loading Open Sans from Google Fonts:** allowed by our font rule, but the bundled files are the app's own, avoid a third-party request on the sign-in page, and work on-premises without internet access.

## Consequences

- **Keycloak upgrades:** re-copy keycloak.v2's `template.ftl` for the new version and re-apply the three changes marked `LegalDesk:`; then check the sign-in e2e (`web/e2e/sign-in-page.spec.ts`) and the pages listed above.
- **A running local stack** keeps its imported realm: after pulling this change, recreate Keycloak (`docker compose up -d --force-recreate keycloak`, or `make reset`) so it re-imports `realm-dev.json` with the theme and the forgot-password link.
- **Forgot password and "Remember me" are on in the local realm** (`resetPasswordAllowed`, e-mail to Mailpit; `rememberMe`). Whether a Tenant that signs in through its own identity provider (Entra ID, Google) shows it is a per-realm setting decided at onboarding.
- `docs/ux/ds-fidelity.md` lists the sign-in pages among the screens that follow the DS.
