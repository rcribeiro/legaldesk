# One Automation engine: event, condition, actions — no scripts

LegalDesk 12's five automation mechanisms become one Automation model: an **event**, a **condition** in the safe expression language (ADR-0019), and typed **actions**. The five mechanisms are:

- workflow templates
- Ato rules
- distribution rules
- request rules
- the `SIS_GATILHO` stack interpreter configured by SQL

The actions are:

- create a Deadline or task tree, counting business or calendar days
- assign someone, by strategy
- notify
- set a field
- call a webhook

Every run is logged, and loop protection is built in. We rejected keeping a general scripting language: it is the source of the recursion and swallowed-error bugs listed in LegalDesk 12's `rules.md`, and it cannot be supported safely in multi-Tenant SaaS.

## Consequences

- Deadlines are counted against a Court Holiday Calendar (national, state and municipal holidays, the court recess, per-court suspensions, office holidays), not office holidays alone.
- Deadline counting goes through the full Spec Factory, because a wrong deadline is malpractice.
