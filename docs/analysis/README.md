# Analyses and decisions

Analyses written for the product owner: options, legacy research and recommendations that fed a decision or a Spec. Each file is dated (the day it was written) and kept as it was, so the reasoning behind a decision stays findable. They are not binding: what was decided lives in the ADRs ([index](../adr/README.md)) and the Specs ([index](../specs/INDEX.md)); a file here says where its outcome went when that is known.

Legacy evidence is cited as `file:line` in the LegalDesk 12 and SISJURI v11 source trees (ADR-0014). Like everything in this repository, these files hold no customer data: code, DDL and settings only, never rows.

| Date | Analysis | Outcome |
| --- | --- | --- |
| 2026-12-04 | [Billing office and expenses, from Pré-fatura to Minuta/Fatura (SISJURI, LegalDesk 12)](2026-12-04-billing-office-and-expenses.md) | Billing office on the Billing Arrangement, frozen on the Pre-bill (PR #304); expenses became milestone 5b, [`expenses.md`](../specs/expenses.md) |
| 2026-12-05 | [Pre-bill reviewers: where they are set up, and how none goes missing](2026-12-05-prebill-reviewer-setup.md) | Open: options A-D, Option B recommended; questions for the owner and the Domain Expert in §8 |
| 2026-12-05 | [Edit Total: LegalDesk 12's second mode, and Edit Total at scale](2026-12-05-edit-total-ld12-modes.md) | Open; was still in progress when copied here. Feeds [`prebill-review.md`](../specs/prebill-review.md) §3.5-§3.6 |
| 2026-12-05 | [Invoice documents: what a firm can customize](2026-12-05-invoice-documents-customization.md) ([pt-BR](2026-12-05-invoice-documents-customization.pt-BR.md)) | Open: options A-C, Option B recommended; feeds [`invoices.md`](../specs/invoices.md) §3.8 (PR #354) |

New analysis: add `YYYY-MM-DD-<topic>.md` and a row above, in the same PR as the Spec or ADR it supports when there is one.
