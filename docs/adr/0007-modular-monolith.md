# Modular monolith, not microservices

The backend is one deployable application split into strictly isolated modules (Legal, Time & Expense, Billing, Receivables & Payables, Accounting Export, ...), each owning its own tables and talking to the others only through in-process interfaces and events. Background jobs run in a separate worker process built from the same code. Microservices were rejected: with 3 engineers and on-premises installs that must stay light (2–3 containers + PostgreSQL), their operational cost outweighs any benefit. Module boundaries keep a later split possible if one module ever needs to scale on its own.

> **Amended by ADR-0031:** a module may declare database foreign keys to another module's records that are never deleted.
