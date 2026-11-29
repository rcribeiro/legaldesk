# Help Assistant answers from Feature Guides and a user Help Reference

Extends ADR-0013 (Feature Guides enforced by CI) with a second user source, the **Help Reference**, and fixes how Help Assistant level 1 (PLAN, "Assistive platform") is built. Applies ADR-0011 (data residency) and ADR-0025 (no real data to agents) to it. Direction approved by the product owner on 2026-11-29; the behaviour, Acceptance Examples and PR plan are in `docs/specs/help-assistant.md`.

Users will ask "why does the LEDES file show the gross amount?", "when do withholdings appear?", "what changes in 2027?". The answers exist today only in developer documents: ADRs, Specs, `docs/rules/brazilian-tax-legislation.md`, legacy research and Domain Expert questions. Those are written in English, cite legacy `file:line`, list Suspects, rejected options and open questions, and can describe behaviour the code doesn't have yet. An assistant that read them would answer in the wrong language, quote internal debate as fact and promise unshipped behaviour. ADR-0013 already says a Help Assistant answering from stale docs is worse than none.

## Decision

### 1. Sources: Feature Guides and the Help Reference, nothing else

- **Feature Guides stay the single source of user help** for the help panel, Guided Tours and the Help Assistant (ADR-0013). When a Feature ships, its guide carries the **user-facing version of the decisions** in its ADR and Spec: what the screen does, why, and what changes on known dates. Example: the e-billing guide explains that the LEDES amounts are gross, when withholdings appear and what 2027 changes, citing the law, in user words.
- **A Help Reference** holds what belongs to no single Feature, in pt-BR, en and es: the glossary in user words (what a Billing Arrangement, a Payor or the Billing Increment is) and short **Rule Notes** such as the tax rules behind invoices.
  - It lives in `web/src/help/reference/<topic>/` with `pt-BR.md`, `en.md`, `es.md` and `meta.json` (`kind`: `term` or `rule`; the Features it relates to; for a Rule Note, `rulesAsOf` and `sources`: each a citation such as "LC 116/2003, art. 7" with the official URL).
  - It ships with the web bundle and the release, like the guides, and the help panel shows it as a "Reference" tab.
  - The Feature Guide check (`web/scripts/check-feature-guides.mjs`) also checks it: three languages, the same sections in each, valid links and anchors, and for a Rule Note a `rulesAsOf` date and at least one source.
  - A Rule Note is the user wording of the Regulation Reference and `docs/rules/`. The Domain Expert approves it before merge, and it says only what the code does.
- **Developer sources are never fed to the assistant**: `docs/` (ADRs, Specs, rules research, legacy research, PLAN, terminology), Domain Expert questions, code and commit history. The index builder reads only `web/src/features/*/guide/*.md` and `web/src/help/reference/**`, and a test fails if a chunk comes from anywhere else.
- **Answers about legislation always cite the law and show the "rules as of" date.** The panel shows them under the answer from the cited Rule Note's `meta.json`, so they don't depend on the model writing them.

### 2. Behaviour (level 1)

- It answers **only from those sources**, in the User's language (the UI locale), with **deep links** to the page and section and a **"Show me"** button that starts the related Guided Tour.
- It **says when it doesn't know**, links the closest sections, and offers the support hand-off (PLAN, "Escalation").
- It **never states a tax, billing or deadline rule that is not in a cited section.** A check, not just the prompt, enforces this (§6).
- It **never reads Tenant data** at level 1: no records, no configuration values, no tools. It may receive the route of the current page and the Feature it belongs to, which are product facts, not Tenant data. The Tenant-data assistant is level 2, opt-in, part of the AI add-on (PLAN; ADR-0022).

### 3. Retrieval: a build-time index shipped with each release

- At build time, a script splits every guide and Reference topic into **chunks, one per `##` section**, with its H1 and H2 path, per language.
- Each chunk keeps its Feature or topic, anchor, route, related tour ids, and `kind`/`rulesAsOf`/`sources` for Rule Notes. The script writes `help-index.<lang>.json` with the release version and a content hash, and Host.Api embeds it.
- At question time the server pins the **current page's guide** and picks the top sections with **BM25 lexical search** (written in C#, no dependency), with synonyms per language drawn from `docs/terminology.md` at build time.
- Up to about 8 sections (~6K tokens) go to the model. Chunks of Features switched off for the Tenant (feature flags) are dropped before ranking.
- Options considered:
  - **An external vector database** (pgvector, OpenSearch, a hosted service). Rejected: the corpus is small (thousands of sections, not millions), changes only per release, and must match the Tenant's release exactly. A database adds infrastructure, per-Tenant sync and a second place for help to go stale.
  - **Embeddings.** Rejected for now: they need an embedding model and provider, and so a second processor under LGPD and another cost line. Lexical search on curated, well-titled sections with domain synonyms is enough for level 1. The golden set (§7) measures retrieval, and if recall falls below the gate, a superseding ADR may add embeddings built at build time and stored in the same index file, still with no database.
  - **Sending the whole corpus every time** (cached). Rejected: cheap while the product is small, but it grows with every Feature and dilutes the answer. Pinning the page's guide gives most of that benefit.

### 4. Model: the latest small Claude model, configurable

- The default is the **latest small Claude model**: Claude Haiku 5.5 (`claude-haiku-5-5`) on 2026-11-29, listed at US$0.10 / US$0.50 per million input / output tokens.
- It is configured per feature behind one interface (`IHelpAnswerModel`, PLAN "AI eval gate") with setting `Help:Model`. Changing it is a PR that passes the eval gate (§7).
- Low effort; streaming; the system prompt and instructions form a stable, cached prefix (prompt caching).
- The sections go in as `document` blocks with **citations enabled**, so every cited span maps back to a chunk id. Structured outputs are not used, because the API refuses them together with citations.
- Typical cost per answer: about 7K input tokens and 400 output tokens, roughly US$0.001, so it fits PLAN's "included in the subscription".
- Options considered: a larger model (better prose, 10–40× the cost, not needed to restate curated text); an open-weights model self-hosted in `sa-east-1` (no third-party processor, but GPU cost and operations out of proportion for a docs assistant; kept as a fallback if a customer refuses any external processor); no model, search only (the help panel already searches; it doesn't answer a question).

### 5. Where it runs; data residency and LGPD

- A `Help` module in **Host.Api** (`src/Platform/Help`): `POST /api/help/answers` (streamed), `POST /api/help/answers/{id}/feedback`. The browser never calls the model provider and holds no key.
- **What is sent to the model provider:** the system prompt, the selected guide and Reference sections (product text), the User's question, the UI language and the current page route. **No Tenant data is sent**: no records, names, Tenant or User identifiers, configuration or Custom Fields. The only personal data that can leave is what a User types into the question, and the notice below asks them not to.
- Provider: Claude through **Amazon Bedrock in `sa-east-1`** when the configured model is offered there (ADR-0012), otherwise the Anthropic API. ADR-0011 already allows either for this level, because it carries no Tenant data. The provider and region are configuration, and the LGPD notice names them.
- **LGPD notice** (in the UI, three languages), on first use and always visible in the panel footer: what is sent, to whom, that the question is not stored (§8), and "don't type client data". It is a processing notice, not consent; legal bases and the DPA chain (customer → TOTVS → Legal Desk → model provider) are the Spec's open item for the DPO.
- **Tenant Admin can turn it off**: the Tenant Setting `help.assistantEnabled` (ADR-0044), on by default per ADR-0011. When off, the help panel shows guides, Reference and tours only. The Operations Console has a platform-wide kill switch. An on-premises install without outbound access has it off.

### 6. Guardrails

- **Scope:** the system prompt limits answers to LegalDesk use as described by the sources. Anything else (general legal advice, legislation not in a Rule Note, procedural deadlines, the User's data) gets a fixed refusal message in the User's language, with the closest sections linked.
- **Citation required:** an answer with no citation is replaced by the "I don't know" message, with the top retrieved sections listed as links.
- **No invented rules:** every number, percentage, money amount and date in the answer must appear in a cited chunk, after locale normalisation. Otherwise the answer is replaced by the cited sections' own text, with a note.
- **Prompt injection:** guides and Reference are trusted, but the User's input is not. The question goes only in the user turn, wrapped and length-limited (1,000 characters).
  - The model has **no tools** at level 1, so an injected instruction has nothing to call.
  - The answer is rendered with the help panel's Markdown subset (never HTML). Only links to cited sections' routes and anchors and to `sources` URLs are kept; any other link is dropped.
  - The system prompt and the index are not secret, so leaking them costs nothing.
  - The golden set includes injection attempts.
- **Logs:** no question or answer text in logs or traces. Only ids, the index version, cited chunk ids, token counts, latency, outcome (answered, don't know, refused, rate limited) and the Tenant id for metering.

### 7. Evaluation

- A **golden Q&A set per language** in `tests/help-assistant/golden/{pt-BR,en,es}.jsonl`, with synthetic questions only (ADR-0025). Each case lists:
  - the question and page;
  - the sections that must be cited (at least one);
  - facts the answer must contain or must not contain;
  - or that it must refuse or say it doesn't know.
- **Every PR in CI**, deterministic and with no model call: the index builds; every case's expected sections exist; and BM25 retrieval puts an expected section in the top 8 for at least 90% of cases per language. A guide edit that breaks retrieval fails like a broken tour anchor.
- **The model gate** (PLAN, "AI eval gate"): on PRs that change the prompt, model, index builder or golden set, and nightly. It runs the full set against the model:
  - deterministic checks: citation present and expected, facts, refusals, numbers in sources;
  - Claude as a checklist judge for language and tone.
  - A PR can't merge below threshold, and the report shows quality, cost and latency. The thresholds are in the Spec.
- Every Feature PR that adds or changes guide sections adds at least one golden case per language for them.

### 8. Versioning, feedback, accessibility

- **Versioning:** the index is part of the release, so answers always match the Tenant's version (SaaS: the latest, filtered by its feature flags; on-premises: the installed package). Each answer records the index version and hash.
- **Feedback:** 👍/👎 on each answer, with an optional reason (wrong, incomplete, didn't find it, other).
  - It stores the answer id, index version, language, cited chunk ids, outcome and verdict, with **no question text, answer text or User id**. The Tenant id is kept for aggregates only.
  - Weekly, support reviews 👎 rates and "don't know" rates per section and per Feature. Guide authors fix the section, and a human writes a synthetic golden case.
  - The User can also choose "Send my question to improve the help". Only then is the question stored, after automatic removal of CPF, CNPJ, e-mail and phone patterns, for 90 days. *Product owner to confirm* (it slightly exceeds "no personal data stored", and gives support the unanswered questions PLAN's escalation review needs).
- **Accessibility:** WCAG 2.2 AA.
  - An "Ask" tab in the help panel; the question field has a visible label; Enter sends and Shift+Enter starts a new line.
  - The answer streams visually, but screen readers hear it once complete (`aria-live="polite"`, plus `aria-busy` while streaming). The User can stop the answer.
  - Citations are real links, and "Show me" is a button with a name.
  - Focus returns to the field after an answer. Reduced motion means no typing animation.

### 9. Process

- The agent that builds a Feature **writes its guide sections from the ADR and Spec**, in user words and in three languages, and adds the golden cases.
  - Decisions users will ask about go in the guide, and rules shared across Features go in a Reference Rule Note with citations and `rulesAsOf`.
  - Never copy developer material (legacy `file:line`, Suspects, rejected options, open questions, unshipped behaviour).
- The reviewer checks that guide, Spec and code agree. CI keeps guides tied to code (ADR-0013) and retrieval tied to guides (§7). `CLAUDE.md` carries this as a working agreement.

## Consequences

- Help quality becomes a build property: a Feature without guide sections for its decisions produces "I don't know" answers that show up in the weekly review and the golden set.
- Rule Notes need Domain Expert approval and a periodic review of `rulesAsOf` dates. A note older than 12 months is listed in the weekly report, without failing CI.
- The Help Reference is new user-facing content to keep in three languages. It starts small: terms that appear in shipped Features, and the tax notes when Billing ships.
- Level 2 (Tenant data, MCP tools, ADR-0022) reuses the panel, index, guardrails and eval set, but needs its own ADR for consent and residency.

## Considered options

- **Feed the assistant ADRs and Specs too.** Rejected for the reasons in the context: wrong language, internal debate and unshipped behaviour.
- **Put the Reference under `docs/reference`.** Rejected: `docs/` is developer documentation, isn't shipped with the app, and is skipped by CI's code jobs. Next to the help panel, the Reference is versioned, bundled and checked like the guides.
- **A separate knowledge base or FAQ tool kept by support.** Rejected, as in ADR-0013: it falls behind the product.
