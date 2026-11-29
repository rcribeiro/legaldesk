# Spec: Billing Arrangements

**Status:** Draft, awaiting the Domain Expert (questions at the end). Model decided in ADR-0045 (Proposed); legacy evidence in `docs/legacy/billing-arrangements-research.md` ("research" below). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Source keys (IA, BO, BO4, S05, OBJ, ATU, RTF) are those of the research document.

**In plain words:** a Billing Arrangement is the deal with a Client about how a group of its Matters is billed. It says what kind of fee it is (hourly, fixed, mixed…), in which currency and language, from which office, who pays and in what share, who receives the invoice, any discount or cap, and the fixed-fee instalments. A Matter is always in exactly one. Most Matters have an arrangement of their own; a firm that bills twelve Matters of one Client on one monthly invoice puts all twelve in one arrangement.

**This Spec covers** the entity, its screens, its rules, the move of Payors and Invoice Contacts from the Matter, and the Pre-load. **It does not cover** how a Pre-bill computes amounts from it (each Fee Type's billing method gets its own Spec, ADR-0014), success fees (on the Matter), or rates (ADR-0039).

## 1. Billing Arrangement

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Código | Code | Código | text | yes | Sequential per Tenant; migrated rows keep the legacy code |
| name | Nome | Name | Nombre | text ≤ 200 | yes | Unique per Client, ignoring case and extra spaces. Default for a Matter's own arrangement: the Matter's number and title |
| client | Cliente | Client | Cliente | Client | yes | Can't change after creation |
| feeType | Tipo de honorário | Fee type | Tipo de honorario | Fee Type | yes | Active Fee Types only. Its billing method decides which fields below are required (§3) |
| currency | Moeda | Billing currency | Moneda de facturación | currency | yes | Copied from the Client |
| invoiceLanguage | Idioma do relatório | Invoice language | Idioma de la factura | language | yes | Copied from the Client |
| coverLetterLanguage | Idioma da carta | Cover letter language | Idioma de la carta | language | no | Copied from the Client |
| billingOffice | Escritório faturador | Billing office | Oficina de facturación | office | yes | Copied from the Client |
| billingPartner | Sócio responsável pela cobrança | Billing attorney | Socio a cargo de la facturación | Professional | no | Copied from the Client |
| paymentMethod | Forma de pagamento | Payment method | Forma de pago | list | no | Copied from the Client |
| bankAccount | Conta corrente | Bank account | Cuenta bancaria | account | no | Copied from the Client |
| invoiceTemplate | Tipo de relatório | Invoice template | Modelo de factura | template | no | Arrives with Invoices |
| billFees / billExpenses / billServices | Cobrar honorários / despesas / tabelado | Bill fees / expenses / flat-fee services | Facturar honorarios / gastos / servicios | yes/no | yes | Default yes |
| billingStopped (fees / expenses / services) | Encerrar cobrança de honorários / despesas / tabelado | Stop billing fees / expenses / services | Suspender facturación de … | yes/no + reason | | A reason is required to stop; recorded in history |
| separateExpenses | Separar honorários e despesas | Bill expenses separately | Facturar gastos por separado | yes/no | | Default no |
| discount | Desconto padrão (%) | Standard discount (%) | Descuento estándar (%) | decimal(5,2) | no | −99.99 to 100.00; negative is a surcharge (legacy range, `client-matter-mapping.md` §2.4) |
| overallCap | Limite geral (moeda, valor, saldo inicial) | Overall cap (currency, amount, opening balance) | Tope general | money | per method | Currency, amount and opening balance all or none (SISJURI `CasoCadastroFA.pas:461-481`). Currency can't change once an Invoice used the cap (LegalDesk 12 `GuardaOrigemLimiteRegraFaturamento.cs:43-58`) |
| invoiceCap | Limite por fatura | Per-invoice cap | Tope por factura | money | per method | Same currency as the overall cap when both are set |
| fixedFee | Condições do fixo | Fixed fee terms | Condiciones del honorario fijo | group | per method | §4 |
| nonBillableActivityTypes / nonBillableExpenseTypes | Tipos de atividade / despesa não cobráveis | Non-billable activity / expense types | Tipos de actividad / gasto no facturables | lists | no | Copied from the Client on create |
| mainMatter | Caso principal | Lead matter | Asunto principal | Matter | yes | One of its Matters; defaults to the first. Used for expense grouping and as the arrangement's default name |
| latestPrebillDay | Dia máximo de emissão | Latest pre-bill day | Día máximo de emisión | 1–31 | no | LegalDesk 12 `DIA_MAXIMO_EMISSAO` |
| instalmentsNeedApproval | Parcelas exigem aprovação | Installments need approval | Cuotas requieren aprobación | yes/no | | |
| narrative | Redação | Invoice narrative | Redacción de la factura | long text | no | Printed on Invoices |
| notes | Observação | Internal notes | Observaciones internas | long text | no | Never printed |
| active | Ativa | Active | Activo | yes/no + reason | | Inactive: no new Matters, no Pre-bills |
| ebilling | E-billing | E-billing | Facturación LEDES | override | no | Invoice-level fields only (ADR-0045 §5) |
| customFields | | | | | | `IConfigurableEntity` "BillingArrangement" (ADR-0019) |

### Matters of the arrangement

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| matter | Caso | Matter | Asunto | A Matter of the same Client; in exactly one arrangement |
| discount | Desconto do caso (%) | Matter discount (%) | Descuento del asunto (%) | Optional; how it combines with the arrangement's discount is question 6. Not applied until answered |
| fixedFeeWeight | Peso no fixo | Fixed fee share | Peso en el honorario fijo | Optional; question 7. Not applied until answered |
| addedOn / addedBy / reason | | | | History |

### Payors (moved from the Matter, ADR-0024 rules unchanged)

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| person | Pagador | Payor | Pagador | Any Person with a CPF/CNPJ (or Foreign); appears once |
| billingAddress | Endereço de cobrança | Billing address | Dirección de facturación | An address of that Person |
| share | Percentual | Share (%) | Porcentaje | > 0, two decimals; the shares add up to exactly 100.00 |
| poNumber | Número do pedido (PO) | PO number | Número de orden de compra | Optional, ≤ 50 |
| invoiceContacts | Contatos de faturamento | Billing contacts | Contactos de facturación | ADR-0035 §7 as specified in `person-contacts-and-names.md`, moved here: one or more, exactly one primary |

## 2. Rules

1. **One arrangement per Matter.** Creating a Matter creates its arrangement (copying the Client's defaults; Payor: the Client's Person at 100%, its main address, itself as primary Invoice Contact) unless the User picks an existing active arrangement of the same Client.
2. **Same Client.** A Matter of another Client is refused (`arrangement-client-mismatch`).
3. **Moving a Matter** to another arrangement needs a reason and is refused while the Matter is on an open Pre-bill (`matter-on-open-prebill`, question 2). Moving the last Matter out of an arrangement is refused; deactivate or delete it instead. The Matter's unbilled work goes with it.
4. **Ready to bill** is computed: at least one Matter, Payor shares adding up to 100.00, and every field the Fee Type's method requires. Not ready → the arrangement can be saved; the screen lists what is missing; Pre-bill emission skips it and says why.
5. **Payor shares** are checked on every save on the server (`payor-shares-not-100`), not only in the browser (unlike SISJURI, research §4.3, and LegalDesk 12, research §2.4).
6. **Changes while a Pre-bill is open:** a change to any field above except name, notes, custom fields and active is refused with the open Pre-bills listed (`arrangement-has-open-prebill`), until question 2 is answered.
7. **History:** every change records who, when, the reason when asked, and before/after values; listed on the arrangement's History tab.
8. **Delete:** allowed only with no Pre-bill ever emitted; otherwise deactivate.
9. **Merge of Persons** (ADR-0028 §5, ADR-0035 §6): the arrangement moves Payors and Invoice Contacts to the kept Person, adding the shares of a Person that paid twice, exactly as `Matter.MovePayors` does today.
10. **Changing the Fee Type** clears the fields the new method doesn't use, after a confirmation that lists them, and is refused while pending instalments exist (fixes LegalDesk 12's commented-out rule, research §8.3).

## 3. Fee Types

Tenant Admin list (`fee_type`): code, name in pt-BR/en/es, **billing method**, active.

| Method (proposed, question 4) | pt-BR | Requires | Legacy |
|---|---|---|---|
| hourly | Hora | — | SISJURI Hora; LegalDesk 12 001 |
| hourlyOverallCap | Hora – limite geral | overallCap | LegalDesk 12 002; SISJURI "Valor Limite" |
| hourlyInvoiceCap | Hora – limite por fatura | invoiceCap | LegalDesk 12 004 |
| fixedInstalments | Fixo – parcelado | fixedFee | LegalDesk 12 003, 005, 006; SISJURI "Partido Fixo", "Parcelamento" |
| mixed | Fixo e hora – misto | fixedFee + excess terms | LegalDesk 12 007; SISJURI "Misto", "Hora e Fixo" |
| minimumValue | Valor mínimo | fixedFee | SISJURI "Valor Mínimo" |
| noCharge | Não cobrar | — | SISJURI `TPCOBNCOBRAR`; LegalDesk 12 009 |

## 4. Fixed fee terms and instalments

Fields (SISJURI `CasoCondicoesTipoFatFA.dfm:99-450`, LegalDesk 12 `_FX` columns): currency, base value, base date, billing periodicity (months), reference period start and end, first due date, correction (none / index / conversion table) with its index and periodicity, number of instalments, "open-ended" (next instalment created after each one is billed), "bill at the end of the Matter", excess handling for mixed (hours included or discount %, excess periodicity), instalment description for the invoice.

Instalments: number, reference period, due date, base and corrected value, currency, description, review note, status *pending / on a Pre-bill / billed / written off*. "Generate instalments" refuses with required fields missing or pending instalments present. A billed or written-off instalment can't be edited or deleted (SISJURI `CasoVencCondCobFA.pas:161-185`). Correction and amounts are computed by the fixed-fee Spec; this Spec stores them.

## 5. E-billing (ADR-0045 §5)

Effective Profile of a Matter, field by field: Matter override (client matter ID only) → arrangement override (enabled, LEDES Format, E-billing Vendor, Code Set, required code types, law-firm ID, client ID, tax IDs, account type) → Client Profile. PO number: the Payor's.

## 6. API and screens

- `GET/POST /api/billing-arrangements`, `GET/PUT /api/billing-arrangements/{id}` (with `version`, ADR-0026), `POST .../{id}/matters`, `POST /api/matters/{id}/billing-arrangement` (move, with reason), `POST .../{id}/deactivate|activate`, `GET .../{id}/history`, `GET /api/fee-types`, Tenant Admin `POST/PUT /api/fee-types`.
- **Billing Arrangements list** (`components/list`): filter chips Client, Fee Type, office, billing attorney; status tabs *Ready / Incomplete / Inactive* with counts; row "Ações": open, add Matter, deactivate.
- **Arrangement form:** tabs General, Payors and contacts, Fixed fee (shown per method), Matters, E-billing, History.
- **Client:** "Billing arrangements" tab; **Matter:** a "Billing" card with the arrangement, Fee Type, Payors summary and "Move to another arrangement".
- Feature Guide `web/src/features/billing-arrangements/guide/` (pt-BR, en, es; Guided Tour; field help).

## 7. Pre-load

| Source | Becomes | Notes |
|---|---|---|
| SISJURI v11 `RCR.PASTA` grouped by `decode(pastamaefilho,-1,decode(contrato,-1,pasta,contrato),pastamaefilho)` | One arrangement per group, legacy key `ssjr.pasta:<cod_cliente>/<key>` | Settings from the group's mother Caso. Fee Type from `ID_TIPOHONORARIO` (`SSJR.CAD_TIPOHONORARIO`), method from the `tpcob*` flags |
| `SSJR.CAD_MULTIPAYER_PASTA` of the mother, else `PASTA.COD_ENDERECO` at 100% | Payors | Data Issue `arrangement-member-differs` when a member's payors, currency or languages differ from the mother's |
| `RCR.COPIAFATURA` | Non-primary Invoice Contacts | Addressee per ADR-0035 §8 |
| `SSJR.FAT_CONDVENCIMENTOS` | Instalments | Billed ones keep their invoice link |
| LegalDesk 12 `CAD_REGRA_FATURAMENTO` + `_CASO`, `_PAGADOR`, `_PARCELA`, `_FIXO`, `_TIPOATIVIDADE`, `_TIPODESPESA` | One arrangement each, legacy key `ldesk.cad_regra_faturamento:<ID>` | Matter in two rules → Problem `matter-in-several-arrangements` (blocks Cutover). Matter in none → own arrangement, Data Issue `arrangement-created`. Payor `ID_CONTATO` / `EMAIL_ENVIO` → primary Invoice Contact |
| Today's migrated Matter Payors | Payors of the Matter's arrangement | |
| `CAD_CONTRATO`, `CAD_CASO_CONTRATO` | Not mapped (copies of SISJURI) | Archived; Parity Run compares group membership |
| `CAD_CASOJUNCAOALOCACAO*` | Not here | Management reporting |

All listed tables are archived in full (ADR-0029). The Migration Report counts arrangements by source and Matters per arrangement (counts only).

## 8. Acceptance Examples

Synthetic Tenant. Client **Empresa Fictícia Ltda** (CNPJ fictitious), Person **Contábil Exemplo** (accounting firm), Person **Maria Exemplo** (no CPF, e-mail `maria@contabil.example`). Fee Types **HORA** (hourly) and **MISTO** (mixed).

1. **Own arrangement by default.** Creating Matter 0001 "Consultoria Fictícia" without picking an arrangement creates "0001 – Consultoria Fictícia", Fee Type the Client's default, BRL, pt-BR, payor Empresa Fictícia 100% at its main address with itself as primary billing contact.
2. **Join an existing one.** Matter 0002 created with "Mensal Empresa Fictícia" picked joins it; no new arrangement is created; Matter 0002's billing card shows that arrangement.
3. **Other Client refused.** Adding a Matter of another Client returns 422 `arrangement-client-mismatch`.
4. **Shares.** Payors 60/40 are accepted; 60/30 returns 422 `payor-shares-not-100`; the same Person twice returns 422 `payor-duplicate`.
5. **Invoice Contact of another company.** Payor Empresa Fictícia 100%, primary billing contact Maria at `maria@contabil.example`, copy to Empresa Fictícia's main e-mail. Billing address stays Empresa Fictícia's.
6. **Incomplete.** An arrangement with Fee Type MISTO and no fixed fee terms saves; it is listed under *Incomplete* with "Fixed fee: base value, currency, periodicity missing"; Pre-bill emission skips it with that reason.
7. **Move.** Moving Matter 0002 from "Mensal Empresa Fictícia" to its own arrangement with reason "Cliente pediu fatura separada" succeeds; both histories show the move, User and reason. With 0002 on an open Pre-bill the move returns 409 `matter-on-open-prebill`.
8. **Change with open Pre-bill.** Changing the discount of an arrangement with an open Pre-bill returns 409 `arrangement-has-open-prebill` listing it; changing its notes succeeds.
9. **Copied, not inherited.** Changing the Client's default currency to USD leaves existing arrangements in BRL; a new arrangement starts in USD.
10. **Merge.** Persons A (payor 30%) and B (payor 70%) of one arrangement merged into A leave one Payor A at 100% at A's address.
11. **Pre-load, SISJURI group.** Casos 10, 11, 12 of client 500 with `pastamaefilho` 10 become one arrangement with legacy key `ssjr.pasta:500/10`, settings and payors of Caso 10. Caso 12 with currency USD while 10 is BRL gets Data Issue `arrangement-member-differs` with `USD`.
12. **Pre-load, LegalDesk 12 rule.** Matter in rules R1 and R2 → Problem `matter-in-several-arrangements` naming both legacy IDs; the Cutover is blocked until resolved.

## 9. Domain Expert questions (researched first)

1. **Can a Matter be billed under two arrangements at once?** *Checked:* SISJURI has one `PASTA.CONTRATO` and uses "Misto" for hourly + fixed (`CasoAgrupContratoFA.pas:106-126`; `CasoDM.dfm:3010-3029`); LegalDesk 12 BackOffice allows it in the schema (unique only on rule+Matter, BO:4927) and emission talks of "as Regras que o contêm" (IA `BackOffice/10-estados-e-regras.md:68`), with no rule to choose which rule's Payors get a time entry. *Insufficient:* no doc says whether it is intended or used. *Built:* one per Matter; the Readiness Scan counts the cases.
2. **What happens to open Pre-bills when an arrangement or a Matter's membership changes?** *Checked:* SISJURI cancels open pre-bills or aborts the save, and refuses while a draft invoice exists (`uFuncoesRegrasFaturamento.pas:278-600`); LegalDesk 12 BackOffice snapshots the rule on each Pre-bill revision and blocks nothing (BO:7736-7751). *Insufficient:* opposite behaviours. *Built:* refuse with the list (rule 6).
3. **Which per-Payor overrides are real needs?** *Checked:* LegalDesk 12 BackOffice adds discount, gross-up, currency, report and letter language, payment method, office, bank account, billing professional, ISS and "minuta obrigatória" per payor (BO:5586-5871); SISJURI has only the billing office and tax fields per payor (`CasoDM.dfm:5789-5819`). *Insufficient:* no screen evidence of use and no engine code (not in the repo). *Built:* none beyond PO number and tax fields.
4. **The closed list of billing methods.** *Checked:* SISJURI's `tipocob` CASE (S05:35028-35087), LegalDesk 12 types 001-031 from Protheus, with range types 018-020 and 032-036 not imported (BO4:1741-1846). *Insufficient:* the range types and "Valor Mínimo" are not described anywhere we found. *Question:* confirm §3 and what each range type does.
5. **Flat-fee and expense groupings.** *Checked:* SISJURI `PASTABELADO`/`PASTADESPESA` combine services or expenses of Casos into one invoice (RTF:3115-3157), and `AGRUPAR` merges equal Casos into one pre-bill at emission (ATU:7955-8023). *Question:* are these arrangements of their own, or Pre-bill options of one arrangement?
6. **Matter discount inside an arrangement.** *Checked:* `CAD_REGRA_FATURAMENTO_CASO.PERC_DESC_PADRAO` exists (BO:4789-4805); the engine that would read it is not in the repo. *Question:* replace or add to the arrangement's discount?
7. **Fixed fee split across Matters.** *Checked:* SISJURI weighs a contract's fixed fee by `PESO_CONTRATO` (OBJ:11886-11888); LegalDesk 12 has no equivalent. *Question:* is the weight needed for revenue per Matter, and is "equal shares" the default?
8. **Parent Matter vs billing group.** *Checked:* the platform's Parent Matter is migrated from LegalDesk 12 `ID_CASO_MAE`, which the sync fills from SISJURI `pastamaefilho` (`client-matter-mapping.md` §2.4), and `pastamaefilho` is also SISJURI's billing group (RTF:3094-3113). *Question:* is every SISJURI mother/child pair also a legal parent/child, or only a billing group? *Built:* both are migrated from it.

## 10. Implementation plan (PR-sized)

1. **This PR** (`internal`): research, ADR-0045, this Spec, glossary and terminology. Amendment notes in ADR-0024 and ADR-0035.
2. **Billing module skeleton and Fee Types** (`feature`): module, `ModuleRegistration` after Legal and Time & Expense, `fee_type` with both migrations, Tenant Admin list, Feature Guide.
3. **Billing Arrangement core** (`feature`): header, Matters, Payors; API; list and form; Client tab and Matter card; history; ready-to-bill computation; merge handler. Data migration: one arrangement per existing Matter with its Payors; remove `MatterPayor` from Legal (PostgreSQL and Oracle migrations); Matter creation creates or joins an arrangement. e2e for examples 1-4, 7, 9, 10.
4. **Invoice Contacts on arrangement Payors** (`feature`): ADR-0035 slice 6 retargeted (`billing_arrangement_payor_contact`), example 5.
5. **Fixed fee terms and instalments** (`feature`): storage, generation, locks; amounts wait for the fixed-fee Spec.
6. **Caps, discount, billing stopped, non-billable types** (`feature`).
7. **Pre-load** (`feature`): SISJURI groups, LegalDesk 12 rules, Matter Payors, Problems and Data Issues, examples 11-12; Readiness Scan counts.
8. **E-billing override** (`feature`): after PR #48 lands, the arrangement level of §5.

## 11. Conflicts with what exists and with open designs

| Where | Today | Conflict | Change proposed |
|---|---|---|---|
| ADR-0024, glossary **Payor** | Payors on the Matter; new Matter starts with the Client at 100% | Both legacy products split one Invoice among one group's payors (research §4.3, §2.3) | Payors on the Billing Arrangement; the default moves with them (ADR-0045 §4) |
| ADR-0024 "Next slices" | Billing settings "per Client and Matter" | Currency, fee type, discount, gross-up, due dates are per group in LegalDesk 12 BackOffice | Per arrangement, Client keeps defaults (ADR-0045 §3) |
| `src/Modules/Legal/Domain/Matter.cs` | `MatterPayor`, `MatterData.Payors`, `MovePayors` | Lives on the wrong entity | Moves to Billing in plan step 3, with data migration |
| ADR-0035 §7, glossary **Invoice Contact**, `person-contacts-and-names.md` | Invoice Contacts per Matter Payor; table `matter_payor_contact`; "Copiar pagadores de outro caso" | Same reason; LegalDesk 12 keeps the contact and sending e-mail on the rule payor (BO:5619, 5635) | Same model on the arrangement's Payors (`billing_arrangement_payor_contact`); "copy Payors from another Matter" becomes "join that Matter's arrangement" or "copy from another arrangement". **ADR-0035 slice 6 must not be built on `MatterPayor`** |
| ADR-0035 §8 migration | Contacts from `CAD_CLIENTEPAGADOR.ID_PESSOAEND_CONTATO` | Misses LegalDesk 12 BackOffice `CAD_REGRA_FATURAMENTO_PAGADOR.ID_CONTATO`/`EMAIL_ENVIO` and SISJURI `RCR.COPIAFATURA` | Added in §7 |
| PR #48, ADR-0037 §2 | E-billing Profile per Client, overridable per Matter for every field; PO number on the Matter override; "Profile per Billing Agreement: deferred" | Two Matters on one Invoice could resolve to different formats or vendors; LEDES PO is per invoice, and LegalDesk 12 keeps it per rule payor (BO:5638) | Chain Matter → Billing Arrangement → Client; invoice-level fields only on the arrangement; Matter keeps client matter ID; PO on the Payor. Rename "Billing Agreement" to **Billing Arrangement** in ADR-0037 and `ebilling-research.md` |
| PR #49, ADR-0039 | Rate Tables, Matter Rate Terms, Rate Rules scoped Rate Table → Client → parent Matter → Matter; glossary avoids "billing arrangement" for Matter Rate Terms | No conflict on scope: rates stay per Matter in every legacy shape. Wording: Matter Rate Terms' hourly *rate cap* vs the arrangement's *overall* and *per-invoice caps* | Keep; name the caps distinctly in both Specs. An arrangement scope for Rate Rules only if a Tenant asks |
| PR #49 parent-Matter inheritance | Child Matters inherit Rate Rules from the parent | The parent comes from SISJURI `pastamaefilho`, which is also the billing group | Question 8 |
| Glossary **Pre-bill** | "of one or more Matters" | Emitted per arrangement | Updated |
| `client-matter-mapping.md` | `CONTRATO` flags "model Contract explicitly"; `ValidaCasoEmJuncao` under "Billing module" | Junção is management allocation | Updated |
| `docs/terminology.md` | "Umbrella matter / O caso é um contrato?" | The flag becomes arrangement membership | Note added |
