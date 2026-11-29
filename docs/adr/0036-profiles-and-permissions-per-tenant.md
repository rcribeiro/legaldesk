# Profiles and Permissions per Tenant; Keycloak signs Users in

Until now the API checked one Keycloak realm role, `tenant-admin`, for everything administrative, and every other signed-in User could do the rest. A law firm needs more than two kinds of User. Its lawyers, paralegals, trainees and secretaries are bound by the timesheet rules; its billing clerk (faturista) and reviewing partners are not, and only they may change who time is billed as. LegalDesk 12 does this with profiles (`SIS_PERFIL`): a User holds several (`SIS_USUARIOPERFIL`), picks one for the session (`LdClaims.SelectedRoleClaim`), and each profile turns business rules on or off (`SIS_PERFIL_RULE`, `RuleRegistryPrincipalDecorator.cs:118-141`). LegalDesk 12 ships no "advogado" or "faturista" profile, so every customer builds them by hand (research notes, §1).

The product owner decided that:

- a User can hold several **Profiles** and switch between them at the top right of the app, and the **Active Profile** decides what they may do;
- exemptions from timesheet rules are **Permissions** a Tenant Admin grants to a Profile, such as "may record time in a closed Matter";
- every Tenant starts with best-practice Profiles, which it may change, and it may add its own.

## Decision

1. **Keycloak authenticates; the platform authorizes.** Keycloak keeps passwords, MFA, federation and the `tenant` claim (ADR-0010). Profiles, their Permissions, Users' Profiles and the Active Profile are the Tenant's own data in its schema (ADR-0002), in the Identity module (`src/Platform/Identity`, tables `profile`, `profile_permission`, `tenant_user`, `user_profile`, `access_change`). A Tenant Admin changes them in the app without touching Keycloak, and the same data works in SaaS and on-premises installs (ADR-0004).
2. **The Keycloak realm role `tenant-admin` is only a bootstrap.** A User with it always holds the Tenant's Administrator Profile, so a Tenant can never lock itself out. The realm role `user` grants nothing by itself. No code checks realm roles for authorization (the role claim still feeds Conditions, as `user.roles`).
3. **Resolving a User's access**, once per request (`IAccess`, `Identity.Contracts`):
   - their Profiles are those assigned to them, plus the Administrator through the bootstrap;
   - a User with none gets the Tenant's **default Profile** (at most one; "Advogado" in the built-in set), which is what every User could do before Profiles existed;
   - the Active Profile is the one they last chose, if they still hold it; otherwise the Administrator if they hold it; otherwise the first by name;
   - their Permissions are the **Active Profile's only**. A User holding Faturista and Advogado acts as one or the other, never both at once, as in LegalDesk 12.
   The choice is stored per User (`tenant_user.active_profile_id`), so it follows them to another tab, device or API client. It is not stored in the token, so switching needs no new sign-in.
4. **The API checks Permissions, never roles.** Endpoints use `RequirePermission(Permissions.X)` (an ASP.NET Core authorization requirement, 403 when missing). Services that decide per record read the Permissions from `HttpContext.AccessAsync()` or receive them in their `Actor`. Permission keys (`Permissions` in `Identity.Contracts`) are stable strings stored in Tenant data: never renamed or reused. A new Permission is added to the catalogue, to the screen's labels in the three languages, and, if built-in Profiles should get it, to a migration that grants it to the rows whose `built_in_key` still exists.
5. **Built-in Profiles.** Every Tenant schema gets eight Profiles from a migration (`BuiltInProfilesSeed`, frozen once released), named in pt-BR like the rest of a Brazilian Tenant's data: Administrador, Sócio revisor, Advogado (default), Paralegal, Estagiário, Secretariado, Faturista and Somente consulta. Their Permissions are in the Profiles Feature Guide. The Tenant may rename, change or delete them (a held Profile can't be deleted), except the **Administrator, which always grants every Permission, including ones added later, and can't be changed or deleted**.
6. **Every change is recorded** in `access_change`, append-only, with who, when, the Profile's name at the time and what changed (`+time-entries.closed-matter -clients.edit`, `+Faturista -Advogado`): Profiles created, changed or deleted, a User's Profiles changed, and a User switching Profile. Tenant Admins read it in Administração › Perfis › Histórico. It names Users by sign-in only.
7. **The first Permissions** replace every former `tenant-admin` check without changing who can do what (the Administrator has them all; the default Profile has what any User had): `profiles.manage`, `configuration.manage`, `data-issues.manage`, `migration-report.manage`, `persons.merge`, `professionals.manage`, `activity-types.manage`, `time-entries.view-all`, `time-entries.record-for-others`. New ones make Somente consulta possible: `clients.edit`, `matters.edit`, `time-entries.record`. The timesheet exemptions are `time-entries.closed-matter` (wired to the closed-Matter rule now), `time-entries.closed-period` and `time-entries.over-daily-cap` (for the cut-off and Category daily cap rules when they are built). **`time-entries.change-billed-as`** lets a User set the billed-as Professional of a Time Entry, but never on their own time: a Timekeeper doesn't choose who their own time is billed as.
8. **Users are known by sign-in name.** The platform records a User the first time they open the app (name and e-mail from the token) and lets a Tenant Admin give Profiles to a sign-in name before that. Creating and inviting Keycloak accounts from the app is a later step of the Setup Checklist; until then, accounts are created in Keycloak.

## Considered options

- **Keycloak realm or client roles for everything** (one role per Profile, group mappings). Rejected: a Tenant Admin would need Keycloak admin rights per Tenant, roles are realm-wide while Profiles are per Tenant, switching the active role needs a new token, and on-premises installs would differ from SaaS.
- **Union of all the User's Profiles' Permissions**, with no switcher. Simpler, and common in North American products. Rejected by the product owner: LegalDesk 12 users switch profile, and acting as the Faturista should be a deliberate choice that the history records.
- **Active Profile in a request header**, chosen per browser tab. Rejected for now: every API client (MCP server, integrations) would need to send it, and switching would not be recorded. Stored per User, one choice applies everywhere.
- **Rule switches per Profile, as LegalDesk 12** (`SIS_PERFIL_RULE`, any rule on or off for any profile, including forcing disabled rules on). Rejected: it lets a Tenant turn off integrity rules (24 hours a day) and makes behaviour hard to support. Only named exemptions are Permissions.

## Consequences

- Every new endpoint that changes data declares the Permission it needs; review checks it. `LegalDeskRoles.TenantAdmin` appears only in the bootstrap.
- Users without a Profile keep working through the default Profile. A Tenant that removes the default makes such Users unable to change anything until a Profile is assigned.
- Work Groups (LegalDesk 12 `CAD_GRUPOTS`) will narrow `time-entries.record-for-others` and `time-entries.view-all` from "anyone" to a team (docs/specs/time-entries.md, question 1); the Permissions stay.
- Layout Conditions still see Keycloak roles (`user.roles`); exposing the Active Profile to Conditions (Layouts per profile, glossary) is a later change to the expression conformance cases.
