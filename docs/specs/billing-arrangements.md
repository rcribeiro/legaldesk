# Spec: Billing Arrangements

**Status:** Model and main rules accepted by the product owner on 2026-11-29 (ADR-0045); the open points are the Domain Expert questions in §10. Product owner decisions of the evening of 2026-11-29: the Billing Issue unit (§13), the Misto allowance (§4.3), migrated Misto contracts (§4.3, §8) and late Time Entries on Valor mínimo (§4.2). Product owner decisions of 2026-11-30: the leftover cent of a spread amount (§3 step 7, decision 35), Client defaults and the "apply to existing Matters" action (§1.3, decision 36), Exchange Rates (§13, decision 37); evidence from the printed SISJURI code in `docs/legacy/billing-open-points-research.md`. Legacy evidence in `docs/legacy/billing-arrangements-research.md` ("research"); source keys (IA, BO, BO4, S05, OBJ, ATU, RTF) are those of the research. Wording follows `GLOSSARY.md` and `docs/terminology.md`.

**In plain words:** a Billing Arrangement is the deal with a Client about how some of its work is billed. It says what kind of fee it is (hourly, fixed, mixed…), in which currency and language, from which office, who pays and in what share, who receives the invoice, the discounts and caps, and the fixed-fee instalments. Its **coverage** says which kinds of items of which Matters it bills, from which month: fees, flat-fee services, expenses, success fees. Most Matters have one arrangement of their own for everything. A firm that bills twelve Matters of one Client on one monthly invoice puts all twelve in one arrangement; a firm that bills a Client's expenses quarterly on a separate invoice covers the expenses of its Matters with a second arrangement.

**This Spec covers** the entity, its coverage and routing, discounts, the Valor mínimo and Misto definitions, Billing Issues, presentation, screens, rules, the move of Payors and Invoice Contacts from the Matter, and the Pre-load. **It does not cover** how a Pre-bill computes fee amounts (each Fee Type's billing method gets its own Spec, ADR-0014), the NFS-e treatment of discounts (Regulation Reference), success-fee conditions (on the Matter) or rates (ADR-0039).

## 1. Billing Arrangement

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Código | Code | Código | text | yes | Sequential per Tenant; migrated rows keep the legacy code |
| name | Nome | Name | Nombre | text ≤ 200 | yes | Unique per Client, ignoring case and extra spaces. Default for a Matter's own arrangement: the Matter's number and title |
| client | Cliente | Client | Cliente | Client | yes | Can't change after creation |
| feeType | Tipo de honorário | Fee type | Tipo de honorario | Fee Type | yes | Active Fee Types only. Its billing method decides which fields are required (§4) |
| currency | Moeda | Billing currency | Moneda de facturación | currency | yes | Copied from the Client |
| invoiceLanguage | Idioma do relatório | Invoice language | Idioma de la factura | language | yes | Copied from the Client |
| coverLetterLanguage | Idioma da carta | Cover letter language | Idioma de la carta | language | no | Copied from the Client |
| billingOffice | Escritório faturador | Billing office | Oficina de facturación | office | yes | Copied from the Client |
| billingAttorney | Sócio responsável pela cobrança | Billing attorney | Socio a cargo de la facturación | Professional | no | Copied from the Client |
| paymentMethod | Forma de pagamento | Payment method | Forma de pago | list | no | Copied from the Client |
| bankAccount | Conta corrente | Bank account | Cuenta bancaria | account | no | Copied from the Client |
| invoiceTemplate | Tipo de relatório | Invoice template | Modelo de factura | template | no | Arrives with Invoices |
| grossUp | Gross-up (tipo, %) | Gross-up | Gross-up | type + % | no | Copied from the Client (LegalDesk 12 `CAD_CLIENTE.GROSS_UP_HONORARIOS`) |
| issSetting | ISS | ISS | ISS | N/D/R | no | LegalDesk 12 `ISS`; meaning per the Regulation Reference |
| closingType | Tipo de fechamento | Closing type | Tipo de cierre | list | no | LegalDesk 12 `ID_TIPO_FECHAMENTO` |
| serviceCode | Serviço | Service code | Código de servicio | service | no | For the NFS-e; arrives with it |
| draftRequired | Minuta obrigatória (prazo de aprovação) | Draft invoice required (approval days) | Borrador obligatorio (días de aprobación) | yes/no + days | no | LegalDesk 12 `MINUTA_OBRIGATORIA`, `PRAZO_APROVACAO_MINUTA` |
| presentation | Apresentação na fatura | Invoice presentation | Presentación en la factura | each Matter / as one Matter | yes | §5. Default: each Matter |
| presentedAs | Apresentar como | Present as | Presentar como | lead Matter or title | with "as one" | A covered Matter, or a title ≤ 200 |
| showLineMatter | Mostrar o caso de cada lançamento | Show each entry's matter | Mostrar el asunto de cada registro | yes/no | | Only with "as one Matter". Default no |
| billingStopped (per Item Kind) | Encerrar cobrança de honorários / tabelado / despesas / êxito | Stop billing fees / flat-fee services / expenses / success fees | Suspender facturación de … | yes/no + reason | | A reason is required to stop; recorded in history |
| separateExpenses | Separar honorários e despesas | Bill expenses on a separate invoice | Facturar gastos por separado | yes/no | | Default no |
| discounts | Descontos | Discounts | Descuentos | list | no | §3 |
| overallCap | Limite geral (moeda, valor, saldo inicial) | Overall cap (currency, amount, opening balance) | Tope general | money | per method | Currency, amount and opening balance all or none (SISJURI `CasoCadastroFA.pas:461-481`). Currency can't change once an Invoice used the cap (LegalDesk 12 `GuardaOrigemLimiteRegraFaturamento.cs:43-58`) |
| invoiceCap | Limite por fatura | Per-invoice cap | Tope por factura | money | per method | Same currency as the overall cap when both are set |
| fixedFee | Condições do fixo | Fixed fee terms | Condiciones del honorario fijo | group | per method | §4.1 |
| nonBillableActivityTypes / nonBillableExpenseTypes | Tipos de atividade / despesa não cobráveis | Non-billable activity / expense types | Tipos de actividad / gasto no facturables | lists | no | Copied from the Client on create |
| latestPrebillDay | Dia máximo de emissão | Latest pre-bill day | Día máximo de emisión | 1–31 | no | LegalDesk 12 `DIA_MAXIMO_EMISSAO` |
| instalmentsNeedApproval | Parcelas exigem aprovação | Installments need approval | Cuotas requieren aprobación | yes/no | | |
| narrative | Redação | Invoice narrative | Redacción de la factura | long text | no | Printed on Invoices |
| notes | Observação | Internal notes | Observaciones internas | long text | no | Never printed |
| active | Ativa | Active | Activo | yes/no + reason | | §2 rule 9 |
| ebilling | E-billing | E-billing | Facturación LEDES | override | no | Invoice-level fields only (§6) |
| customFields | | | | | | `IConfigurableEntity` "BillingArrangement" (ADR-0019) |

### 1.1 Billing Coverage

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| matter | Caso | Matter | Asunto | A Matter of the same Client |
| itemKind | Tipo de lançamento | Item kind | Tipo de registro | **fees** (Honorários / Fees / Honorarios), **services** (Tabelado / Flat-fee services / Servicios tarifados), **expenses** (Despesas / Expenses / Gastos), **successFees** (Êxito / Success fees / Honorarios de éxito) |
| fromMonth | A partir de | From | Desde | month |
| toMonth | Até | Until | Hasta | month, optional |
| matterDiscount | Desconto do caso (%) | Matter discount (%) | Descuento del asunto (%) | Fees rows only; replaces the arrangement's standard discount for this Matter (§3) |
| reason, by, at | | | | History |

The screen shows coverage as a grid: one row per Matter, one column per Item Kind, each cell "from … until …" or empty. Adding a Matter ticks the kinds; the default is all kinds not already covered elsewhere for the current month.

### 1.2 Payors (moved from the Matter; ADR-0024 rules unchanged)

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| person | Pagador | Payor | Pagador | Any Person with a CPF/CNPJ (or Foreign); appears once |
| billingAddress | Endereço de cobrança | Billing address | Dirección de facturación | An address of that Person. **The invoice and the NFS-e go here by default** (ADR-0045 §4) |
| share | Percentual | Share (%) | Porcentaje | > 0, two decimals; the shares add up to exactly 100.00 |
| poNumber | Número do pedido (PO) | PO number | Número de orden de compra | Optional, ≤ 50 |
| invoiceContacts | Contatos de faturamento | Billing contacts | Contactos de facturación | ADR-0035 §7, moved here: one or more, exactly one primary. A contact's delivery address is blank unless the invoice is mailed elsewhere; blank means the Payor's billing address |
| taxFields | Dados fiscais (IBS/CBS: regime, RAD, destinatário, exportação) | Tax details | Datos fiscales | Arrive with Billing, each with its Regulation Reference (SISJURI `CAD_MULTIPAYER_PASTA`) |

**Per-Payor overrides** (decided 2026-11-29; LegalDesk 12 BackOffice `CAD_REGRA_FATURAMENTO_PAGADOR`, BO:5586-5871). Each is optional; blank means **the arrangement's value**. The Payor row shows the **effective value** of each, marked "da regra" (from the arrangement) or "deste pagador" (overridden), and the arrangement's General tab warns "2 pagadores têm valores próprios" with a link. Each Payor receives its own Invoice for its share, and its overrides apply to that Invoice.

| Override | pt-BR | en | es | LegalDesk 12 column |
|---|---|---|---|---|
| discount | Desconto (%) | Discount (%) | Descuento (%) | `DESCONTO_PADRAO`. Replaces the arrangement's percentage discounts on this Payor's Invoice (§3) |
| grossUp | Gross-up (tipo, %) | Gross-up | Gross-up | `ID_GROSSUP`, `PERCENTUAL_GROSS_UP` |
| currency | Moeda | Billing currency | Moneda de facturación | `ID_MOEDA`. Conversion at the Exchange Rate is the Pre-bill Spec's |
| invoiceLanguage, coverLetterLanguage | Idioma do relatório / da carta | Invoice / cover letter language | Idioma de la factura / de la carta | `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA` |
| invoiceTemplate | Tipo de relatório | Invoice template | Modelo de factura | `ID_TIPORELATORIO` |
| paymentMethod | Forma de pagamento | Payment method | Forma de pago | `ID_FORMA_PAGAMENTO` |
| billingOffice | Escritório faturador | Billing office | Oficina de facturación | `ID_ESCRITORIO` (SISJURI also: `CAD_MULTIPAYER_PASTA.orgncodig`) |
| bankAccount | Conta corrente | Bank account | Cuenta bancaria | `ID_CONTACORRENTE` |
| billingProfessional | Profissional de cobrança | Collections contact | Responsable de cobranza | `ID_PROFISSIONAL_COBRANCA` |
| issSetting | ISS | ISS | ISS | `ISS` (N/D/R); meaning per the Regulation Reference |
| closingType | Tipo de fechamento | Closing type | Tipo de cierre | `ID_TIPO_FECHAMENTO` |
| serviceCode | Serviço | Service code | Código de servicio | `ID_SERVICO` |
| instalmentsNeedApproval | Parcelas exigem aprovação | Installments need approval | Cuotas requieren aprobación | `REQUER_APROVACAO_PARCELAS` |
| draftRequired | Minuta obrigatória | Draft invoice required | Borrador obligatorio | `MINUTA_OBRIGATORIA` |
| sendByEmail | Enviar fatura por e-mail | Email the invoice | Enviar la factura por correo | `ENVIA_FATURA_EMAIL`, `EMAIL_ENVIO` (→ Invoice Contact) |

**Built in plan step 4 (2026-12-01).** Invoice Contacts live in `billing_arrangement_payor_contact` (Person, chosen e-mail, delivery address and phone by reference to Legal's contact points, primary, order), with cross-module keys to `person`, `person_email`, `person_address` and `person_phone` (ADR-0031). The migration gives every existing Payor itself as its primary contact (contact id = Payor id, so it runs again safely). Validation on save: at least one contact and exactly one primary per Payor (`one-primary`), each Person once (`contact-duplicate`), contact points of that Person (`contact-point-not-of-person`) and not archived (`contact-point-archived`); a contact pointing at a point archived later shows the main one with a notice (ADR-0035 §3). A Payor sent without `contacts` or `overrides` keeps what it has. Merges move contacts to the kept Person (`IPersonsMergedHandler`).

Overrides built now: **currency, invoice language and cover letter language**, the arrangement fields that exist today; the view returns each Payor's `effective` values with their origin (`PayorTerms.Resolve`, the same function the Pre-bill snapshot uses, `prebill-emission.md` §3.3). The **discount** override (`discount_override_percent`, −99.99 to 100.00, not zero) is built (2026-12-01, after plan step 5): its effective value is its own or the arrangement's standard discount in force this month (`PayorTerms.Resolve(arrangement, payor, month)`), and `ArrangementMath.Payors` hands it to `PrebillMath`, which replaces the arrangement's percentage discounts on that Payor's share (§3 step 5; `prebill-emission.md` example 5). *Volumes and performance:* one nullable column on `billing_arrangement_payor`, read with the arrangement; no list field (only the arrangement's screen and emission read it). **Instalments need approval** is on the arrangement (plan step 6); a per-Payor override of it waits for a case that needs it. The others (gross-up, payment method, billing office, bank account, collections contact, ISS, closing type, service code, draft required, email the invoice, invoice template) are added together with the arrangement field each overrides, by the slice that brings that field (Client billing defaults, Draft Invoices, Invoices, NFS-e); until then the Pre-load keeps their legacy values in the Legacy Archive (ADR-0029). The merge screen still counts only Payor roles (`IPersonRoleReferences.PayorCountsAsync`); listing Invoice Contact roles there is a follow-up in Legal.

*Volumes and performance:* ≤ 3 contacts per Payor typically (≤ 20 on screen), so `billing_arrangement_payor_contact` ≈ 1.2 × Payors (≤ 2,000,000 rows for 1,000,000 arrangements in 5 years). Loaded with the arrangement (owned rows, one extra query per arrangement read); contact points of the contacts read in one call to `IPersonDirectory.ContactPointsAsync` per screen (IN lists of 500). The merge handler finds arrangements by the indexed `person_id` of Payors and contacts. No list shows contacts, so no list fields; the CSV export of arrangements is unchanged.


### 1.3 Client defaults (decided 2026-11-30, decision 36)

Fields marked "Copied from the Client" are copied when the arrangement (or the Matter's own arrangement) is created and never inherited live. The Client billing slice adds an explicit **"Aplicar aos casos existentes"** (Apply to existing Matters) action: the User picks the fields; the screen previews every Matter and arrangement that would change, with before and after, and lets the User leave some out; nothing is applied until confirmed, in one transaction, with an audit entry. It replaces SISJURI's `RCR.PDATUALIZACASOS`, which updated every Matter of the Client, open or closed, without a preview and committing before its update (`billing-open-points-research.md` §a). One level up, a Tenant-level list of **Client defaults** by Billing Currency and Person kind prefills new Clients, as SISJURI's `SSJR.CAD_PADRAOCLIENTE` does (§h of that research; glossary entry to propose before it is named in code).

## 2. Rules

1. **Coverage never overlaps.** For one Matter and Item Kind, two coverage rows (in any arrangements) can't share a month. Refused with 422 `coverage-overlap`, naming the other arrangement and the months. The save locks the Matter's coverage.
2. **Same Client.** Covering a Matter of another Client is refused (`arrangement-client-mismatch`).
3. **Routing.** An item is billed by the arrangement whose coverage of its Matter and kind includes the item's month: a Time Entry's day, an expense's date, a flat-fee service's date, a success-fee entry's due date. Fixed-fee instalments belong to their arrangement and are allocated to the Matters whose fees it covers in the instalment's reference month.
4. **Not covered, not billed.** Items with no coverage for their month are shown on the Matter's Billing card and in the Unbilled list as "not covered" and are never put on a Pre-bill. Recording them is allowed.
5. **New Matter.** Creating a Matter creates its own arrangement covering all four kinds from its opening month (Client defaults; Payor: the Client's Person at 100%, at its main address, itself as primary billing contact), unless the User picks existing arrangements of the same Client for some kinds; the remaining kinds go to the new arrangement.
6. **Moving coverage.** Choosing another arrangement for a Matter's kind from month *m* ends the current row at *m*−1 and starts a new one at *m*, with a reason, in one transaction. Unbilled items before *m* stay with the old arrangement; the dialog shows their count and value and offers an earlier *m*.
7. **Ready to bill** is computed (and stored per month for the list, recomputed after each save and when the month turns): at least one coverage row in force, Payor shares adding up to 100.00, and every field the Fee Type's method requires. Not ready → the arrangement saves; the screen lists what is missing; Pre-bill emission skips it and says why.
8. **Payor shares** are checked on every save on the server (`payor-shares-not-100`, `payor-duplicate`), not only in the browser (unlike SISJURI, research §4.3, and LegalDesk 12, research §2.4).
9. **Deactivate** asks for a last month: coverage ends there; unbilled items after it are listed to be covered elsewhere; items up to it can still be billed by it.
10. **Open Pre-bills keep their snapshot.** Every Pre-bill stores the arrangement's settings, Payors, Invoice Contacts and discounts as emitted. Any change applies from the next Pre-bill and is never refused because a Pre-bill is open; the arrangement shows "N open Pre-bills use the previous values" with links.
11. **History:** every change records who, when, the reason when asked, and before/after values.
12. **Delete:** only with no Pre-bill ever emitted; otherwise deactivate.
13. **Merge of Persons** (ADR-0028 §5, ADR-0035 §6): Payors and Invoice Contacts move to the kept Person, adding the shares of a Person that paid twice, exactly as `Matter.MovePayors` does today.
15. **Never uncovered** (decided 2026-11-30, ADR-0045 §2): a save that ends or removes coverage (coverage grid, deactivation) is refused with 422 `would-leave-items-uncovered`, naming each Matter, kind and month with unbilled items it would leave without an arrangement; "Change arrangement…" (move) is the one action that hands them over. Saving a Time Entry on an uncovered Matter, kind and month saves it, returns the warning `not-covered` and opens Billing Issue `not-covered` at once. The **Coverage Check** (Worker, nightly at 02:00 Brasília, and `POST /api/billing-issues/coverage-check`) opens or resolves those issues for every Matter. A Matter with no coverage at all (its creation failed after saving the Matter) gets its own arrangement from the nightly Coverage Check, with Billing Issue `arrangement-repaired`; a Matter's last coverage row can be ended but never removed (422 `last-coverage`), so "no coverage" only means that. The on-demand check is queued (202) and the Worker runs it within a minute (`GET /api/billing-issues/coverage-check/{id}` shows the result). A Time Entry that leaves a month (deleted, moved, made non-billable) settles that month's issue at once. Recording time never fails because of the check: its failure is logged and the nightly check repeats it.
14. **Changing the Fee Type** clears the fields the new method doesn't use, after a confirmation that lists them, and is refused while pending instalments exist (fixes LegalDesk 12's commented-out rule, research §8.3).

## 3. Discounts (ADR-0045 §5)

Every discount appears on the Pre-bill and the Invoice as a line with its label, base and amount, or, if the firm unticks "itemise", as a sentence the invoice prints ("Desconto contratual de 10% aplicado sobre os honorários"). Discounts are never folded into rates.

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| label | Descrição na fatura | Label on invoice | Descripción en la factura | Required, ≤ 100, three languages optional (the invoice language is used) |
| kind | Tipo | Type | Tipo | percentage / fixed amount |
| value | Valor | Value | Valor | % with two decimals (−99.99 to 100.00; negative = surcharge) or money in the arrangement's currency |
| appliesTo | Aplica-se a | Applies to | Se aplica a | Item Kinds; default fees |
| matters | Casos | Matters | Asuntos | All covered Matters (default) or a subset |
| base | Base | Base | Base | fees before discounts (default, SISJURI) / after the discounts above it |
| fromMonth, toMonth | Vigência | Valid | Vigencia | optional |
| itemise | Discriminar na fatura | Show as a line | Mostrar como línea | default yes |

**Standard discount** = a percentage on fees for all Matters, the first in the list (SISJURI `DESCPADRAO`, LegalDesk 12 `PERC_DESC_PADRAO`). A coverage row's **Matter discount** replaces it for that Matter (SISJURI per-Caso `DESCPADRAO`).

**Computation**, per Pre-bill, in exact decimals:

1. Per Matter, the fees (time plus flat-fee services, as SISJURI) and, if covered, expenses.
2. **Cap excess** (overall and per-invoice cap) and the **discount on the minimum** (Valor Mínimo, §4.2), from the method's Spec, on fees before discounts.
3. **Percentage discounts**, each on its base: fees before discounts, or the amount after the discounts above it.
4. **Fixed-amount discounts**, spread over the invoice's Matters in proportion to their fees.
5. A **Payor discount** replaces step 3's percentage discounts on that Payor's Invoice (its share of the fees).
6. **Invoice discount** typed by the reviewer (amount or % of fees, with a label): **replaces** the percentage discounts on this invoice by default, or **adds** to them when the reviewer chooses; spread like a fixed amount.
7. Each discount is rounded to cents once per Matter; the remainder of a spread amount goes to the Matter with the largest base **after conversion to the invoice currency**, ties to the lowest Matter number (*decided 2026-11-30, decision 35*; the same rule spreads amounts over e-billing lines, ties to the earliest line). An Intentional Divergence from SISJURI, which compares before conversion and never applies its fix-up (research Suspect 7; `billing-open-points-research.md` §d).
8. **Discounts never exceed the amount they apply to** (decided 2026-11-29). If the arrangement's discounts would, that arrangement's Pre-bill is not generated and a Billing Issue `discounts-exceed-amount` names each discount, its base and the excess (§13). A reviewer's invoice discount above the fees of an existing Pre-bill is refused on save with 422 `invoice-discount-exceeds-fees` (SISJURI `TBI_MINUTA_VALIDA_VALORES`, ATU:11240-11244).

**Built in plan step 5 (2026-12-01).** Discounts are rows of `billing_arrangement_discount` (label in three languages, kind, value `numeric(18,2)`, Item Kinds, Matters as a JSON array of covered Matter ids, base, validity months, itemise, print order), saved with the arrangement (`discounts` on `PUT /api/billing-arrangements/{id}`; left out keeps them; ids keep rows). The standard discount is computed, never flagged: the first discount in force in the month (print order, then id) when it is a percentage on fees with no Matter subset; an ended discount is skipped. The Matter discount is `billing_coverage.matter_discount_percent` on fees rows only (`fees-only` otherwise), sent with the coverage. Presentation is `presentation`, `presented_as_matter_id` (a covered Matter) or `presented_as_title`, and `show_line_matter`. Validation: label required ≤ 100; a percentage is −99.99 to 100.00 and not zero; a fixed amount is more than zero; Matters must be covered by the arrangement (`matter-not-covered`); a period's end is not before its start. `ArrangementMath.FeesDiscounts(arrangement, month)` gives `PrebillMath` the discounts on fees in force in a month, the standard one marked. Only discounts on fees reach a Pre-bill in milestone 2; the other Item Kinds are stored for their slices, and the guide describes neither printing nor them. The arithmetic of steps 3-8 is `PrebillMath` (`prebill-emission.md` §3.6), with its vectors in `tests/conformance/prebill-math.json`. Two points the text above leaves open, decided in the function: a Matter discount applies as its own line when the arrangement has no standard discount in force; a percentage invoice discount is `Money.Round(fees × %)` once for the Pre-bill and then spread like an amount. The Payor discount override (§1.2) is stored with the overrides of plan step 4 once it is on main; the function already takes it.

*Volumes and performance:* ≤ 5 discounts per arrangement (≤ 5,000,000 rows in 5 years), read with the arrangement (auto-included, one extra query per read); no list shows them, so no list fields or export columns (the arrangements export is unchanged).

## 4. Fee Types

Tenant Admin list (`fee_type`): code, name in pt-BR/en/es, **billing method**, active. Methods (decided 2026-11-29):

| Method | pt-BR | Requires | Legacy |
|---|---|---|---|
| hourly | Hora | — | SISJURI Hora; LegalDesk 12 001 |
| hourlyOverallCap | Hora – limite geral | overallCap | LegalDesk 12 002; SISJURI "Valor Limite" |
| hourlyInvoiceCap | Hora – limite por fatura | invoiceCap | LegalDesk 12 004 |
| fixedInstalments | Fixo – parcelado | fixedFee | LegalDesk 12 003, 005, 006; SISJURI "Partido Fixo", "Parcelamento" |
| mixed | Fixo e hora – misto | fixedFee + excess terms (excess frequency; allowance per excess period as value or hours) | LegalDesk 12 007; SISJURI "Misto", "Hora e Fixo" |
| minimumValue | Valor mínimo | fixedFee (minimum per period); optional % discount on the minimum, or an hour allowance (migrated) | SISJURI "Valor Mínimo" (`EXCEDENTEFIXO = 'S'`) |
| noCharge | Não cobrar | — | SISJURI `TPCOBNCOBRAR`; LegalDesk 12 009 |

### 4.1 Fixed fee terms and instalments

Fields (SISJURI `CasoCondicoesTipoFatFA.dfm:99-450`, LegalDesk 12 `_FX` columns): currency, base value, base date, billing periodicity (months), reference period start and end, first due date, correction (none / index / conversion table) with its index and periodicity, number of instalments, "open-ended" (next instalment created after each one is billed), "bill at the end of the Matter", excess terms for mixed (excess frequency in months, SISJURI `PERCOBEXCEDENTE`; allowance per excess period as a value or as hours included: SISJURI `TIPOCOBEXCE` V/H with `VALORBASE` or `LIMHORADESC`, RTF:2844-2858) and the optional % discount on the minimum for minimum value, instalment description for the invoice.

Instalments: number, **Matter** (the covered Matter the instalment is billed on; migrated: SISJURI `FAT_CONDVENCIMENTOS.PASTA`; added 2026-12-01, `docs/specs/prebill-emission.md` §3.4), reference period, due date, base and corrected value, currency, description, review note, status *pending / on a Pre-bill / billed / written off*. "Generate instalments" refuses with required fields missing or pending instalments present. A billed or written-off instalment can't be edited or deleted (SISJURI `CasoVencCondCobFA.pas:161-185`). Correction and amounts are computed by the fixed-fee Spec; this Spec stores them.

**Built in plan step 6 (2026-12-01; `prebill-emission.md` §9 step 4).** The terms are columns of `billing_arrangement` (`fixed_*`); a fixed-by-instalments arrangement is *Ready* once currency, base value, periodicity, reference start and end and first due date are set (`fixed-fee` missing otherwise). `instalments_need_approval` is on the arrangement. Instalments are `fixed_fee_instalment` (arrangement, Matter with a cross-module key to `matter`, number, reference period, due date, base and corrected value, currency, description, review note, status *Pending / OnPrebill / Billed / WrittenOff*, approval with who and when, legacy key and legacy invoice key, `IVersioned`). **Generation** (`POST …/instalments/generate`, `FixedFeeSchedule`) follows SISJURI's "Parcelar" (`BCSCadastro/Frames/CasoCondicoesTipoFatFA.pas:171-225`): refused while a required term is missing (`fixed-fee-incomplete`, the same six fields SISJURI requires, `:178-185`) or pending instalments exist (`pending-instalments`); due dates from the first due date every *periodicity* months (always counted from the first due date, so a 31st stays the month's last day) while on or before the reference end; base value each; reference period from the first day of the previous due date's month to the day before the first day of its own due date's month. *Divergence to confirm:* SISJURI starts the first instalment's period one month before the first due date whatever the periodicity (`:204`, `vVencOld := StartOfTheMonth(IncMonth(DATA_VENC, -1))`) and never reads `DATAREFINI`; the platform starts it at the reference start, which gives the same period for a monthly fee whose reference start is the month before the first due date (prebill-emission.md §8, question 3). At most 600 instalments per generation. The instalments go on the given Matter, by default the fees-covered Matter with the lowest number. Pending instalments can be added, changed (Matter covered by the arrangement's fees, period, due date, value, texts), approved or unapproved and deleted; any other status answers 422 `instalment-locked` (SISJURI `CasoVencCondCobFA.pas:161-185`). Changing the Fee Type is refused while pending instalments exist and clears the terms when the new method has none (§2 rule 14; the screen shows the terms only for fixed, mixed and minimum value). Every change is a history row (`Instalments generated / added / changed / approved / approval removed / deleted`). Emission (`MarkOnPrebill`, `Release`) and the Pre-load (`ApplyLegacy`) use the entity's methods. Correction, open-ended renewal and "bill at the end of the Matter" are stored only (milestone 3 and the emission Spec). Tenant Settings `billing.instalmentLeadDays`, `billing.instalmentLeadDaysForeign` (0–365, default 0) and `billing.fixedFeeConsumesTime` (default on) are on Configurações › Honorário fixo; emission reads them.

*Volumes and performance:* `fixed_fee_instalment` up to 3,000,000 rows in 5 years (prebill-emission.md §4); indexes `(arrangement_id, status, due_date)` for emission, `(arrangement_id, due_date, instalment_number)` for the arrangement's list (keyset, ≤ 200 a page, counts per status in one grouped query), `(matter_id)`, unique legacy key. Generation writes ≤ 600 rows in one transaction (one insert batch). No list outside the arrangement shows instalments, so no list fields or export columns for them. Numbers are unique per arrangement (`ux_fixed_fee_instalment_number`; the Pre-load numbers migrated instalments per arrangement, since one arrangement can gather several SISJURI Casos with their own `SEQUENCIA`); adding and generating take the arrangement's numbering lock (`billing_counter` row `instalments:<id>`) and answer 409 on a concurrent change. **Arrangements list:** `instalmentsNeedApproval` (boolean), `fixedCurrency` (code), `fixedFirstDueDate` and `fixedReferenceEnd` (dates) are list fields (filter, sort, advanced filter); the CSV also exports base value, periodicity, reference start, correction and open-ended. Not list fields: base value and periodicity (nullable numbers, which `ListFields` doesn't filter yet; exported), base date, correction index and periodicity, bill-at-end and description (only the arrangement's own screen and milestone 3 read them).

### 4.2 Valor mínimo (decided 2026-11-29)

Each billing period bills the **greater of the hours' value and the fixed minimum** for that period. Shown on the invoice as the hours and, when they fall short, a line "Complemento ao valor mínimo".

| Month | Hours' value | Minimum | Billed | Lines |
|---|---|---|---|---|
| 2027-01 | 8.000,00 | 10.000,00 | **10.000,00** | Hours 8.000,00; Complemento ao valor mínimo 2.000,00 |
| 2027-02 | 13.500,00 | 10.000,00 | **13.500,00** | Hours 13.500,00 |
| 2027-03 | 10.000,00 | 10.000,00 | **10.000,00** | Hours 10.000,00 |

How SISJURI does it, and the platform with it (research §4.7):

- **The period** is the fixed fee's billing periodicity (`PERCOBFIXO`), from the first reference period. Only Time Entries dated in that period count; each period is compared with its own minimum, nothing is carried to the next one.
- **A period with no hours still bills the minimum** when it ends (SISJURI offers the Caso when its reference period ends inside the emission period, ATU:4665-4692).
- **Invoicing a period closes it** and opens the next one; cancelling that invoice reopens it (OBJ:11702-11707; BCSCadastro objects :891-904).
- SISJURI's optional "% Desc." on the minimum (migrated arrangements; OBJ:12776-12782): the bill is `max(hours − minimum, 0) + minimum × (1 − %)`, the % shown as "Desconto sobre o valor mínimo": with 10% in 2027-01 it is 0 + 9.000,00 = **9.000,00**; in 2027-02 it is 3.500,00 + 9.000,00 = **12.500,00**.
- SISJURI's hour allowance on a Valor Mínimo (`TIPOCOBEXCE = 'H'`, migrated arrangements): the bill is the minimum plus the hours above the allowance at the period's average hourly value, on the same invoice (OBJ:12743-12756, 12777-12778). With a minimum of 10.000,00 covering 20 hours and 26 hours worth 13.000,00 (average 500,00), the bill is 10.000,00 + 6 × 500,00 = **13.000,00**.
- **A Time Entry recorded late, dated in a period already billed** (decided 2026-11-29): the platform recomputes that period and the next Pre-bill bills **only the difference**, `max(new hours' value, minimum) − already billed`, never below zero, as a line "Ajuste do valor mínimo – <period>" with the late entries listed. "Greater of hours and minimum" then stays true for every period, and the late work is never lost.

  | Step | January 2027 |
  |---|---|
  | Billed in February for January (minimum 10.000,00, hours 8.000,00) | 10.000,00 |
  | Late entries dated January, recorded in March | 3.000,00 of hours |
  | Recomputed January | max(8.000,00 + 3.000,00, 10.000,00) = 11.000,00 |
  | Billed on the next Pre-bill | 11.000,00 − 10.000,00 = **1.000,00** |

  Had the late hours been 1.500,00, January would recompute to max(9.500,00, 10.000,00) = 10.000,00 and nothing more is billed; the entries are marked billed under January's minimum. Hours already above the minimum (February, 13.500,00) plus 2.000,00 late → 15.500,00 − 13.500,00 = 2.000,00, the late hours in full.

  **Intentional Divergence from SISJURI** (research Suspect 9): SISJURI selects only entries dated inside the open period (ATU:4721, 4774), so a late entry is never offered again by emission and is billed only if someone adds it to a pre-bill by hand, in full. The divergence is listed for every Tenant that migrates Valor mínimo arrangements.

### 4.3 Misto (decided 2026-11-29)

A **fixed fee charged every period** at its own frequency, and the **excess of the hours' value over the fixed fee** billed at **its own frequency**, computed **over the whole excess period** (SISJURI evidence, research §4.7). Example: fixed R$ 10.000,00 billed **monthly**; excess billed **every three months**; hours' value 2027-01 R$ 12.000,00, 2027-02 R$ 7.000,00, 2027-03 R$ 14.000,00.

- Each month's invoice: fixed R$ 10.000,00. No hours on it (SISJURI attaches no Time Entries to a Misto fixed instalment, OBJ:7047-7053).
- After 2027-03, the excess invoice lists the quarter's hours (R$ 33.000,00) and bills the hours above the **allowance for the quarter**, never below zero. A month below the fixed fee offsets a month above it.

| | 2027-01 | 2027-02 | 2027-03 | Quarter |
|---|---|---|---|---|
| Hours' value | 12.000,00 | 7.000,00 | 14.000,00 | 33.000,00 |
| Fixed fee billed | 10.000,00 | 10.000,00 | 10.000,00 | 30.000,00 |
| Excess billed | | | | 33.000,00 − 30.000,00 = **3.000,00** |

**Why whole period, not month by month.** SISJURI's excess routine sums every hour of the contract's Casos in the hours period emitted and subtracts one allowance (OBJ:12716-12765); its help defines the excess frequency as "de quantos em quantos meses será gerada a pré-fatura para verificar as horas excedentes" (RTF:2844). So the quarter's hours are netted as a whole, never month by month.

**The allowance is per excess period** and stored on the arrangement:

- **As hours** (`TIPOCOBEXCE = 'H'`): the hours the contract includes per excess period, typed by the firm, as in SISJURI (`LIMHORADESC`, RTF:2858). The hours above it are valued at the period's average hourly value (OBJ:12743-12756). Example: 60 hours a quarter; the quarter's 66 hours are worth 33.000,00 (average 500,00) → 6 × 500,00 = **3.000,00**.
- **As a value** (`TIPOCOBEXCE = 'V'`; decided 2026-11-29): for a new arrangement it **defaults to the fixed fees of the excess period** (here 3 × 10.000,00 = 30.000,00) and the User can edit it; changing the fixed fee or either frequency proposes the new default again. SISJURI subtracts **one** `VALORBASE` here, which equals the fixed fees of the period only when both frequencies are equal (the usual monthly Misto); for a quarterly excess over a monthly fee it bills 33.000,00 − 10.000,00 = 23.000,00 (research Suspect 8).
- **Migrated** (decided 2026-11-29): a SISJURI Misto with a value allowance and an excess frequency longer than the fixed frequency **keeps SISJURI's allowance as it is**, one `VALORBASE` (10.000,00 in the example), so its invoices don't change at the Cutover, and gets Data Issue `misto-allowance-one-instalment` (§8) for the firm to confirm it or change the allowance to the period's fixed fees. With an hours allowance, or equal frequencies, nothing changes and no Data Issue is raised.

## 5. Invoice presentation (ADR-0045 §6)

- **Each Matter** (default): the invoice has a section per Matter.
- **As one Matter:** one heading, the lead Matter's number and title or a title typed for the arrangement; time, services and expenses are listed under it, with each line's real Matter only when "show each entry's matter" is on. Totals, discounts and taxes are the same as with "each Matter".
- Pre-bill review, reports, the Matter's financial position and e-billing files always keep each item's real Matter.
- Independent of the **Parent Matter**: a child Matter can have its own arrangement and presentation.

## 6. E-billing (ADR-0045 §7)

Effective Profile for an item, field by field: Matter override (client matter ID only) → the arrangement that bills the item (enabled, LEDES Format, E-billing Vendor, Code Set, required code types, law-firm ID, client ID, tax IDs, account type) → Client Profile. PO number: the Payor's. A Time Entry's codes are validated against the arrangement covering its Matter's fees for its month.

## 7. API and screens

- `GET/POST /api/billing-arrangements`, `GET/PUT /api/billing-arrangements/{id}` (with `version`, ADR-0026), `PUT .../{id}/coverage` (rows; validates overlaps), `POST /api/matters/{id}/billing-coverage/move` (kind, target arrangement, from month, reason), `GET /api/matters/{id}/billing-coverage?month=`, `POST .../{id}/deactivate|activate`, `GET .../{id}/history`, `GET /api/fee-types`, Tenant Admin `POST/PUT /api/fee-types`.
- **Billing Arrangements list** (`components/list`): filter chips Client, Fee Type, office, billing attorney; status tabs *Ready / Incomplete / Inactive* with counts; row "Ações": open, add Matter, deactivate.
- **Arrangement form:** tabs General, Coverage, Payors and contacts, Discounts, Fixed fee (per method), Presentation, E-billing, History.
- **Client:** "Billing arrangements" tab. **Matter:** a "Billing" card listing each Item Kind with the arrangement billing it this month (or "not covered") and "Change arrangement…".
- Feature Guide `web/src/features/billing-arrangements/guide/` (pt-BR, en, es; Guided Tour; field help).

### 7.1 Matters list: the arrangements that bill each Matter (2026-11-30)

The Matters list shows, filters and exports the Billing Arrangement(s) that bill each Matter **this month**, read through `IBillingCoverage` (`Billing.Contracts`); Legal never reads Billing's tables.

- **Column "Regra de faturamento" / "Billing arrangement" / "Acuerdo de facturación":** each arrangement covering any Item Kind of the Matter this month, by name, linked to it. When the kinds are billed by different arrangements (fees by one, expenses by another), every one shows, with the kinds it bills after its name ("honorários", "despesas"…); one arrangement billing every kind shows its name alone. A Matter no arrangement covers shows "Sem regra de faturamento" (muted).
- **Advanced filter "Regra de faturamento":** a searched picker of arrangements (`GET /api/billing-arrangements?search=`); the condition is `billingArrangementId:in:<ids>` or `notIn`, matching Matters that the chosen arrangements cover this month, any kind. Not a `ListFields` entry: the value is not a Matter column (another module's table), so it is handled before the list's own criteria and cannot be sorted by (ADR-0051 §5's rule for cross-module references).
- **Export:** columns `billing_arrangement_codes` and `billing_arrangements` (names, with the kinds when they differ, separated by "; ").
- **Permission:** `billing-arrangements.view` ("Ver regras de faturamento", `docs/specs/access-by-permission.md` §3.1-3.2: Administrador, Sócio revisor, Faturista, Administrador de faturamento, Administrador financeiro, and every Profile that edits arrangements or Fee Types). Without it the server leaves the arrangements out of the list's rows and the export's columns, refuses the filter (422 `field-not-permitted`, §4 there), and the screen hides the column and the filter. This PR adds the Permission and gates the Matters list only; the other reads it gates (§4 there) follow in their own PR.

**Volumes and performance**

| Table | Typical now | Largest now | Largest in 5 years |
| --- | --- | --- | --- |
| matter | 20 thousand | 600 thousand | 2 million |
| billing_coverage | 4 per Matter (one per kind) plus moves: 80 thousand | 2.5 million | 9 million |
| billing_arrangement | about one per Matter | 600 thousand | 2 million |

- **List page (25 to 100 rows):** after the Matters page is read, one call `IBillingCoverage.ArrangementsForAsync` for the page's Matters × 4 kinds × today: one query on `billing_coverage` by `matter_id IN (…)` (unique index `matter_id, item_kind, from_month`) and one on `billing_arrangement` by primary key. Two indexed queries per page, never one per row; under 20 ms at the largest volume.
- **Filter:** `IBillingCoverage.MattersCoveredByAsync` reads the Matters the chosen arrangements cover this month (index on `billing_coverage.arrangement_id`, the foreign key), then the Matters query adds `id IN (…)` in OR-ed lists of 500 (Oracle's 1,000 limit, ADR-0026). An arrangement covers one Matter typically and a few thousand at most (a Client-wide retainer); the ids are held once per request (16 bytes each: under 100 KB for 5,000). An arrangement covering more than 20,000 Matters is refused with `billing-arrangement-filter-too-broad` rather than sent as a huge statement (assumption to confirm with the Readiness Scan of the pilot: the largest legacy Client has fewer).
- **Export:** the rows stream as before (ADR-0048); every 500 rows the export asks `ArrangementsForAsync` for those Matters (one query per batch on the same indexes), so memory stays one batch whatever the export's size. The coverage is read outside the Matters snapshot (another module's context): a move saved during a long export can show in later batches only (acceptable: coverage changes are rare and audited).
- **Browser:** unchanged: one page of rows; the picker searches 10 arrangements per keystroke (debounced, rate limited as every lookup).
- **Tests:** integration tests on PostgreSQL and Oracle (CI) for the column, the filter (in, notIn, without the Permission) and the export columns; a unit test that a page makes one coverage call; e2e for the column and filter with the seeded arrangements.

## 8. Pre-load

| Source | Becomes | Notes |
|---|---|---|
| SISJURI v11 `RCR.PASTA` grouped by `decode(pastamaefilho,-1,decode(contrato,-1,pasta,contrato),pastamaefilho)` | One arrangement per group, legacy key `ssjr.pasta:<cod_cliente>/<key>`; fees and success-fees coverage of every member | Settings, Fee Type (`ID_TIPOHONORARIO`, method from the `tpcob*` flags) and fixed-fee terms from the mother Caso. Each Caso's `DESCPADRAO` → its Matter discount |
| `PASTABELADO` / `PASTADESPESA` | Services / expenses coverage by the arrangement of that group; else by the fees arrangement | Not covered when `COBRARTABELADO = 2` / `DESPESAS = 3` |
| `PASTAMAEFILHO` | Legal Parent Matter (unchanged) **and** presentation "as one Matter" under the mother | Editable separately afterwards |
| `SSJR.CAD_MULTIPAYER_PASTA` of the mother, else `PASTA.COD_ENDERECO` at 100% | Payors | Data Issue `arrangement-member-differs` when a member's payors, currency or languages differ from the mother's |
| `RCR.COPIAFATURA` | Non-primary Invoice Contacts | Addressee per ADR-0035 §8 |
| `SSJR.FAT_CONDVENCIMENTOS` | Instalments | Billed ones keep their invoice link |
| LegalDesk 12 `CAD_REGRA_FATURAMENTO` + `_CASO`, `_PAGADOR`, `_PARCELA`, `_FIXO`, `_TIPOATIVIDADE`, `_TIPODESPESA` | One arrangement each, legacy key `ldesk.cad_regra_faturamento:<ID>` | Coverage from the Matter's opening month: fees and success fees; services if `COBRAR_TABELADO = 'S'`; expenses if `COBRAR_DESPESA = 'S'`. Payor `ID_CONTATO` / `EMAIL_ENVIO` → primary Invoice Contact. `_CASO.PERC_DESC_PADRAO` → Matter discount |
| LegalDesk 12 rule payor columns (`DESCONTO_PADRAO`, `ID_GROSSUP`, `PERCENTUAL_GROSS_UP`, `ID_MOEDA`, `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`, `ID_TIPORELATORIO`, `ID_FORMA_PAGAMENTO`, `ID_ESCRITORIO`, `ID_CONTACORRENTE`, `ID_PROFISSIONAL_COBRANCA`, `ISS`, `ID_TIPO_FECHAMENTO`, `ID_SERVICO`, `REQUER_APROVACAO_PARCELAS`, `MINUTA_OBRIGATORIA`, `PO_NUMBER`) | Per-Payor overrides | Stored only when set and different from the rule's value; an empty column was LegalDesk 12's "inherit from the Client", and the arrangement already holds the Client's value. *Built (2026-12-01), revised:* `DESCONTO_PADRAO`, `ID_MOEDA`, `ID_IDIOMARELATORIO` and `ID_IDIOMACARTA` are **not migrated as overrides**: they are suggestions LegalDesk 12 never applied. Its screen fills them from the Client (`InheritConfig`, `LD/ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeRegraFaturamentoPagadorView.cs:49-55`; column comment "Desconto padrao do pagador (%) - sugerido do cliente", BO:5595), and no LegalDesk 12 computation or issuing code reads them: the rule Payor is read only by the rules that validate its registration (`LD/Rule/Faturamento/PercentualSomaPagador.cs`, `LD/Rule/BackOffice/ValidaCadastroDefinitivoRegraFaturamento.cs`), the payor language properties are read nowhere outside the Client and Caso, the BackOffice engine has no discount policy (`BKO/07-o-que-nao-esta-pronto.md:29`) and its emission screen never emitted (same file, recipe 01), and SISJURI, which issued the invoices, has no per-Payor discount, currency or language on `CAD_MULTIPAYER_PASTA` (address, share, office and tax fields only, `docs/legacy/billing-arrangements-research.md` §4.3). Migrating them as active overrides would change what each Payor is billed. They stay in the Legacy Archive, and each one that would have mattered raises an informational Data Issue on the rule's Matters, naming the Payor and value: `payor-suggested-discount-not-applied` (a discount other than 0) and `payor-suggested-terms-not-applied` (a currency other than the arrangement's, or a language other than Portuguese). The firm opts in by setting the override on the arrangement; saving it settles the Issue |
| SISJURI `CAD_MULTIPAYER_PASTA.orgncodig` | Payor billing office override | When it differs from the mother's `ORGNCODIG` |
| Same kind of a Matter covered by two LegalDesk 12 rules | The kind goes to the rule whose Pre-bill last billed that Matter's items of that kind, else the most recently created rule | Data Issue `coverage-conflict` naming both rules. **Not a Problem: it doesn't block the Cutover** |
| Matter in no rule (LegalDesk 12 BackOffice) | Own arrangement covering all kinds | Data Issue `arrangement-created` |
| SISJURI Misto with `TIPOCOBEXCE = 'V'` and excess periodicity (`PERCOBEXCEDENTE`) longer than the fixed periodicity (`PERCOBFIXO`) | Value allowance = the mother Caso's `VALORBASE` (one fixed instalment), as SISJURI computes it | Data Issue `misto-allowance-one-instalment` with the legacy values (`VALORBASE`, both periodicities) and the period's fixed fees as the suggested allowance; resolved when the firm saves the arrangement, keeping or changing the allowance. Not a Problem. The Readiness Scan counts them |
| Today's migrated Matter Payors | Payors of the Matter's fees arrangement (the data migration gives it the Matter's id and legacy key) | Every row as it is (migration never merges, decided 2026-11-30); a Person twice on one Matter keeps both rows with Data Issue `payor-duplicate` naming the Matter and both rows. A Pre-load run after the migration finds the arrangement by legacy key, else by the Matter's own arrangement, and replaces its Payors only while no User changed them |
| `CAD_CONTRATO`, `CAD_CASO_CONTRATO` | Not mapped (copies of SISJURI) | Archived; Parity Run compares group membership |
| `CAD_CASOJUNCAOALOCACAO*` | Not here | Management reporting |

All listed tables are archived in full (ADR-0029). The Migration Report counts arrangements by source, coverage rows by kind and conflicts (counts only).

**SISJURI side as built (2026-12-01).** Part of step `billing.arrangements` (`BillingArrangementsPreload.Sisjuri.cs`), run when `RCR.PASTA` is readable, after the LegalDesk 12 rules. Each Caso finds its Matter through the LegalDesk 12 Matter its sync filed under the same Client code and Caso code (leading zeros ignored); a code matching two Matters, or none, is counted and left alone. *Decided by the product owner 2026-12-01 (option 1B):* LegalDesk 12's BackOffice rules bill only where LegalDesk 12 was the back-office, preference `LD_BACKOFFICE = L` (`SIS_PREFERENCIA`; its menus and the rules screen exist only then, `WebUtil/Context/MenuUtil.cs:911, 1136, 1181-1190`): there a Matter an active rule bills stays with that rule and SISJURI's groups take the rest. With `S` (SISJURI) or `P` (Protheus), or no preference, the rules never billed: none becomes an arrangement or takes coverage (their tables stay in the Legacy Archive, like their instalments), SISJURI's groups bill every Matter, and each Matter an active rule includes gets the Data Issue `legacy-rule-not-applied` naming the rules (newest first). The Readiness Scan counts the `CAD_REGRA_FATURAMENTO` rows per `LD_BACKOFFICE` value of their licence (`rules:LD_BACKOFFICE=<value>`, value and count only). A group of two or more Matters becomes the arrangement `ssjr.pasta:<COD_CLIENTE>/<key>` with the mother's name (`TITULO`), Fee Type (`TPCOBNCOBRAR` → no charge; hours and fixed → Valor mínimo when `TIPOCOBEXCE` is set and `EXCEDENTEFIXO = 'S'`, else Misto; fixed only → fixed; hours → hourly, with an overall cap when `VALORLIMITEHORA` is set) and currency (`MOEDA` when it is an ISO code), presented as one Matter under the mother for a `PASTAMAEFILHO` group; the members' own arrangements, left with no coverage, are deactivated ("Caso faturado pelo agrupamento do SISJURI") and reactivated if a later run finds the Caso alone again, and a group arrangement SISJURI undid is deactivated the same way. A Caso alone keeps its Matter's own arrangement, which takes the same settings. SISJURI billed each Caso of a `PASTAMAEFILHO` group with its own Payors, and only a `CONTRATO` group with the mother's (`BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql:22264-22270`); an Intentional Divergence, *decided by the product owner 2026-12-01:* a child of a `PASTAMAEFILHO` group **always rides the mother's arrangement** (a child never has its own); one whose Payors (Persons and shares) differ from the mother's gets the informational Data Issue `group-member-own-payors` listing its legacy Payors (address codes and shares, no names), counted in the Migration Report so the firm reviews them before the Cutover. A group whose mother has no Matter here (none, two, or billed by a LegalDesk 12 rule) still takes the mother's settings, with `group-mother-not-migrated` on each member. `PASTAMAEFILHO_AGRUPADOR` (a sub-grouper SISJURI uses to gather expenses, `reforma.sql:185`) is archived only. Payors: the mother's `CAD_MULTIPAYER_PASTA` rows, else `COD_ENDERECO` at 100%, each address found as the LegalDesk 12 Payor its sync coded `<client>/<address>`; shares in cents as for the rules (`payor-shares-not-100`, `payor-not-migrated`); the same Person twice is never merged (*decided 2026-12-01*): the arrangement's Payors are left as they were (the Matter's own keeps Legal's Payor, a new group its mother's), with Data Issue `payor-repeated`; so are they when no legacy Payor was brought over. A Payor that stays keeps its address, PO number and overrides; Payors a User changed are never touched. `RCR.COPIAFATURA` of the mother: each address's addressee (the sync's stand-in contact Person `<client>/<address>C` when migrated, else the Payor of that address) becomes a non-primary Invoice Contact of the first Payor (largest share), at its main address; an address not brought over is `invoice-copy-not-migrated`. A member whose `MOEDA`, `IDIOMA` or `IDIOMA_CARTA_COB` (and, in a contract group, Payors) differ gets `arrangement-member-differs` with its own values; `IDIOMA`, `IDIOMA_CARTA_COB` and `VALORLIMITEHORA` (which only picks the Fee Type) are archived only. The Readiness Scan reports `payor-shares-not-100` and `payor-repeated` from the legacy rows (Persons by their LegalDesk 12 Payor row). A re-run writes an arrangement, its status or its coverage only when something changed. *For the Parity Run:* SISJURI's `DESCPADRAO` applies to the Caso's fees including flat-fee services (OBJ:12913-12917); `PrebillMath` applies the Matter discount to time and instalments only, so a Caso with a discount and flat-fee services will differ until the Pre-bill computation includes them. Coverage: fees and success fees to the group's arrangement; services and expenses to the arrangement of the Caso `PASTABELADO` / `PASTADESPESA` names (−1, or a Caso not found: the fees one), and removed when `COBRARTABELADO = 2` / `DESPESAS = 3` (added back from the fees row's first month if the legacy bills them again). `DESCPADRAO` is the Matter discount of each Caso's fees row; outside −99.99 to 100 it is left out with `matter-discount-invalid`. Data Issues on each member Matter (the group's on every member), synced per page of Clients (`RCR.PASTA` read by short queries per page, never one long cursor); the rules' sync no longer touches the Payor codes of the Matters this part took. Migration Report entity `billing-group` (Casos read, groups, Casos alone, coverage moved and removed, Casos without a Matter, ambiguous or in rules). Payor addresses stay blank (the Person's main address) as for the rules. *Follow-up (open):* on every re-run Legal's step puts a Matter's single legacy Payor back on its own arrangement and this step sets the SISJURI multipayer Payors again, so a lone Caso with several Payors is written twice per re-run; Legal should leave Payors that Billing's Pre-load set. **Not yet:** the fixed-fee terms from the mother and SISJURI's instalments (`FAT_CONDVENCIMENTOS`), the `misto-allowance-one-instalment` check, per-Payor billing office (`ORGNCODIG`), languages (SISJURI's codes aren't mapped to `pt-BR`/`en`/`es` yet), `CAD_PAGADORES_RATEIO_CASO`.

## 9. Acceptance Examples

Synthetic Tenant. Client **Empresa Fictícia Ltda** (CNPJ fictitious), Person **Contábil Exemplo** (accounting firm), Person **Maria Exemplo** (no CPF, e-mail `maria@contabil.example`). Fee Types **HORA** (hourly) and **MISTO** (mixed). Month 2026-11 unless said.

1. **Own arrangement by default.** Creating Matter 0001 "Consultoria Fictícia" (opened 2026-11-03) creates "0001 – Consultoria Fictícia" covering fees, services, expenses and success fees of 0001 from 2026-11, payor Empresa Fictícia 100% at its main address with itself as primary billing contact.
2. **Fees and expenses apart.** Arrangement "Despesas trimestrais" covers the expenses of 0001 and 0002 from 2027-01; their own arrangements end their expenses coverage at 2026-12. An expense of 0001 dated 2026-12-20 goes to 0001's own arrangement; one dated 2027-01-05 goes to "Despesas trimestrais"; a Time Entry of 0001 on 2027-01-05 goes to 0001's own arrangement.
3. **Overlap refused.** Covering 0001's expenses from 2026-12 in "Despesas trimestrais" while 0001's own arrangement covers them until open-ended returns 422 `coverage-overlap` naming "0001 – Consultoria Fictícia" and 2026-12.
4. **Not covered.** With 0003's expenses covered by nothing, an expense of 0003 is saved, shown on 0003's Billing card as "not covered" and never put on a Pre-bill.
5. **Other Client refused.** Covering a Matter of another Client returns 422 `arrangement-client-mismatch`.
6. **Shares.** Payors 60/40 are accepted; 60/30 returns 422 `payor-shares-not-100`; the same Person twice returns 422 `payor-duplicate`.
7. **Per-Payor override.** Arrangement in BRL, no gross-up, account Itaú; Payors Empresa Fictícia 60% and "Fictícia Holding Inc." 40% with overrides currency USD, gross-up on, account "Conta USD". The holding's row shows USD, gross-up and "Conta USD" marked "deste pagador" and the language "Português (da regra)". Its Invoice for 40% is in USD with gross-up into "Conta USD"; Empresa Fictícia's Invoice for 60% is in BRL into Itaú. Clearing the holding's currency override makes it "BRL (da regra)".
8. **Invoice Contact and delivery address.** Payor Empresa Fictícia 100%, primary billing contact Maria at `maria@contabil.example` with no delivery address: the invoice and the NFS-e are addressed to Empresa Fictícia's billing address and e-mailed to Maria.
9. **Incomplete.** An arrangement with Fee Type MISTO and no fixed fee terms saves; it is listed under *Incomplete* with "Fixed fee: base value, currency, periodicity missing"; Pre-bill emission skips it with that reason.
10. **Change with an open Pre-bill.** Pre-bill P1 of "Mensal Empresa Fictícia" is open with a 10% standard discount. Changing the discount to 15% succeeds; P1 still shows 10%; the next Pre-bill uses 15%; the arrangement shows "1 open Pre-bill uses the previous values".
11. **SISJURI discounts.** Matters A (fees 10.000,00, Matter discount 10%) and B (fees 5.000,00, standard discount 5%) on one Pre-bill: lines "Desconto – A" 1.000,00 and "Desconto – B" 250,00. The reviewer types an invoice discount of 1.000,00, mode "replace": the percentage lines disappear; A gets 666,67, B 333,33 (remainder to A, the larger base); one line "Desconto concedido" 1.000,00 is printed.
12. **More flexibility.** A fixed-amount discount "Desconto fidelidade" R$ 300,00 on expenses, valid 2026-11 to 2027-10, prints as its own line under expenses; it doesn't change the fees discount.
13. **Presentation.** Arrangement "Consultoria Geral" covers the fees of Matters "Consultoria Tributária" and "Consultoria Trabalhista", presented as one under the title "Consultoria Geral". The invoice shows one heading "Consultoria Geral" with all Time Entries under it; the Pre-bill review still shows each entry's Matter; neither Matter's Parent Matter changes.
14. **Copied, not inherited.** Changing the Client's default currency to USD leaves existing arrangements in BRL; a new arrangement starts in USD.
15. **Merge.** Persons A (payor 30%) and B (payor 70%) of one arrangement merged into A leave one Payor A at 100% at A's address.
16. **Pre-load, SISJURI group.** Casos 10, 11, 12 of client 500 with `pastamaefilho` 10 become one arrangement, legacy key `ssjr.pasta:500/10`, with the settings and payors of Caso 10, presented as one under Caso 10; Matters 11 and 12 keep Parent Matter 10. Caso 12 with currency USD while 10 is BRL gets Data Issue `arrangement-member-differs` with `USD`. Caso 11 with `PASTADESPESA` 20 has its expenses covered by Caso 20's arrangement.
17. **Pre-load, LegalDesk 12 rules sharing a Matter.** Matter M in rule R1 (fees, expenses) and R2 (expenses), R2's last Pre-bill billed M's expenses: R1 covers M's fees and success fees, R2 covers M's expenses, Data Issue `coverage-conflict` names R1 and R2, and the Cutover is not blocked.

Examples 18-20 (Billing Issues) are in §13. Examples 21-22 record the decisions of the evening of 2026-11-29:

21. **Late Time Entry on Valor mínimo.** Arrangement with Fee Type Valor mínimo, minimum 10.000,00 a month. January 2027 was invoiced at 10.000,00 (hours 8.000,00). In March a Time Entry dated 2027-01-20 worth 3.000,00 is recorded. The March Pre-bill has a line "Ajuste do valor mínimo – 01/2027" of **1.000,00** listing that entry; January's invoice is unchanged.
22. **Pre-load, Misto with a value allowance and a quarterly excess.** SISJURI Caso with fixed 10.000,00 monthly, `TIPOCOBEXCE = 'V'`, `VALORBASE` 10.000,00, excess every 3 months. The arrangement's allowance is 10.000,00 per quarter and Data Issue `misto-allowance-one-instalment` suggests 30.000,00. A monthly Misto (both periodicities 1) gets no Data Issue.

## 10. Domain Expert questions (researched first)

1. *(Withdrawn 2026-11-29.)* How a shared fixed fee is split among Matters for reports is not a billing question: the product owner assigned it to **Analytics**, built later on SISJURI's "Alocação de Receita, Custos e Despesas" (summarised in `docs/legacy/analytics-allocation-summary.md`). The invoice is unchanged by it; SISJURI's `PESO_CONTRATO` only prints a contract's fixed fee per Caso (research §4.7) and is not migrated as a billing field.
2. **Range fee types.** *Checked:* LegalDesk 12's range types 018-020 and 032-036 were not imported from Protheus (BO4:1742-1744). SISJURI's own bands are computed by `fnCalculaTabelaHora` (static or progressive, by hours or by value; fixed amount, % of the value, or another rate table × %), now fully described in `billing-open-points-research.md` §e, including the printed standalone copy, which only the LegalDesk 12 sync uses and which is wrong. The band by quantity of Matters (type 018) is computed by `SSJR.CAD_FN_RECALC_QTD_CASOS`, still to print. *Question (narrowed 2026-11-30):* which Protheus types 019, 020 and 032-036 a Tenant actually uses; SISJURI's band arithmetic itself needs no Domain Expert. Each gets its own Spec before it bills.

Answered by the product owner on 2026-11-29: a Billing Issue blocks the whole arrangement's Pre-bill (§13); a new Misto's value allowance defaults to the fixed fees of the excess period, editable, and an hours allowance is per excess period (§4.3); migrated Misto contracts with a value allowance and a longer excess frequency keep SISJURI's one-instalment allowance with Data Issue `misto-allowance-one-instalment` (former question 3, §4.3, §8); a late Time Entry in a billed Valor mínimo period bills only the difference, an Intentional Divergence (former question 4, §4.2); discounts never exceed the amount they apply to, and blocking conditions become Billing Issues (§13); Valor mínimo is the greater of the hours' value and the minimum (§4.2); Misto is a periodic fixed fee plus the excess billed at its own frequency, computed over the whole excess period as SISJURI does (§4.3); splitting a shared fixed fee among Matters for reports belongs to Analytics (§10, question 1); a Matter can be in several arrangements (routing by coverage); open Pre-bills keep their snapshot; SISJURI's discounts and more, all visible; mother/child as both legal parent and presentation; invoice and NFS-e to the Payor's billing address; every LegalDesk 12 BackOffice per-Payor override, falling back to the arrangement; SISJURI's expense and flat-fee groupings become coverage; `AGRUPAR` is a Pre-bill option.

## 11. Implementation plan (PR-sized)

1. **This PR** (`internal`): research, ADR-0045, this Spec, glossary and terminology; amendment notes in ADR-0024 and ADR-0035.
2. **Billing module skeleton and Fee Types** (`feature`): module, `ModuleRegistration` after Legal and Time & Expense, `fee_type` with both migrations, Tenant Admin list, Feature Guide.
3. **Arrangement core and coverage** (`feature`, `breaking`: Payors leave the Matter API; built here with the Coverage Check, the not-covered warning on Time Entries and the never-uncovered rule of §2 rule 15): header, coverage with overlap validation and the lock, routing service `IBillingCoverage.ArrangementFor(matter, kind, month)` in `Billing.Contracts`, Payors; API; list and form; Client tab and Matter Billing card; history; ready-to-bill; merge handler. Data migration: one arrangement per existing Matter covering all kinds, with its Payors; remove `MatterPayor` from Legal (PostgreSQL and Oracle migrations); Matter creation creates or joins arrangements. Examples 1-6, 14, 15.
4. **Invoice Contacts and per-Payor overrides** (`feature`; built 2026-12-01, §1.2): ADR-0035 slice 6 retargeted (`billing_arrangement_payor_contact`), delivery address defaulting to the billing address; the override columns with effective-value display; examples 7 and 8.
5. **Discounts and presentation** (`feature`; built 2026-12-01, §3): discount list, Matter discount, the computation of §3 as a pure, tested function shared with the Pre-bill (decimal only, one rounding rule); presentation settings. Examples 11-13 at function level.
6. **Fixed fee terms, instalments and caps** (`feature`; terms and instalments built 2026-12-01, §4.1; caps wait for milestone 3): storage, generation, locks; amounts wait for the method Specs. Example 9.
7. **Pre-load** (`feature`): SISJURI groups and groupings, LegalDesk 12 rules with coverage conflicts, Matter Payors, Data Issues, Readiness Scan counts; examples 16-17.
8. **E-billing override** (`feature`): after PR #48 lands, the arrangement level of §6.
9. **Pre-bill emission per arrangement** (Billing slice, separate Spec: `docs/specs/prebill-emission.md`, ADR-0055, which also plans steps 4-7 for milestone 2): routing, snapshot (example 10), discount lines, and **Billing Issues** (§13, examples 18-20).

## 12. Conflicts with what exists and with open designs

| Where | Today | Conflict | Change |
|---|---|---|---|
| ADR-0024, glossary **Payor** | Payors on the Matter; new Matter starts with the Client at 100% | One Invoice is split among one group's payors (research §4.3, §2.3) | Payors on the Billing Arrangement; the default moves with them |
| ADR-0024 "Next slices" | Billing settings "per Client and Matter" | They are per group in LegalDesk 12 BackOffice | Per arrangement; Client keeps defaults |
| `src/Modules/Legal/Domain/Matter.cs` | `MatterPayor`, `MatterData.Payors`, `MovePayors` | Lives on the wrong entity | Moves to Billing in plan step 3 |
| ADR-0035 §7, glossary **Invoice Contact**, `person-contacts-and-names.md` | Invoice Contacts per Matter Payor; `matter_payor_contact`; "Copiar pagadores de outro caso"; blank delivery address = not mailed | Same reason; the product owner says invoice and NFS-e go to the Payor's contact address | On the arrangement's Payors; blank delivery address = the Payor's billing address. **Slice 6 must not be built on `MatterPayor`** |
| ADR-0035 §8 migration | Contacts from `CAD_CLIENTEPAGADOR.ID_PESSOAEND_CONTATO` | Misses LegalDesk 12 BackOffice `ID_CONTATO`/`EMAIL_ENVIO` and SISJURI `RCR.COPIAFATURA` | Added in §8 |
| PR #48, ADR-0037 §2 | E-billing Profile per Client, overridable per Matter for every field; PO number on the Matter override; "Profile per Billing Agreement: deferred" | Two Matters on one Invoice could resolve to different formats or vendors; LEDES PO is per invoice, and LegalDesk 12 keeps it per rule payor (BO:5638) | Chain Matter → arrangement billing the item → Client; invoice-level fields only on the arrangement; Matter keeps client matter ID; PO on the Payor; code check uses the arrangement covering the Matter's fees for the entry's month. Rename "Billing Agreement" to **Billing Arrangement** |
| PR #49, ADR-0039 | Rate Rules scoped Rate Table → Client → parent Matter → Matter; glossary avoids "billing arrangement" for Matter Rate Terms | Rates stay per Matter (no scope conflict). Wording: Matter's hourly *rate cap* vs arrangement *caps*; "discount (a discount applies to an Invoice)" | Keep; name the caps distinctly; discounts are arrangement and Pre-bill lines (§3), never Rate Rules. Parent-Matter inheritance follows the legal Parent Matter, not the presentation |
| Glossary **Pre-bill** | "of one or more Matters" | Emitted per arrangement | Updated |
| `client-matter-mapping.md` | `CONTRATO` flags "model Contract explicitly"; `ValidaCasoEmJuncao` under "Billing module" | Junção is management allocation | Updated |
| `docs/terminology.md` | "Umbrella matter / O caso é um contrato?" | The flag becomes coverage and presentation | Note added |

## 12a. Volumes and performance

- **Data migration** (`PayorsToArrangements`): one pass per table, INSERT … SELECT with the search key computed in the same statement; the cross-module foreign keys are added after the rows, on PostgreSQL `NOT VALID` then `VALIDATE` (a share-update lock, writes continue), on Oracle `ENABLE NOVALIDATE` then `VALIDATE`. Every insert is guarded (`NOT EXISTS`) and the Oracle DDL ignores "already exists", so a run that failed part-way (Oracle commits DDL) runs again. A Tenant with millions of Matters should run it in a maintenance window: it writes about six rows per Matter (arrangement, four coverage rows, Payors, history); expect minutes per million Matters and plan the window from the Readiness Scan's Matter count.
- **List:** each arrangement stores its status (Ready, Incomplete, Inactive) for a month, recomputed in SQL after every save and, set-based, the first time the list is read in a new month; the status tabs are one grouped count over an indexed column.
- **Routing:** `IBillingCoverage.ArrangementsForAsync` answers many items in one query per 500 Matters (Pre-bills, reports, the Coverage Check).
- **Pre-load:** batches of 500 Matters; codes reserved per batch, names checked in one query per batch.
- **Pre-load, SISJURI groups (§8).** Rows per Tenant: `RCR.PASTA` up to about 200,000 Casos in a large firm today, 300,000 in five years; `SSJR.CAD_MULTIPAYER_PASTA` and `RCR.COPIAFATURA` a few rows per Caso that has them, at most a few hundred thousand. Groups never cross Clients, so `RCR.PASTA` is read as one stream ordered by `(COD_CLIENTE, PASTA)`, with the 20-odd columns the step maps, and cut into pages of whole Clients of at least 500 Casos (one grouped count by Client, then one short query per page, so no cursor stays open for the whole run, ORA-01555). Per page, one query each: the LegalDesk 12 Matters of those Clients, the Payors of the mothers, the invoice copies, the Payor rows (`CAD_CLIENTEPAGADOR`) and the stand-in contact Persons by code (≤ 1,000 values per `IN`); on the platform, the Matters, Clients and Persons by legacy key, the batch's coverage rows, and the existing group arrangements. Writes: one save per batch (new and changed arrangements, Payors, contacts, history), then one statement per target arrangement and Item Kind for the coverage that moves, one per Item Kind for coverage removed (`COBRARTABELADO = 2`, `DESPESAS = 3`) and one per distinct Matter discount for the fees rows. A Caso alone in its group uses the Matter's own arrangement and moves nothing, so the statements grow with grouped Casos, not with Casos; a re-run that finds nothing changed writes nothing (no update, history or status refresh). Memory: one batch of Casos (about 1 KB each) and its lookups; the largest Client sets the largest batch (a Client with 20,000 Casos is about 20 MB). Data Issues are synced per batch over the batch's Matters. No new table or index: arrangements are matched by the existing unique legacy key, coverage by its `(matter_id, item_kind)` index. Tested by the Oracle Pre-load test on the synthetic RCR tables (`02-rcr-arrangements-synthetic.sql`), with a batch size of 1 Client to cross batches, and a re-run that must create nothing.

## 13. Billing Issues (ADR-0045 §11)

**In plain words:** when the platform can't produce a correct Pre-bill for an arrangement, it doesn't produce a wrong one and it doesn't stop the whole batch. It skips that arrangement, writes down why in the **Billing Issues** list, with a link to the record to fix, and goes on with the others. The billing operator fixes the cause and clicks "Reprocessar".

| Field | pt-BR | en | es | Notes |
|---|---|---|---|---|
| type | Tipo | Type | Tipo | Code from the table below |
| arrangement, client | Regra, cliente | Arrangement, client | Acuerdo, cliente | |
| batch | Lote | Batch | Lote | The **Pre-bill Batch** that raised or last met it, with its parameters (period, Item Kinds, filters), stored for re-processing (ADR-0047) |
| cause | Causa | Cause | Causa | Generated text naming the root cause and each record to fix, with counts (never personal data beyond names already on the record) |
| fixLinks | Onde corrigir | Where to fix | Dónde corregir | Links to the records |
| state | Situação | Status | Estado | Open / Resolved / Dismissed |
| attempts, openedBy/At, resolvedBy/At, dismissReason | | | | History |

| Code | Raised when | Where to fix |
|---|---|---|
| `missing-rate` | A Time Entry's Category (from the Professional Period of its month) has no rate in the Matter's Rate Table for that month | Rate Table, month and Category |
| `missing-professional-period` | The Professional has no Professional Period for the month | Professional |
| `missing-rate-table` | The Matter has no Matter Rate Terms for the month | Matter's Rate Terms |
| `rate-table-currency` | The Matter's hours use Rate Tables in more than one currency (SISJURI OBJ:8255) | Matter's Rate Terms |
| `missing-exchange-rate` | No Exchange Rate for a conversion the Pre-bill needs (*decided 2026-11-30, decision 37*: it blocks the arrangement's Pre-bill and Invoice; never 0, 1 or a silent last known rate; rates are stored as `numeric(18,10)`; the rate rule is in `billing-open-points-research.md` §b) | Exchange Rates |
| `discounts-exceed-amount` | The arrangement's discounts exceed the amount they apply to (§3 step 8) | Arrangement, Discounts tab |
| `not-covered` | A Matter has unbilled items of a kind in a month that no coverage includes (Coverage Check, on recording, and in Pre-bill batches); one per Matter, kind and month, resolved by itself once covered or billed | The Matter's Billing card, "Change arrangement…" |
| `arrangement-not-ready` | The arrangement is not ready to bill (§2 rule 7) | Arrangement, with the missing fields |
| `fixed-fee-incomplete` | A fixed-fee instalment is due but the terms it needs are missing | Arrangement, Fixed fee tab |
| `missing-correction-index` | A fixed amount must be corrected (index or conversion table, at its correction periodicity) and the index has no value for a month it needs (ADR-0047 §13c) | The index's values |
| `valuation-pending` | A change of rates or of the inputs of a time entry's value was still being applied to the Matter's entries by another worker when the Pre-bill was built, past the wait (ADR-0041 §6); the Pre-bill is not built from those values | Generate the Pre-bill again |

More codes are added by each method's Spec; every code has a message in pt-BR, en and es and a fix link.

- **Unit:** the arrangement (confirmed by the product owner 2026-11-29). Its whole Pre-bill is not generated, not just the affected Matter's part; every other arrangement of the run proceeds. A run with Issues ends as "concluded with Billing Issues", listing generated Pre-bills and Issues.
- **One Issue per cause.** An arrangement with three Categories missing in a Rate Table gets one `missing-rate` Issue listing the three; another cause gets another Issue. A later run that meets the same open Issue increases its attempts instead of creating a new one (LegalDesk 12 BO:10658).
- **Lifecycle.** *Open* → **Resolved** automatically when a re-process generates the arrangement's Pre-bill, or finds nothing left to bill (LegalDesk 12 `SEM_ITENS`); → **Dismissed** by a User with a reason, for example "Cliente pediu para não faturar este mês". A dismissed Issue reopens if a later run meets the same cause.
- **Re-process** from the list, for one or several Issues: re-runs generation of those arrangements with the stored parameters, as a successor Pre-bill Batch (ADR-0047 §12). Issues whose cause is still there stay Open with the attempt counted; the screen says so per Issue.
- **Who sees it:** Users whose Active Profile has the Permission **Billing Issues: view** (pt-BR *Pendências de faturamento: consultar*); **re-process** needs the Pre-bill generation Permission (`prebill-batches.run`, ADR-0047 §14); **dismiss** needs **Billing Issues: dismiss**. The default filter is "opened by me"; the arrangement's billing attorney sees them on the arrangement and the Home Dashboard counts open ones.
- **Not Data Issues.** A Data Issue (ADR-0028) flags a migrated record with imperfect legacy data, never blocks, and is resolved by fixing or accepting the record. A Billing Issue is raised by Pre-bill generation, blocks one arrangement's Pre-bill, and is resolved by re-processing. A Billing Issue can point at a record that also has a Data Issue, and links to it.
- **Technical failures** (timeout, lost connection) are not Billing Issues: the arrangement's unit is retried, then reported as failed, and "Reprocessar falhas" re-runs only the failed arrangements (ADR-0047 §5, §12; `docs/specs/prebill-batches.md`).
- API: `GET /api/billing-issues?state=&arrangement=`, `POST /api/billing-issues/reprocess` (ids), `POST /api/billing-issues/{id}/dismiss` (reason). Web: `features/billing-issues` with its Feature Guide; list per `docs/ux/reference-patterns.md` (status tabs Open / Resolved / Dismissed with counts, row actions "Corrigir", "Reprocessar", "Descartar").

### 13a. The Billing Issues list before Pre-bill emission (built 2026-11-30)

Pre-bill emission doesn't exist yet, so today only the Coverage Check raises Billing Issues: `not-covered` and `arrangement-repaired` (a Matter left without any arrangement got its own one; the billing team should review it). The list is built for every code of the table above: each code has its text in pt-BR, en and es, its "Onde corrigir" text, and a link where the target screen exists (the Matter's Billing card, the arrangement); the other codes say where to fix in words until their screens exist.

- **Screen:** Faturamento › Pendências de faturamento (`/billing-issues`). Status tabs *Abertas / Resolvidas / Descartadas / Todas* with counts; type chips with counts (one per code, acting as filters); filters Client, Matter, arrangement, Item Kind, month, raised date, raised by, batch (from a batch's link; no picker until batches exist); row "Ações": *Corrigir* (the fix link), *Verificar de novo* (re-runs the Coverage Check for the row's Matter at once: the `not-covered` equivalent of "Reprocessar", which comes with emission; it changes states, so it needs `billing-issues.dismiss`), *Descartar* (reason required), *Reabrir*, *Histórico*. Export through Exports (ADR-0048). The Matter's Billing card links its "not covered" notice to the list filtered by that Matter.
- **Not filtered by Responsible Partner or billing attorney yet.** The Responsible Partner is on the Matter (ADR-0051) and the billing attorney on the arrangement doesn't exist yet; filtering would need Legal to hand over every Matter id of a partner per request. It comes with a read model or the arrangement's billing attorney.
- **Default filter:** all issues, not "opened by me": today the Coverage Check (a system user) or whoever recorded the time raises them, so "mine" would hide most. "Raised by" is a filter; the default becomes "opened by me" with emission, where the operator starts the batch.
- **Lifecycle of `not-covered` (owner to confirm):** the Coverage Check runs every night and whenever time is recorded, so "a dismissed Issue reopens if a later run meets the same cause" would undo a dismissal within hours. A dismissal covers the items as they were: the issue keeps the moment its newest item was recorded or last changed (`items_changed_at`, from `IUnbilledWork`), the dismissal stores it (`dismissed_through`), and the issue **reopens when any item was recorded or changed after it**, however many items there are now (never lose billing). When the gap closes (covered or billed), a dismissed issue becomes **Resolved**, keeping its dismiss reason in the history. Resolved ones reopen as before when the gap comes back. The check resolves with one conditional update (`WHERE state IN (Open, Dismissed)`), so a User's change saved meanwhile is never overwritten by a stale read. `arrangement-repaired` is resolved automatically when a User saves the repaired arrangement (settings or coverage): reviewing it is the fix.
- **History:** every change of state is recorded in `billing_issue_event` (raised, resolved, dismissed with its reason, reopened by a User or by the check), who and when; the row's "Histórico" shows it. The migration gives existing issues their "raised" row. Dismiss and reopen also need the Issue's current state (a stale screen gets 409).
- **Permissions (ADR-0036 §10):** `billing-issues.view` (*Pendências de faturamento: consultar*) for the built-in Faturista, Sócio revisor and Administrador de faturamento; `billing-issues.dismiss` (*descartar e reabrir*) for the Faturista. The Administrator has both. Granted by the Billing migration that adds them, to built-in Profiles only, with a Profiles history row.
- **Home Dashboard:** Dataset `billing-issues` (code, state, Item Kind, raised day `openedOn` by day, week or month, with a period on it; same row scope as the list: every issue, for `billing-issues.view`) and Widget `billing.billing-issues` "Pendências de faturamento" (open ones, a bar per code, each linking to the list filtered by it).

**Volumes and performance**

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `billing_issue` | 0-200 open (a gap is fixed within days) | 5,000 open after a migration with uncovered history | 1,000,000 rows in all (resolved ones kept: up to ~20 per Matter over 5 years for 50,000 Matters; emission adds about one per arrangement per bad month) |
| `billing_issue_event` | 2-3 per issue | | 3,000,000 |

- **List** (`GET /api/billing-issues`): filters on stored columns only: `state`, `code`, `client_id`, `matter_id`, `arrangement_id`, `batch_id`, `item_kind`, `month`, `opened_on`, `opened_by`. `client_id` and `arrangement_id` are copied on the issue when it is raised (and refreshed by every check), so no filter calls another module. Ordered newest first, `(opened_at desc, id desc)`, read in **keyset pages** of 25-100 (`after` = the last row's moment and id; never OFFSET). The keyset predicate carries a range bound (`opened_at <= cursor`) so the index seeks. Indexes, both providers: `(state, opened_at, id)` (a status tab in the default order), `(opened_at, id)` (the All tab), `(matter_id, opened_at, id)` (one Matter's issues, the Billing card's link), `(state, code)` (the type chips), `(client_id, state)`, `(arrangement_id, state)`, `(batch_id)`, `(opened_on)`, and the existing `(state, matter_id)` and unique `(code, matter_id, item_kind, month)`.
- **Counts:** one grouped count by state and one by code over the filtered set (index-only on `(state, code)` with no other filter): under 200 ms at 1,000,000 rows on PostgreSQL; the counts read the same filters as the page and come **with the first page only** (the screen keeps them while paging with `after`).
- **Each page** resolves names in one call per module: Matters and Clients through `IMatterDirectory.GetAsync` (≤ 100 ids), arrangements by id in Billing.
- **Export:** an Exports list source (`billing-issues`), one ordered query read forward-only in pages of 2,000 with names resolved per page (ADR-0048 §5); the worker runs it when it exceeds the inline limit.
- **Memory:** one page on the server; the browser holds one page (≤ 100 rows) and the cursors of the pages before it.
- **Actions:** dismiss, reopen and "Verificar de novo" touch one issue or one Matter (the Matter's Coverage Check: one query per kind of unbilled work, under 1 s); "Verificar de novo" takes at most 100 issues per request.
- **Dashboard:** one grouped count by code (and state) over `(state, …)`; at most ten codes.
- **Tested:** API tests on PostgreSQL and Oracle (CI) for filters, keyset pages without repeats or gaps, counts, dismiss/reopen and the history, the reopen rule above, permissions, export; Dataset scope parity; e2e for the screen.

**Acceptance Examples**

18. **Missing rate in a batch.** A run for 2026-11 covers arrangements X, Y and Z. Professional BF's Category *Associado Sênior* has no rate in Rate Table *Padrão* for 2026-11, and only Y has BF's time. X and Z get Pre-bills; Y gets Billing Issue `missing-rate` "Tabela *Padrão*: sem valor para *Associado Sênior* em 2026-11 (4 lançamentos, 1 profissional)" with a link to the table. After the rate is added, "Reprocessar" generates Y's Pre-bill and the Issue becomes Resolved.
19. **Discounts above the fees.** Arrangement W has fees of R$ 2.000,00 and a fixed-amount discount of R$ 2.500,00. Its Pre-bill is not generated; Issue `discounts-exceed-amount` names "Desconto fidelidade" and an excess of R$ 500,00. A reviewer typing an invoice discount of R$ 3.000,00 on a Pre-bill with fees of R$ 2.000,00 gets 422 `invoice-discount-exceeds-fees`.
20. **Dismiss.** The operator dismisses Y's Issue with reason "Faturar em dezembro"; it leaves the Open tab. The December run meets the same cause and reopens it.
