# Brazilian tax rules behind SISJURI v11's hard-coded billing logic

> **Research input for the Rule Catalogue (ADR-0014), not legal advice.** Every tax rule we implement must cite its primary source (article, URL, status). A tax professional reviews each one before it ships. Items marked UNCONFIRMED or "secondary source" must be confirmed against the official text first.
>
> **Confirmed (2026-11-29) from the LC 214 consolidated text (Câmara, with LC 227/2026):**
> - art. 509 rewrites Lei 10.833 arts. 30, 31, 32 (sole paragraph), 33 and 34, so retention is CSLL only at 1%;
> - it takes effect on 01/01/2027 (art. 544 III, wording of LC 227/2026);
> - art. 542 XXI c revokes art. 31 §1 from the same date;
> - art. 31 §3 (the R$10 rule) is not rewritten.
>
> See §11.
>
> **Independent check (2026-11-28):** a separate search agreed on the most urgent finding. From 01/01/2027 PIS and COFINS leave the Lei 10.833 retention and only CSLL 1% remains; the payment date decides which rule applies. Only secondary sources were found for this check. Two points still need the official text: whether LC 214 art. 509 changes arts. 30–31 or 30–34, and what LC 227/2026 changed.

Research date: 2026-11-28. Scope: services provided by *sociedades de advogados* and *sociedades unipessoais de advocacia* to companies (PJ) and to individuals (PF). This note describes what the sources say. It is not legal advice, and every open question goes to the Domain Expert (ADR-0014).

**Status labels:** CURRENT means in force today. CHANGED means amended, with the date. FUTURE means enacted but not yet in effect, with the start date. UNCONFIRMED means no primary text was found.

**Source-quality notes:**
- Planalto pages for very large acts (RIR/2018, LC 214, LC 227) came back truncated through the fetch tool.
- LC 214 was therefore read from the Câmara consolidated text (`.docx`, which includes the LC 227/2026 amendments).
- IRRF and CSRF practice was read from the Receita's **MAFON 2025** (*Manual de Retenção do IRRF*), which cites the underlying acts.
- Anything taken from a secondary source is marked as such.

Key sources used throughout:
- L10833: https://www.planalto.gov.br/ccivil_03/leis/2003/l10.833compilado.htm
- MAFON 2025: https://www.gov.br/receitafederal/pt-br/centrais-de-conteudo/publicacoes/manuais/irrf/mafon-2025.pdf
- LC 214 (consolidated): https://www2.camara.leg.br/legin/fed/leicom/2025/leicomplementar-214-16-janeiro-2025-796905-normaatualizada-pl.docx
- LC 116: https://www.planalto.gov.br/ccivil_03/leis/lcp/lcp116.htm
- DL 406: https://www.planalto.gov.br/ccivil_03/decreto-lei/del0406.htm
- RIR/2018: https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/decreto/d9580.htm

## Summary table

| Rule | Legal source | Status | Legacy consistent? (inventory only) | Open question for the Domain Expert |
|---|---|---|---|---|
| IRRF 1.5% on professional services paid by a PJ to a PJ | RIR/2018 art. 714; MAFON code 1708 | CURRENT | Unknown (`pdCalculaIRRF` not described) | Which client types are withholding payers (PJ, public body, PF)? |
| IRRF R$10 dispensation | Lei 9.430/96 art. 67; RIR/2018 art. 785; ADN Cosit 15/1997; SC Cosit 258/2024 | CURRENT | Unknown | The test is per payment, summed over same-day payments to the same beneficiary. Do we model payments or invoices? |
| CSRF 4.65% (CSLL 1% + COFINS 3% + PIS 0.65%) | Lei 10.833 arts. 30–31 | CURRENT until 31/12/2026 | Yes for now. Hard-coded 4.65% and a locale-dependent `'0,65'` comparison (Delphi) | Make the rates effective-dated |
| CSRF becomes **CSLL 1% only** | LC 214 art. 509 + art. 544 III | **FUTURE 01/01/2027** | **No**: a hard-coded 4.65% will be wrong in 34 days | Transition rule for invoices issued in 2026 and paid in 2027 |
| CSRF R$10 dispensation | Lei 10.833 art. 31 §3 (Lei 13.137/2015); MAFON p. 219 | CHANGED 22/06/2015 (replaced the old R$5,000 rule) | **Probably not**: legacy zeroes "PIS/CSLL under R$10", but the law tests the *combined* retention, "*igual ou inferior*", per payment | Confirm in the code: per tax or combined, `<` or `<=`, per invoice or per payment |
| INSS 11% retention | Lei 8.212 art. 31 | CURRENT | n/a | Only for *cessão de mão de obra*/*empreitada*. Does any firm bill that way? |
| ISS 2%–5%, item 17.14 *Advocacia* | LC 116 arts. 3, 8 II, 8-A, list 17.14 | CURRENT | n/a | Municipal rate and retention rules per Tenant |
| Fixed ISS for professional partnerships | DL 406 art. 9 §§1, 3; STF Tema 918; STJ Tema 1323 | CURRENT; DL 406 revoked **01/01/2033** (LC 214 art. 543 I) | n/a | Does the Tenant pay fixed ISS? If so, no percentage ISS goes on the NFS-e |
| ISS phase-down | LC 116 art. 8-B (LC 214) | FUTURE 2029–2032 | n/a | Effective-dated ISS rate per municipality |
| Simples Nacional, Annex IV | LC 123 art. 18 §5-C VII | CURRENT | Unknown | Tenant tax regime is a setting that switches off IRRF/CSRF retention |
| CBS 0.9% / IBS 0.1% test year | LC 214 arts. 343, 346, 348 | CURRENT (2026 only) | Unknown (`pdCalculaIBSCBS`) | Is "*destaque* only, no payment" the intended behaviour? |
| 30% IBS/CBS reduction for lawyers | LC 214 art. 127 | CURRENT (applies with the 2026 test rates by art. 348 III a) | Unknown | Does the Tenant meet §1 II a–e (no PJ partner, services rendered by the partners, …)? |
| IBS/CBS fields on the NFS-e | LC 214 arts. 60, 62; Ato Conjunto RFB/CGIBS 1/2025, 4/2026, 7/2026 | CURRENT and FUTURE (mandatory from 01/01/2027 for services, per a secondary source) | Unknown (`fn_destacar_tributo`) | Which NFS-e layout version (NT 004/007/009)? |
| Rounding, ABNT NBR 5891 | **No primary tax source found** | UNCONFIRMED | Legacy applies NBR 5891 | Firm or municipal choice? The rule should be configurable |
| Gross-up | RIR/2018 art. 786 (IR only) | CURRENT | Unknown (`FAT_FN_VALORGROSS_UP`) | Contractual for the other taxes. Which taxes does the client bear? |
| Foreign currency | LC 214 art. 12 §5 (BCB rate "per regulation"); LC 116 art. 2 I and sole paragraph; Lei 10.833 art. 6 II | Partly UNCONFIRMED | Unknown | Rate source and date (PTAX, issue date or payment date) |

## 1. IRRF on professional services

**What the sources say:**
- **Rule.** A PJ that pays or credits another PJ for "*serviços caracterizadamente de natureza profissional*" withholds **1.5%** on the amount paid or credited (MAFON code 1708, p. 128, citing RIR/2018 art. 714 and Lei 7.450/1985 art. 52). CURRENT.
- **Law firms are named.** MAFON (p. 130, citing RIR/2018 art. 775) says that IR on "*honorários advocatícios*" is paid under code 1708. I could not open the art. 714 text on Planalto because the fetch was truncated. A secondary source suggests advocacia is in art. 714 §1, but **the inciso number is unconfirmed**.
- **Same rules for single-member firms.** A *sociedade unipessoal de advocacia* is a PJ under Lei 8.906 art. 15 (wording of Lei 13.247/2016): https://www.planalto.gov.br/ccivil_03/leis/l8906.htm
- **Revenue passed to partner firms.** Lei 8.906 art. 15 §9 (Lei 14.365/2022) says the firm pays tax only "*sobre a parcela da receita que efetivamente lhes couber*", excluding revenue passed to partner lawyers or firms. This matters for split billing.
- **Progressive table instead of 1.5%.** The monthly progressive table applies when the supplier is a regulated-profession firm controlled by the payer's directors or controllers, or by their spouses or first-degree relatives (MAFON p. 128, obs. 1).
- **R$10 dispensation.** Retention is waived when the IR is "*igual ou inferior a R$ 10,00*" (Lei 9.430/96 art. 67; RIR/2018 art. 785; MAFON p. 205).
  - For PJ-to-PJ professional services, the test is made **per payment or credit**, adding everything paid or credited "*em um mesmo dia*", even across several invoices (MAFON pp. 220 and 251, citing ADN Cosit 15/1997 and SC Cosit 258/2024).
  - The separate R$10 minimum for a DARF (Lei 9.430 art. 68) is different: amounts already retained are carried forward until they reach R$10 (MAFON p. 220, citing SC Cosit 159/2016).
- **Dispensations.** No IRRF when the supplier is immune, exempt or opts for **Simples Nacional** (MAFON p. 130, citing IN RFB 765/2007).
- **Payer is an individual.** The rule covers payments "by a PJ" only. I found no IRRF obligation when the client is a PF paying a PJ law firm.
- **Public payers.** Federal bodies withhold IR, CSLL, COFINS and PIS together under Lei 9.430 art. 64 and IN RFB 1.234/2012. "*Demais serviços*" are withheld at 4.80 + 1 + 3 + 0.65 = **9.45%** (code 6190; MAFON p. 243).
  - Since STF Tema 1.130 (RE 1.293.453, 2021), states, the Federal District and municipalities (including their *autarquias* and *fundações*) also withhold IR at the IN 1.234 rates and keep the revenue (MAFON pp. 245–247).
- **Due date.** The last business day of the 2nd ten-day period (*decêndio*) of the following month (Lei 11.196/2005 art. 70; MAFON p. 131).

**Legacy (`pdCalculaIRRF`):** Not described in the inventory, so I cannot judge it.

**Open questions:**
- Do we model *payment* events, which the law needs for the R$10 test, or only invoices?
- How is the client type (private PJ, federal, state or municipal body, PF) classified per invoice?
- The progressive-table exception for related payers.
- Whether the "*parcela que efetivamente lhes couber*" rule changes the IRRF base on split invoices. This is not stated in the sources found.

## 2. CSRF retention (PIS/COFINS/CSLL)

**Who and what:** PJs paying private PJs for "*remuneração de serviços profissionais*" withhold CSLL, COFINS and PIS (Lei 10.833 art. 30, CURRENT). The obligation extends to associations, *sociedades simples*, foundations and condominiums (art. 30 §1).

**Rate (art. 31):** 4.65% on "*o montante a ser pago*" (1% + 3% + 0.65%). If the supplier is exempt from one of them, only the remaining rates apply (art. 31 §2), each with its own DARF code (5987, 5960, 5979; MAFON p. 218).

**Exceptions:**
- Payers that opt for Simples need not withhold (art. 30 §2).
- No retention on payments to Simples suppliers (art. 32 III).
- Federal bodies follow art. 34 and IN 1.234 (9.45% for services).
- States and municipalities only under an agreement (*convênio*) under art. 33.

**R$10 rule (art. 31 §3, wording of Lei 13.137/2015, CHANGED for taxable events from 22/06/2015):** "*Fica dispensada a retenção de valor igual ou inferior a R$ 10,00*", except for electronic DARFs issued through Siafi. Art. 31 §4 was revoked by the same law.

MAFON p. 219 (citing SC Cosit 258/2024) states how to compute it. The limit is checked on "*o valor a ser retido sobre cada pagamento, apurado mediante a aplicação do percentual correspondente à soma das alíquotas das três contribuições, ainda que a fonte pagadora realize mais de um pagamento no mesmo dia*".

So the test is:
- on the **combined 4.65% retention**, not on each contribution;
- **per payment**, not per DARF;
- with no same-day aggregation. That differs from the IRRF rule.

For art. 64 retentions by public bodies, MAFON p. 251 words the limit as "*inferior a R$ 10,00*". That is a strict inequality, unlike the law's "*igual ou inferior*". **The sources are inconsistent at exactly R$10.00.**

**Due date (art. 35):** Last business day of the 2nd *decêndio* of the month after payment. The amounts retained count as an advance on the supplier's own taxes (art. 36).

**FUTURE (01/01/2027):** LC 214 art. 509 rewrites arts. 30, 31, 33 and 34 so that retention covers **CSLL only, at 1%** (federal bodies: IR + CSLL). Effect date: LC 214 art. 544 III, as worded by LC 227/2026. Art. 542 XXI c also revokes art. 31 §1 from 2027.

Art. 31 §3 (the R$10 rule) is not rewritten, so it appears to stay in force. That is my reading of the "......" drafting convention, **not confirmed by a Receita act**. MAFON says the taxable event is the payment or credit (p. 218). A secondary source therefore says invoices paid in January 2027 get 1%. **That is unconfirmed in a primary source.**

**Legacy:**
- PCC 4.65% (Delphi `ValorAgregadoCalculoF.pas:475`) matches the law until 31/12/2026, but it is hard-coded and so breaks on 01/01/2027.
- The text comparison with `'0,65'` depends on the locale. That is an engineering bug, not a legal one.
- "Zeros PIS/CSLL under R$10" (`pdImpostos` lines 13998–14009) **does not look consistent**:
  - the law tests the combined retention, not individual contributions;
  - the law's boundary is "*igual ou inferior*";
  - COFINS is not mentioned.
- The PL/SQL must be read before concluding anything.

**Open questions:**
- Is the CSRF base the gross invoice amount or each installment paid (*parcelas*, `PD_IMPOSTOS_PARCELAS`)?
- Which tax-rate table applies to a payment in 2027 for a 2026 invoice?
- How do we flag Simples clients, as payers, and exempt suppliers?

## 3. INSS retention

Lei 8.212 art. 31 (wording of Lei 11.933/2009) requires 11% retention only for services "*executados mediante cessão de mão de obra*" (including temporary work) or *empreitada*. Art. 31 §3 defines cessão as making workers available "*à disposição do contratante*" for continuous services. The §4 list (cleaning, security, *empreitada*, temporary work, "*além de outros estabelecidos em regulamento*") does not name legal services. Source: https://www.planalto.gov.br/ccivil_03/leis/l8212cons.htm (CURRENT).

**UNCONFIRMED:**
- The regulatory lists in IN RFB 2.110/2022 arts. 111–112 (as amended by IN RFB 2.289/2025). I could not render normas.receita.fazenda.gov.br.
- A secondary source says Simples Annex IV advocacia firms are subject to retention when they provide services through cessão or *empreitada*. This fits LC 123 art. 18 §5-C, which leaves the employer contribution (CPP) outside the DAS for Annex IV, but it is unconfirmed in the IN text.

**Open question:** Do any Tenants bill under cessão de mão de obra (for example, lawyers placed at the client's premises)? If not, INSS retention can stay out of the MVP.

## 4. ISS

- **Item and rates.** List item **17.14 "Advocacia"** (LC 116 annex). ISS is due where the provider's establishment is (art. 3 caput). Base: "*o preço do serviço*" (art. 7). Maximum rate 5% (art. 8 II); minimum rate **2%** (art. 8-A, inserted by LC 157/2016). CURRENT.
- **Municipal retention.** Municipal law may make the service taker responsible for the ISS (art. 6). Retention is therefore set per municipality.
- **Fixed ISS.** DL 406/1968 art. 9 §1 taxes "*trabalho pessoal do próprio contribuinte*" with fixed or variable amounts. §3 (wording of LC 56/1987) applies this to partnerships providing the listed services, per qualified professional. The list includes item 88 "*Advogados*".
  - LC 116 art. 10 revoked DL 406 arts. 8, 10, 11 and 12, **not art. 9**. CURRENT.
- **STF Tema 918** (RE 940.769, 24/04/2019). Municipal laws that put obstacles to law firms using the fixed annual regime are unconstitutional. Sources: https://portal.stf.jus.br/jurisprudenciaRepercussao/tema.asp?num=918 and the STF news item at https://portal.stf.jus.br/noticias/verNoticiaDetalhe.asp?idConteudo=409307
- **STJ Tema 1323** (REsp 2.162.486/SP, judged 08/10/2025, final on 06/11/2025). Limited liability does not by itself exclude the fixed regime. The services must be rendered personally by the partners, with personal technical responsibility and no business-like (*empresarial*) structure.
  - Source: https://www.stj.jus.br/sites/portalp/Paginas/Comunicacao/Noticias/2025/22102025-Repetitivo-define-que-sociedade-limitada-nao-esta-excluida-de-tributacao-diferenciada-do-ISS.aspx
  - A later STJ ruling, seen only through a search summary and **not verified**, says Tema 1323 does not allow combining fixed ISS with Simples.
- **LC 214 effect on ISS:**
  - LC 116 art. 8-B (FUTURE) reduces municipal rates by 10%, 20%, 30% and 40% in 2029–2032 against the rates in force on 31/12/2028. Tax benefits shrink in the same proportion.
  - LC 214 art. 543 (FUTURE **01/01/2033**) revokes DL 406 and LC 116 in full, so the fixed-ISS regime ends with ISS.
  - During 2026–2032, ISS is not part of the IBS/CBS base (LC 214 art. 12 §2 V).
- **Not established.** I found no provision in LC 227/2026 on *sociedades uniprofissionais* in the parts I could read. One OAB-SP publication mentions an "end of fixed ISS" section that I could not read.

**Open questions:**
- A per-Tenant setting for "fixed ISS (amount per professional, paid outside the invoice)" versus "percentage ISS on the NFS-e".
- Municipal retention lists per client municipality.

## 5. Simples Nacional

**Rule:** LC 123 art. 18 §5-C VII taxes "*serviços advocatícios*" under **Annex IV**. In that annex the employer contribution (CPP, art. 13 VI) is paid outside the DAS. Source: https://www.planalto.gov.br/ccivil_03/leis/lcp/lcp123.htm (CURRENT).

**What changes for a Simples law firm:**
- Clients withhold no IRRF (IN RFB 765/2007, per MAFON p. 130) and no CSRF (Lei 10.833 art. 32 III).
- ISS may still be retained by the taker under municipal law (LC 123 art. 18 §6, partial text seen; art. 21 §4 not read).
- The 2026 IBS/CBS test rates do not apply to Simples firms (LC 214 art. 348 III c).
- From 2027 a Simples firm may opt to pay IBS/CBS under the regular regime (LC 214 art. 41 §3).

**Open questions:**
- The Tenant regime (Simples, *lucro presumido*, *lucro real*) as a typed setting, effective-dated.
- How to issue the NFS-e for a Simples firm, including the Simples flags in the layout.

## 6. Tax reform: CBS and IBS (LC 214/2025 as amended by LC 227/2026)

**2026 test year (CURRENT):**
- Rates: CBS 0.9% (art. 346); IBS 0.1% (art. 343, state rate).
- Art. 348 I–II: amounts paid are offset against PIS and COFINS, or against other federal taxes, or refunded.
- Art. 348 §1: payment is **waived** for taxpayers that meet the accessory obligations. §2: PIS and COFINS stay fully due.
- §§3–4 (LC 227): a 60-day cure period before penalties.
- Art. 348 III a: the test rates apply *with* the reductions of the differentiated regimes, so the 30% reduction for lawyers applies as well.
- Ato Conjunto RFB/CGIBS 1/2025: no penalties for leaving the IBS/CBS fields blank on invoices until the 1st day of the 4th month after the common part of the regulations is published, and the waiver condition counts as met during that period. Source: https://www.gov.br/receitafederal/pt-br/assuntos/noticias/2025/dezembro/receita-federal-e-comite-gestor-do-ibs-definem-regras-relativas-a-obrigacoes-acessorias-da-reforma-tributaria-para-inicio-de-2026
  - Publication date of the regulations: Portaria Conjunta MF/CGIBS 7 of 30/04/2026 is listed at https://cgibs.gov.br/atos-conjuntos. The exact end of the grace period is **not confirmed**.

**Transition (FUTURE):**
- **2027–2028:** CBS at the reference rate minus 0.1 pp (art. 347). IBS at 0.05% state + 0.05% municipal (art. 344).
- **01/01/2027:** PIS and COFINS legislation is revoked (art. 542, including Lei 10.833 arts. 1–16 and Lei 10.637 arts. 1–5-A).
- **2029–2032:** ISS phase-down (LC 116 art. 8-B). The Senate sets the reference rates (art. 349).
- **2033:** ISS, DL 406 and LC 116 are revoked (art. 543).

**Lawyers (art. 127, CURRENT text):**
- IBS and CBS rates are **reduced by 30%** for "*advogados*" (inciso II).
- For a PJ, all of §1 II must hold: (a) the partners hold the relevant professional qualification and are supervised by their professional council; (b) no PJ partner; (c) the firm is not a partner in another PJ; (d) no activity outside the partners' qualifications; (e) core services are rendered directly by the partners, with assistants allowed.
- §2: neither the firm's legal form nor its profit-distribution method blocks the reduction.

**Base and *destaque*:**
- The base is the operation value (art. 12). IBS and CBS themselves are excluded from the base (§2 I), and so are ISS, PIS and COFINS in 2026–2032 (§2 V).
- An electronic fiscal document is required (art. 60). Credits depend on the IBS/CBS amounts *destacados* on the document (arts. 47–48 area, e.g. "*condicionada ao destaque dos valores corretos*").
- Split payment uses the amounts *destacados* on the electronic document (art. 32).

**Open questions:**
- Does each Tenant qualify for the 30% reduction?
- Treatment of invoices that straddle years.
- Who decides whether 2026 invoices show IBS/CBS? The law makes it the condition for the payment waiver.

## 7. NFS-e national standard

**Rule:**
- LC 214 art. 62 §1 (CURRENT since **01/01/2026**, until 31/12/2032): municipalities must either let taxpayers issue the national-standard NFS-e in the national environment, or share their own NFS-e in the standard layout with the national data repository (ADN, *Ambiente de Dados Nacional*).
- Art. 60 §7 (LC 227): consolidated documents must be allowed.

**Start dates (from a secondary transcription; verify in the DOU):** Ato Conjunto RFB/CGIBS 4/2026 (30/07/2026), as amended by Ato Conjunto 7/2026 (11/11/2026, published 13/11/2026), sets the start of mandatory IBS/CBS documents. For services not otherwise listed (alínea "h", which covers advocacia), the date is **01/01/2027**, including Simples firms (§1). Sources:
- https://www.contadores.cnt.br/legislacoes/ato-conjunto-rfb-cgibs-no-7-de-13-11-2026.html (transcription)
- https://www.cgibs.gov.br/upload/arquivos/202611/13061456-ato-conjunto-7-rfb-cgibs-alteracao-ato-4.pdf (official PDF; I could not extract its text)

**Layout:**
- NT 004 (Dec 2025) added the IBSCBS group.
- NT 007 (Feb 2026) consolidated IBS/CBS and addressed PIS/COFINS retentions.
- NT 009 (Jun 2026) updated Annex VI (v1.04.00) and Annex VII.
- Index: https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc
- **The field-level names for retentions (IRRF, CSLL, PIS, COFINS, INSS) are UNCONFIRMED.** Read Annex VI directly.

## 8. Rounding

**I found no federal tax provision requiring ABNT NBR 5891** (nor truncation) for IRRF, CSRF or IBS/CBS. MAFON 2025 contains no rounding rule.
- The only rounding rule in LC 214 (art. 349 §14) concerns the Senate's reference rates, not invoice amounts.
- A software vendor's help page explicitly says there is no tax legislation on this and that NBR 5891 is a convention. That is a secondary source.
- Municipal ISS rules and the NFS-e validation tolerances were not checked.

UNCONFIRMED.

**Legacy:** `fat_fn_CalculaImpostos_abnt` applies NBR 5891 (round-half-even). This is a defensible choice, not a demonstrated legal requirement.

**Open question:** Which rounding mode, at which step? Per tax, then summed, or on the total? It must also be consistent with the R$10 tests and with NFS-e validation.

## 9. Gross-up

RIR/2018 art. 786 (text seen via a secondary reproduction; the Planalto page was truncated): when the payer "*assumir o ônus do imposto*", the amount paid is treated as net, and "*caberá o reajustamento do rendimento bruto*". In other words, IR is computed on the grossed-up amount. Exceptions are arts. 733 and 761 §1 (prizes and some foreign payments). Legal basis: Lei 4.154/1962 art. 5; Lei 8.981/1995 art. 63 §2. MAFON applies the same principle in several codes. CURRENT.

**I found no equivalent rule for CSRF, ISS or IBS/CBS.** Gross-up of those taxes when the client contractually bears them is a matter of contract and pricing. Note also that IBS/CBS are computed "*por fora*" (art. 12 §2 I).

**Legacy (`FAT_FN_VALORGROSS_UP`):** Not described, so I cannot judge it.

**Open questions:**
- Which taxes each contract grosses up.
- Whether the gross-up is iterative when the R$10 thresholds flip.
- How the grossed-up amount appears on the NFS-e.

## 10. Foreign currency and service exports

- **ISS.** No ISS on "*exportações de serviços para o exterior do País*" (LC 116 art. 2 I). But "*Não se enquadram … os serviços desenvolvidos no Brasil, cujo resultado aqui se verifique, ainda que o pagamento seja feito por residente no exterior*" (sole paragraph). CURRENT until 2032.
- **COFINS.** Not levied on services to a PF or PJ resident abroad "*cujo pagamento represente ingresso de divisas*" (Lei 10.833 art. 6 II, wording of Lei 10.865/2004). CURRENT until 31/12/2026 (revoked by LC 214 art. 542 XXI a).
  - The PIS counterpart (Lei 10.637 art. 5 II) was **not re-verified**.
- **IBS/CBS.** Exports are immune. A service export means supply to a resident abroad with consumption abroad (LC 214 art. 80; §1-A added by LC 227). If part of a supply is consumed in Brazil, only the part consumed abroad counts as an export (§5).
- **Exchange rate.**
  - LC 214 art. 12 §5: foreign-currency amounts are converted "*por taxa de câmbio apurada pelo Banco Central do Brasil, de acordo com o disposto no regulamento*". **I did not read the regulation.**
  - For IRPJ and CSLL, exchange variations are financial revenue or expense (Lei 9.718 art. 9, as quoted in LC 214). They are recognised on settlement or accrual under MP 2.158-35 art. 30.
  - **I found no primary rule fixing the PTAX date (buy or sell, issue date or day before) for NFS-e or revenue recognition of services.** UNCONFIRMED.

**Legacy (`fat_fn_indice_fatura`, `_conv`):** Not described, so I cannot judge it.

**Open questions:**
- Rate source and date for issuing the NFS-e and for recognising the receivable.
- Treatment of exchange differences on receipt.
- The "result verified in Brazil" judgement for ISS, which is case by case.

## Items I could not confirm

1. The RIR/2018 art. 714 §1 inciso number for advocacia, and art. 786 read on Planalto (the page was truncated; art. 786 was read via a reproduction).
2. IN RFB 2.110/2022 (INSS) lists and the Simples Annex IV retention text.
3. The exact end of the 2026 no-penalty period for IBS/CBS fields.
4. The official text of Atos Conjuntos 4 and 7 (the PDF could not be extracted; dates come from a transcription).
5. NFS-e Annex VI field names for retentions and IBS/CBS.
6. Any federal rounding rule.
7. The PTAX date rule.
8. The PIS export provision.
9. Whether LC 227/2026 or LC 235/2026 touch fixed ISS.
10. Whether a MAFON 2026 edition or any 2026 law changed the 1.5% IRRF rate. MAFON 2025 was the latest edition consulted.

## 11. Taxes in LEDES e-billing files (2026-11-29)

This section was added for `docs/specs/ebilling.md` ("Brazilian taxes in LEDES"). Each item was read from the official text on the date shown.

**Sources:**
- Planalto, read through the fetch tool: LC 116, Lei 10.833, Lei 10.637, Lei 7.450, Lei 9.064, EC 132.
- LC 214: the Câmara consolidated `.docx` (link above), read in full as text.
- NT SE/CGNFS-e nº 007 v1.0 (07/02/2026): https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/nt-007-se-cgnfse-v1-0.pdf

**ISS (LC 116):**
- Base is "o preço do serviço" (art. 7), so ISS sits inside the price.
- Rate 2%–5% (arts. 8 II, 8-A); list item 17.14 "Advocacia".
- **Exports.** Art. 2 I excludes "as exportações de serviços para o exterior do País". The sole paragraph excludes from that "os serviços desenvolvidos no Brasil, cujo resultado aqui se verifique, ainda que o pagamento seja feito por residente no exterior".
- **Withholding.** Art. 6 lets municipal law make a third party responsible ("poderão atribuir de modo expresso a responsabilidade pelo crédito tributário a terceira pessoa"). CURRENT.

**PIS/COFINS export (CURRENT until 31/12/2026):**
- Lei 10.637 art. 5 II: "prestação de serviços para pessoa física ou jurídica residente ou domiciliada no exterior, cujo pagamento represente ingresso de divisas". This replaces the earlier "not re-verified" note (§10).
- Lei 10.833 art. 6 II: same wording.

**IRRF 1.5% (CURRENT):**
- Lei 7.450 art. 52 applies withholding to "importâncias pagas ou creditadas a pessoas jurídicas, civis ou mercantis, pela prestação de serviços caracterizadamente de natureza profissional".
- Lei 9.064 art. 6: "É reduzida para 1,5% a alíquota do imposto de renda na fonte, de que tratam os arts. 52 e 53 da Lei nº 7.450".
- RIR/2018 art. 714 consolidates it. Its text is still truncated by the fetch tool, so the inciso for *advocacia* stays as §1 says.

**CSRF (CURRENT until 31/12/2026):**
- Lei 10.833 art. 30 caput: payments by PJs to private PJs; art. 31: 4.65% "sobre o montante a ser pago"; art. 31 §3: the R$10 dispensation.
- Arts. 35–36: due date, and retention as an advance on the supplier's taxes.
- The taxable event is the **payment**, so a 2026 invoice paid in 2027 follows the 2027 rule (CSLL 1%).

**Reform (FUTURE), from LC 214 and EC 132:**
- **Test year 2026.** CBS 0.9% (art. 346) and IBS 0.1% (art. 343), offset against PIS/COFINS (art. 348 I). Payment is waived for those meeting the reporting duties, who still pay PIS/COFINS in full (art. 348 §§1–2). Simples Nacional is excluded (art. 348 III c).
- **From 2027:**
  - IBS is 0.05% state + 0.05% municipal in 2027–2028 (art. 344);
  - CBS is the reference rate minus 0.1 percentage point (art. 347);
  - PIS/COFINS are extinct (EC 132, ADCT art. 126; LC 214 art. 542 X, XVIII a, XXI a revoke Lei 9.718 arts. 2–8-B, Lei 10.637 arts. 1–5-A and Lei 10.833 arts. 1–16 from 01/01/2027).
- **Base.** IBS/CBS are not part of their own base (art. 12 §2 I), so they are charged on top of the price. ISS, PIS/COFINS and ICMS are out of the base from 2026 to 2032 (art. 12 §2 V).
- **Lawyers.** Rates are 30% lower for *advogados* (art. 127 II) when a PJ meets §1 II a–e: partners qualified and under a professional council, no PJ partner, not a partner in another PJ, no other activity, and services rendered by the partners.
- **Exports** are immune (art. 79): supply "para residente ou domiciliado no exterior e consumo no exterior" (art. 80).
- **Split payment.** Payment providers segregate and collect IBS/CBS on settlement (arts. 31–33). It is not a withholding by the client.
- **ISS phase-out.** ISS rates are 9/10 to 6/10 in 2029–2032 (ADCT art. 128), and ISS is extinct from 2033 (ADCT art. 129).

**NFS-e:**
- Municipalities must authorise the national-standard NFS-e from 01/01/2026 (LC 214 art. 62 §1 I).
- NT 007 (item 2.c): retained PIS, COFINS and CSLL are "SOMADOS e informados no campo vRetCSLL" according to `tpRetPisCofins` (codes 0 and 3–9); `vPis`/`vCofins` carry the firm's own debits, never retentions; the `IBSCBS` group holds the reform's data.
- IRRF goes in `vRetIRRF` (secondary source: NFE.io's field map).
