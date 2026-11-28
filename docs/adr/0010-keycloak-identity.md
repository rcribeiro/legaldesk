# Keycloak as the identity server

Authentication is delegated to Keycloak (open source, self-hostable), which provides local accounts with MFA, federation with each Tenant's Entra ID / Google / SAML provider, and tokens for the web app and public API. It ships as one more container in both SaaS and on-premises installs. We chose it over building sign-in with ASP.NET Core Identity + OpenIddict, which would save a container but leave us owning security-critical code.

## Consequences

- Keycloak also signs Legal Desk staff in to the Operations Console, through a separate realm with MFA.
