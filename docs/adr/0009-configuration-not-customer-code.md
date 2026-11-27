# Tenants differ only by configuration, never by code

The platform has no per-Tenant code: no forks, no Tenant-specific procedures, and no generated or patched assemblies. Tenants differ only through typed Tenant Settings, Custom Fields, configurable rules where the domain needs them (e.g. accounting entry mapping, billing rules), and the public API plus webhooks. This breaks with the Legacy Solution, where customer forks (e.g. Cescon), per-firm PL/SQL (e.g. Mattos Filho, Zilveti), DLL-patching screen customisation and `LDESK_CUSTOM` objects made upgrades costly and make multi-Tenant SaaS impossible.

## Consequences

- During Cutover, each legacy customisation must either become a general feature or be dropped, by explicit agreement with the Tenant.
