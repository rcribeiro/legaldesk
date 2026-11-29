# Client and Matter: legacy field mapping and business rules (reference for the golden module)

Sources (no customer data used; none was present in the files read):
- **DDL** = `/mnt/e/Projetos/_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` (CAD_PESSOA :5692, CAD_PESSOAENDERECO :5826, CAD_CLIENTE :6185, CAD_CLIENTEPAGADOR :6516, CAD_CLIENTEPART :6577, CAD_CASO :6656, CAD_CASOPART :6989, CAD_CONTRATO :8122, CAD_CASO_CONTRATO :8656, JUR_ASSUNTO :14322).
- **DDL-BO** = same folder, `BackOffice LegalDesk 01 - Estrutura Dados.sql` (columns added when LegalDesk 12 is the back-office: CAD_CASO :1-260, CAD_CLIENTE :530-1000, CAD_REGRA_FATURAMENTO :4117, ..._PAGADOR :5482). The Instalação 01 file does NOT contain these columns.
- **SYNC** = `Instalação LegalDesk 05 - Sync com Sisjuri.sql` (RCR.CLIENTE trigger :27136, RCR.ENDERECO :27810, RCR.PASTA :28228).
- **MAN** = `.ia/manual-cadastros/index.html` (chapters Cliente, Caso, Contrato, Mapa de Relacionamentos, Anexo C "pontos a confirmar"). **RULES** = `.ia/rules.md` (entries by rule name, e.g. ClienteEncerrado :2277) and `.ia/rules-achados.md`. RN-xxx numbers exist only in MAN.
- **BCS** = `/mnt/e/Projetos/sisjuriv11/BCSCadastro` (`Frames/ClienteFA.pas`, `Frames/CasoCadastroFA.pas`, `DMs/*DM.dfm`, `RoadMap/roadmap_pendentes.md`, `Scripts/Atualizacao/01 - Estrutura...sql`). The RCR.CLIENTE / RCR.PASTA DDL is not in any repo read; SISJURI columns below come from the sync triggers and BCS field lists only.

Classification key: **CORE** = every firm needs it; **CONF** = choice list / Tenant Setting; **CF** = Custom Field candidate; **DROP** = technical, obsolete or derived. Glossary terms used: Client, Matter, Dossier, Tenant, Custom Field, Condition, Automation. The glossary has no entries for Person, Payer, Origination, Billing Rule: proposals in section 6.

---

## 1. Entity map

```
CAD_PESSOA (Person: identity, tax id)  1 -- N  CAD_PESSOAENDERECO (Address)
   | 1..N roles: client, payer, contact, supplier, professional, party, court/judge...
CAD_CLIENTE (Client = a ROLE of a Person; key CODIGO+LOJA)
   |-- 1..N CAD_CLIENTEPAGADOR (Payer: person + contact address; one is PADRAO_CLIENTE)
   |-- 0..N CAD_CLIENTEPART (origination shares, %), CAD_CLIENTE_CONTATO, CAD_CLIENTE_OBSERVACAO (BO),
   |        CAD_CLIENTE_TIPOATIVIDADE / _TIPODESP (non-billable exceptions, BO), CAD_REGRA_FATURAMENTO (BO)
   '-- 1..N CAD_CASO (Matter; key COD_CLIENTE+CODIGO)
          |-- N..1 CAD_CLIENTEPAGADOR (single payer, NOT NULL in install DDL; nullable in BO DDL)
          |-- self FKs: ID_CASO_MAE (parent), ID_SEGMENTO (segment template), ID_CONTRATO (contract-representing Matter)
          |-- 0..N CAD_CASOPART (origination), CAD_CASO_HIST (monthly timeline), CAD_CASO_OBSERVACAO,
          |        CAD_CASO_CONDICAOEXITO, CAD_CASO_PARCELAS, CAD_CASO_TIPOATIVIDADE/_TIPODESPESA
          |-- N..N CAD_CONTRATO via CAD_CASO_CONTRATO (fee contract; belongs to Client)
          '-- 1..N JUR_ASSUNTO (Dossier; ID_CASO NOT NULL, ~100 columns incl. numero_processo, vara, valores)
```

- **Dossier lives in JUR_ASSUNTO, not CAD_CASO.** Matter = billing/work unit (Caso); Dossier = legal record (Assunto). This matches the glossary ("Matter groups any number of Dossiers"). A Dossier can auto-open its Matter (`ABRE_CASO_AUTOMATICAMENTE`; rule AssuntoNovoCaso, RN-072). Matter has about 127 dependent entity types (MAN Caso).
- **Person is shared.** One Person can be several Clients (store/branch model: same person, different `LOJA`), and also payer, contact, professional. Name, trade name, tax id and type belong to the Person: editing them in one Client changes all roles (MAN Cliente "Peculiaridades").
- **Payer, two models.** LD12 install: `CAD_CLIENTEPAGADOR` (Person + contact address, per Client). LD12 back-office mode: a Billing Rule has payers that are Clients flagged `SOMENTE_PAGADOR` with `PERC_DIVISAO` (DDL-BO :5482-5505; comment "FK para CAD_CLIENTE"). Dead-ended by bug PercentualSomaPagador (one payer, 100% only).
- **SISJURI v11 differs:**
  - Person does not exist. RCR.CLIENTE holds name and tax id inline (`razao_social`, `nome_fantasia`, `tipo`, `cgc_cpf`, `insc_estadual`). The sync creates CAD_PESSOA and reuses a Person by tax id (SYNC ~:27940).
  - Payer = **RCR.ENDERECO** (client + `cod_endereco`, with its own `razao_social`, `cgc_cpf`, `contato`, address, `endcsituacao`). `RCR.CLIENTE.end_padrao` points at the default payer. The sync maps it to CAD_PESSOAENDERECO + CAD_CLIENTEPAGADOR with code `cod_cliente/cod_endereco` (payer) and `.../E` (address).
  - Matter = **RCR.PASTA** (`cod_cliente`, `pasta`), with a single `situacao` code instead of separate flags. Parent/contract via `pastamaefilho` and `contrato`.
  - **Multi-payer per Matter exists only in SISJURI**: `SSJR.CAD_MULTIPAYER_PASTA` (percentage split, plus 2026 IBS/CBS fields `rad`, `dest_adquirente`, `cod_endereco_dest`, `exportacao`; BCS `RoadMap/roadmap_pendentes.md` R19/R33a). LD12 has no table for it (grep of both DDLs: nothing).
  - Keys: SISJURI client number is numeric; Matter number is per client (preference `NUMCASOCLI`, BCS CasoCadastroFA :1090).

---

## 2. Field tables

Types: `S50` = VARCHAR2(50) etc. All LD12 rows also carry `ID_LICENCA` (always 1: DROP; Tenant = schema), `DATA/USUARIO_INCLUSAO/ALTERACAO` (audit: CORE as platform audit, not as fields), `ORIGEM_ALTERACAO` (sync loop flag: DROP), `EXTRADATA` S4000 (UI scratch: DROP), `CODIGO2` (second integration code, "RECNO": DROP).

### 2.1 Person (CAD_PESSOA) and Address (CAD_PESSOAENDERECO)

| LD12 | SISJURI | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| NOME | razao_social | S255 NN | Legal name | CORE |
| NOME_FANTASIA | nome_fantasia | S200 | Trade name; max length preference when ERP on (RN-146, default 20) | CORE (length limit DROP) |
| TIPO | tipo | S1 NN, F/J/E | Individual / Company / Foreign; drives mask and tax-id requirement | CORE |
| ESTRANGEIRO | - | S1 | Redundant with TIPO=E | DROP |
| CNPJCPF | cgc_cpf | S14 | Digits only in LD12; formatted in SISJURI. Required for F/J, not E | CORE |
| INSCRICAO_ESTADUAL / _MUNICIPAL | insc_estadual / - | S30 | State / municipal registration (municipal not synced) | CORE (municipal needed for NFS-e) |
| DBM, MANUTENCAO_DBM | set 'S' by sync | S1 NN | "DBM" = SISJURI contact module flag | DROP |
| EMAIL, TELEFONE, REDE_SOCIAL | - | S200/60/100 | Person-level contacts | CORE: contact points, REDE_SOCIAL a Social Profile (ADR-0035) |
| VIRTUAL | - | S1 NN | Placeholder person | DROP |
| Address: LOGRADOURO S300, NUMERO S10, COMPLEMENTO S60, BAIRRO S60, CEP S10, ID_PAIS/ESTADO/CIDADE, ID_TIPOLOGRADOURO, ID_CLASSIFICACAOBAIRRO | endereco, logradouro, numero, complemento, cep, bairro, paincodigo, estncodigo, cidncodigo | | Street required unless international address (MAN Pagador) | CORE (tipologradouro/classificacao CONF) |
| ENDERECO_INTERNACIONAL S4000, TELEFONE, CELULAR, FAX, EMAIL, OBSERVACAO | telefone, fax, email | | Free-form foreign address; the phone/mobile/fax/e-mail of this address | CORE: phone and e-mail contact points, FAX a phone of kind Fax (ADR-0035) |

### 2.2 Client (CAD_CLIENTE; RCR.CLIENTE)

| LD12 | SISJURI | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| **Identification** | | | | |
| ID_PESSOA | (inline) | S50 NN FK | Person behind the Client | CORE |
| CODIGO + LOJA (unique with licence) | cod_cliente | S50 NN / S50 | Business key; shop suffix. Temporary negative code until synced | CORE (code); LOJA CONF (branch model; see Q1) |
| COD_CLIENTE, CLIENTE_RAIZ, CODIGO_SIMPLIFICADO, CODIGO2 | cod_cliente | int / S50 | Numeric twin, root-client code, short code | DROP (derived) |
| TIPO_CLIENTE | clicsituacaocliente | S1 NN, S/P/E | Suspect / Prospect / Effective. Non-effective blocks Definitive Matters | CORE (stage), values CONF |
| CLIENTE_ESCRITORIO | = pref CLIENTEREPESCRITORIO | S1 NN | The firm itself as a Client | CONF (Tenant Setting) |
| SOMENTE_PAGADOR | - | S1 (DDL-BO) | Payer-only: hidden from Matter/timesheet pickers, exempt from required origination | CORE |
| CONFIDENCIAL | - | S1 | Confidential record | CORE |
| ID_SEGMENTO | id_ramoatividade | S50 | Business segment | CONF |
| ID_GRUPOEMPRESA | grencodigo | S50 | Corporate group | CONF |
| - | clicclassificacao, id_origem_prospeccao, id_origem_regiao (+ OBRIGAPROSPECCAO/OBRIGAREGIAO flags), profissional, clientesap, gera_cliente, pctcnumeroconta/_inter (accounting accounts), escr_originador, isento_anuidade | BCS ClienteDM | SISJURI-only, not synced | CF candidates (classification, prospecting origin, annuity exemption); accounts and SAP flags DROP unless accounting module needs them |
| **Contacts / address** | | | | |
| ID_PESSOAENDERECO_PRINCIPAL | end_padrao | S50 FK | Main address (= default payer in SISJURI) | CORE |
| CAD_CLIENTE_CONTATO (child) | - | | Contacts (person + address + notes) | CORE |
| **Status / lifecycle** | | | | |
| SITUACAO | clicsituacao | S1 NN, A/E | In progress / Closed. Closed blocks new and edited Matters | CORE |
| SITUACAO_CADASTRO | clicsituacaocadastro | S1 NN, P/D | Provisional / Definitive (back-office hand-off). DDL default 'D' though docs say new = 'P' | DROP as such (replace by approval/ownership state, see Q2) |
| DATA_ABERTURA NN, DATA_ENCERRAMENTO | cliddataabertura, cliddataencerramento | timestamptz | Opening/closing; closing needs opening, not in future (RN-150) | CORE |
| NOVOS_CASOS | criacasonovo | S1 NN | Allows new Matters | CORE |
| ABERTURA_AUTOMATICA_CASO S/N/M, TIPO_ABERTURA_AUTOMATICA_CASO P/C, ENCERRAMENTO_AUTOMATICO_CASO | corporativo (S/M/N), enc_automatico_caso | S1 NN | Auto-open Matter from a Dossier (provisional or linked to a contract); auto-close | CONF (Automation settings per Client) |
| - | data_definitivo | | Date it became Definitive (SISJURI sets when D) | DROP |
| **Defaults inherited by new Matters** | | | | |
| ID_PROFISSIONAL_RESP | socio_responsavel | S50 NN | Responsible partner; list = active partners/reviewers | CORE |
| ID_MOEDA | `codigo` (uncertain) | S50 NN | Billing Currency | CORE |
| ID_IDIOMARELATORIO NN, ID_IDIOMACARTA NN | clicidiomrelat (feeds both in sync) | S50 | Report / dunning-letter language | CORE |
| ID_TABELASERVICO | - (sync writes null) | S50 | Default service table | CORE |
| ID_ESCRITORIO (DDL-BO) | orgncodig | S50 | Billing office | CORE |
| **Billing** (DDL-BO, from SISJURI sync) | | | | |
| ID_TABHONOR | tabela_padrao | S50 | Default fee table | CORE |
| ID_FORMA_PAGAMENTO | forma_pgto | S50 | Payment method (default from pref FORMAPGTOPADRAO) | CONF |
| ID_CONTACORRENTE | ctancodig | S50 | Receiving bank account | CORE |
| ID_TIPO_FECHAMENTO | codigo_fechamento | S50 | Billing-period closing type | CONF |
| ID_TIPORELATORIO | cod_rel | S50 | Invoice report template | CONF |
| ID_RESP_COBRANCA, ID_PROFISSIONAL_COBRANCA | resp_cobranca | S50 | Collections owner (two columns, same source) | CORE (one column) |
| GROSS_UP_HONORARIOS, PERCENTUAL_GROSS_UP N(5,2), ID_GROSSUP | tipo_grossup_h, perc_grossup_h | | Fee gross-up (tax grossed into fees) | CORE (needs Domain Expert) |
| DESCONTO_PADRAO N(5,2) | desconto | | Default discount % | CORE |
| AGRUPAR_FATURAS, IMPRIMIR_DESPESAS_DISCRIM, ENVIAR_FATURAS_EMAIL, REQUER_APROVACAO_PARCELAS | clicfaturasagrupadas, padraodesp_agrupa_discr (D/A), enviaemail, aprovar_parcelas | S1 | Invoice presentation and approval flags | CONF |
| MINUTA_OBRIGATORIA, PRAZO_APROVACAO_MINUTA | - | S1 / N10 | Draft invoice mandatory; approval deadline days | CONF |
| DIAS_VENCIMENTO_MES S100, DIAS_VENCIMENTO_SEMANA S50, DIAS_APOS_EMISSAO N3, APENAS_DIAS_UTEIS | - | | Due-date rule (month days / weekdays / days after issue / business days only) | CORE |
| UTILIZA_EBILLING, ID_EBILLINGEMPRESA | utilebilling, id_empresa | S1 NN / S50 | E-billing; company required when on | CONF |
| - | clicnfdespesa, acrescishonor, cartacobrancaunificada, grossup_desp_trib, txadm_desp_trib, cod_relcartacob | BCS | SISJURI-only billing flags | CF/DROP pending Domain Expert |
| **Free text** | | | | |
| OBSERVACAO_CAD CLOB; OBSERVACAO_FATURAMENTO S4000 | obscad; observacao | | Registration note; billing note. BO makes note required when Definitive | CORE |

Client children: CAD_CLIENTEPART (`ID_TIPOORIGINACAO` NN, `TIPO` I/E, `ID_PESSOA` NN, `PARTICIPACAO` NN 0.01-100, `DATA_INICIAL/FINAL`, BO `PERIODO_INICIAL/FINAL` S7): origination, CORE with the origination-type rules in 3.1.

### 2.3 Payer (CAD_CLIENTEPAGADOR; SISJURI RCR.ENDERECO)

| LD12 | Type, req | Meaning / rule | Class |
|---|---|---|---|
| ID_CLIENTE NN, ID_PESSOA_PAGADOR NN (payer tax id lives on the Person), ID_PESSOAEND_CONTATO NN (contact + billing address) | S50 | Who is billed and where | CORE |
| PADRAO_CLIENTE S1 NN | | Exactly one main payer per Client (RN-165); assigned to new Matters | CORE |
| SITUACAO S1 NN, A/I/P | | Active/Inactive/Provisional | CORE |
| CODIGO_PAGADOR, OBSERVACAO S4000 | | Payer code, note | CORE (note) / DROP (code) |
| SISJURI-only on RCR.ENDERECO: `regime_ibscbs` (R/S/H/N), `rad` (S/N) | | IBS/CBS regime of payer; RAD only if regime R or H (BCS Scripts :697-740) | CORE for tax reform (Regulation Reference) |

### 2.4 Matter (CAD_CASO; RCR.PASTA)

| LD12 | SISJURI | Type, req | Meaning / rule | Class |
|---|---|---|---|---|
| **Identification** | | | | |
| ID_CLIENTE | cod_cliente | S50 NN | Owner Client | CORE |
| CODIGO (unique with COD_CLIENTE) | pasta | S50 NN | Matter number, per client when `NUMCASOCLI`=S | CORE |
| ASSUNTO | titulo | S200 NN | Title; unique per Client, case-insensitive (RN-136) | CORE (name "Subject" clashes with Dossier, see Q8) |
| COD_CASO, COD_CLIENTE (S50), CODIGO_SIMPLIFICADO, CODIGO_SEGMENTO, CODIGO2 | pasta | | Duplicates of keys | DROP |
| ID_CASO_MAE | pastamaefilho | S50 | Parent Matter | CORE |
| ID_SEGMENTO | - | S50 | Segment-template Matter; passes office, area, responsible, reviewer, fee table, discount, currency, copies origination; fields then locked | CF/CONF (see Q9) |
| CONTRATO S1 NN, TIPO_CONTRATO (C/A/P), ID_CONTRATO (self FK) | contrato, pastamaefilho | | Matter marks itself as a contract umbrella; grouping type | DROP as flags: becomes Billing Arrangement membership (ADR-0045) |
| OBSERVACAO_CADASTRO S4000, CAD_CASO_OBSERVACAO (BO list, type A/C/F) | obscad | | Notes | CORE |
| **Classification** | | | | |
| ID_AREAJURIDICA, ID_SUBAREAJURIDICA | id_area, id_subarea | S50 | Practice area/subarea (subarea filtered by area) | CONF |
| ID_ESCRITORIO | escritorio | S50 | Responsible office. Required if Definitive (BO) | CORE |
| ORIGEM S1 NN (CP/J/F) | - | | Where opened: provisional screen, legal, billing | DROP (audit via Automation source) |
| - | id_tipoassunto, id_tema (EXIGE_TEMA), indicacao, id_origem_prospeccao, regulat, crosseling, produto | BCS CasoDM | SISJURI-only classification | CF candidates |
| **People** | | | | |
| ID_PROFISSIONAL_RESP (NN in UI) | socio_responsavel | S50 | Responsible partner | CORE |
| ID_PROFISSIONAL_SOLIC | nome (sic) | S50 | Requester (required if Definitive, BO) | CORE |
| ID_PROFISSIONAL_REVISOR | revisor, default socio_responsavel | S50 | Time reviewer; required if Definitive (BO) | CORE |
| ID_PROFISSIONAL_ORIGINADOR | pascoriginador | S50 | Originator | CORE |
| **Billing** | | | | |
| ID_CLIENTEPAGADOR | cod_endereco (+ multi-payer table) | S50 NN (NULL in BO) | Matter payer; defaults to Client main payer | CORE (but see Q5: split payers) |
| ID_MOEDA, ID_IDIOMARELATORIO NN, ID_IDIOMACARTA, ID_IDIOMA_LANCAMENTO | moeda, idioma, idioma_carta_cob | S50 | Currency and 3 languages, inherited from Client | CORE (entry language CF) |
| ID_TIPOCOBRANCA | id_tipohonorario | S50 | Fee arrangement type | CONF |
| ID_TABELASERVICO; ID_TABELAHONORARIO | tabccodigo; tabela | S50 | Service table; fee table | CORE |
| COBRAR_DESPESAS, COBRAR_TABELADO S1 NN default S | despesas=3 -> N; cobrartabelado=2 -> N | | Expenses / tariffed services billable | CORE |
| PERCENTUAL_DESCONTO N(17,2) | - | | -99..100 (negative = surcharge) | CORE |
| APROVAR_PARCELAS | aprovar_parcelas | S1 | Instalments need approval | CONF |
| EXITO S1 (DDL-BO) + CAD_CASO_CONDICAOEXITO | exito | | Success-fee flag and conditions (5 shapes: %; % + value range; % + year range; % + cap; fixed value + correction) | CORE |
| COBRAVEL, PLANO_DEFINIDO (DDL-BO) | - | S1 | Billable; plan defined (meaning unclear) | Q10 |
| OBSERVACAO_FATURAMENTO CLOB, REDACAO CLOB | observacao, redacao | | Billing note; invoice narrative | CORE |
| PERCENTUAL_ALOCACAO | - | number | Allocation % to professionals | DROP (unclear) |
| SISJURI-only: limite de hora (moeda, valor, saldo inicial, limite fatura: all-or-none), tp_valor_hora/valor_hora, previsao_faturamento/inicio/termino, nbs, id_prestacao, fundos, grossup | | BCS CasoCadastroFA :470-480 | Hour caps, forecasts | CF candidates; NBS is fiscal CORE |
| **Status / lifecycle** | | | | |
| SITUACAO_JURIDICA S1 NN, A/E | situacao (E -> E, AD/AT -> A) | | In progress / Closed | CORE |
| BLOQUEIA_TIMESHEET / _DESPESA / _TABELADO S1 NN | situacao AD / AT / (never) | | Posting blocks; independent of close/inactive | CORE |
| DATA_ABERTURA NN, DATA_ENCERRAMENTO | data_abertura, data_encerramento | | Closing >= opening, not future (RN-150) | CORE |
| MOTIVO_ENCERRAMENTO S2000, ID_PROFISSIONAL_ENCERRAMENTO, USUARIO_ENCERRAMENTO | motivo_encerramento, advg_enc_caso | | Close reason/who | CORE |
| DATA_REABERTURA, MOTIVO_REABERTURA S2000, ID_PROFISSIONAL_REABERTURA, USUARIO_REABERTURA | motivo_reabertura, advg_reabertura, data_reabertura | | Reopen audit | CORE (as status history) |
| CADASTRO_ATIVO (DDL-BO), DATA_INATIVO, USUARIO_INATIVACAO | - | S1 | Inactive: hidden from pickers only | CORE |
| SITUACAO_CADASTRO S1 default P | pascsituacaocadastro | | Provisional / Definitive | DROP as such (Q2) |
| CONFIDENCIAL | - | S1 | Confidential | CORE |
| **Child** | | | | |
| CAD_CASOPART | participacao | | Origination: person, %, type (`ID_TIPOORIGINACAO`), dates; unique (Matter, type, person) | CORE |
| CAD_CASO_HIST | - | | Monthly timeline (office, area, responsible, tables) auto-generated | DROP table, replace by effective-dated history (Q11) |
| CAD_CASO_PARCELAS | - | | Fixed-fee instalments | out of scope (Billing) |

---

## 3. Business rules

Status in RULES: active unless noted. "Std" = standard product rule; "Cond" = Condition/Layout rule the Tenant configures; "Drop" = legacy behaviour to drop. LD12 turns rules on/off per profile (`SIS_PERFIL_RULE`), so many are already configurable.

### 3.1 Client

| Rule | Trigger | Effect | Verdict |
|---|---|---|---|
| RN-134 CadastroDefinitivo | C/U/D (Client and Matter) | Definitive record cannot be edited or deleted in LD12; exceptions: legal-origin Matters, auto-close Clients, parent/contract-only edits | Drop in single-product (no back-office hand-off); keep idea as "locked by Tenant policy" Cond |
| RN-143 ClienteAtualizaCasosProvisorios | U Client (responsible, currency, 2 languages) | Cascades to provisional Matters only; suspends 3 origination rules during bulk update | Std (opt-in "propagate defaults to open Matters"); the Provisional criterion needs redefinition |
| RN-144 ClienteComPagador | D | Cannot delete Client with payers | Std (generic referential protection) |
| RN-146 ClienteNomeFantasia (BUG: Int32.Parse before integration check) | C, only with ERP on | Max trade-name length (default 20) | Drop (ERP constraint) |
| RN-150 DataAberturaDataEncerramento | C/U | Closing needs opening, opening <= closing, closing not future | Std |
| RN-162 OriginacaoObrigatoria; RN-168 PercentualSomaOriginacao (full-table debug load); RN-166 ParticipacaoExclusividadeSocio; RN-151 DataInicialDataFinal | C/U Client, Matter | Mandatory origination types present (payer-only exempt); per-type sum equals configured total; partner-only types; final date needs initial and initial < final | Std, driven by Origination Type configuration |
| RN-165 PagadorPrincipal | C/U/D payer | Exactly one main payer: first becomes main; mark one, others cleared; delete main promotes another | Std |
| RN-163 PagadorCasoEmAndamento; RN-164 PagadorClienteDefinitivo | D payer; C/U/D payer | Block delete while open Matter uses it; block payer edits when Client Definitive | Std (first); second Drop |
| BLOQUEIA_CLIENTE_CNPJ_CPF_DUPLICADO | C | Duplicate tax id blocks (S) or not (N) | Std + Tenant Setting. SISJURI has 3 levels (VALIDACPFCNPJ N/A/B: off, warn, block, also validates check digits; ClienteFA :326-375). Note: with shared Person, a duplicate is a reuse, not an error |
| ClienteRazaoSocialDuplicada (not deployed; UI shows warning only) | C/U | Same name warning; code would block PJ duplicates | Std warning; Q4 |
| PessoaDuplicada, DeletaPessoaRelacionamento | | Both attributes commented out; second would delete the whole Person on role removal | Drop |
| Delete cascades (MAN Cliente "Efeito de excluir") | D | Blocked by Matters/contracts; origination deleted with Client; orphan Person deleted | Std for blocks; orphan-Person delete = decide |
| SISJURI: closing a Client inactivates all its payer addresses | U (ClienteFA :409-440) | Confirmation then `endcsituacao='I'` | Std candidate |
| SISJURI: Definitive Client requires office and bank account | U (ClienteFA :378-385) | Message "check Escritório and Conta Corrente" | Cond |
| SISJURI: `PRTCPADRAOCLIENTE` change asks to update all Client Matters (ClienteFA :494) | U | Bulk propagate | Std (see RN-143) |
| Payer auto-creation (INTEGRACAO_PROTHEUS=S): main address and a main payer from the Client's own Person at save | C | Seeds first payer | Std (always create default payer) |
| Payer in BO Billing Rule: PERC_DIVISAO must be 100 (RN-169 PercentualSomaPagador, BUG: should sum) | C/U | One payer only | Drop; implement sum = 100 |

### 3.2 Matter

| Rule | Trigger | Effect | Verdict |
|---|---|---|---|
| RN-145 ClienteEncerrado; RN-147 ClienteNovosCasos | C/U Matter | Closed Client or "no new Matters" blocks save, including edits of existing Matters (read-only) | Std for create; edit-blocking is surprising: Q6 |
| RN-148 ClienteProspectSuspectCasoDefinitivo | C/U | Matter cannot be Definitive while Client not Effective | Redefine: "no billing for non-effective Client" Cond. SISJURI instead blocks Definitive Matter when **Client is Provisional** (CasoCadastroFA :412): a different rule |
| RN-136 CasoAssuntoDuplicado | C/U | Unique title per Client, case-insensitive; exception when only contract link changes. Client-side search shows "similar subject" warning | Std |
| RN-139 CasoEncerrado | C/U/D of postings | No time/expense/tariffed entries after close date + `QTD_DIAS_ENCERRAMENTO_CASO` days (default 0) | Std + Tenant Setting |
| RN-137 CasoBloqueado | postings | Per-type block flags | Std |
| RN-044 GerarHistoricoCaso; RN-057 ValidaLinhaDoTempo (BUG: copy reports professional field names) | C/U | Monthly timeline of office, area, responsible, tables; continuity 1900-01 to 9999-12 | Drop; use effective-dated history |
| RN-034 / RN-033 CondicaoExito | C/U child | Success conditions only when `EXITO`=S; required fields per condition shape | Std |
| RN-142 CasoParticipacaoPrazoDataOriginacao (does `Save()` during validation; N+1) | C/U child | Default initial date = opening; final = initial + type validity | Std |
| RN-072 AssuntoNovoCaso | C/U Dossier | Auto-creates Matter, origination copy, missing mandatory origination, and provisional fee contract; requires main payer | Automation (Tenant-configured) |
| AssuntoCaso | U/D Dossier | Auto-close/reopen Matter when its last Dossier closes (Client auto-close flag, legal origin, Definitive, contract) | Automation |
| EnvolvidoAtualizaCasoAssunto | Dossier parties C/U/D | Rebuilds Matter title from a profile JSON of fields | Automation / Formula |
| CasoFaturamentoSituacao / CasoFaturaSituacao | postings | No postings dated before last issued pre-bill/invoice cut-off, parent Matter included | Std (billing module) |
| TabeladoServicoCaso | tariffed entry | Matter needs a service table | Std |
| ValidaCasoEmJuncao (self-collides on update) | C/U | One allocation junction per Matter | Management reporting (Junção de Alocação is not a billing grouping, `billing-arrangements-research.md` §5) |
| Assign defaults at save: payer = Client main payer; report language from Client else error (BO) | C | | Std |
| Matter number rules: negative numbers rejected (CasoCadastroFA :367); regenerated if duplicate | C | | Std (numbering) |
| SISJURI: gross-up type PC needs percentage; expense-close confirm if expenses exist; hour-limit fields all-or-none; Matter blocked while a pre-bill exists (delete it first); `EXIGE_TEMA` | U | CasoCadastroFA :376-540 | Cond (hour cap and theme), Std (pre-bill lock) |
| SISJURI: deleting a Matter with mandatory originations asks to purge them | D | CasoCadastroFA :1285 | Std |

---

## 4. Lifecycle and numbering

- **Client:** Type (S/P/E, commercial stage) x Situation (A/E) x Registration (P/D). New in LD12 = P with temporary negative code; SISJURI screen defaults to D (ClienteFA ~:240-250). `NOVOS_CASOS` and `SOMENTE_PAGADOR` are separate switches. Payer: A/I/P.
- **Matter:** Legal situation A/E (reopen clears close data, requires reopen reason; close fills date, requires reason; MAN Caso "Encerramento e reabertura") x Registration P/D x Active (BO) x three posting blocks. Matter **opened from a Dossier** gets origin J and is Provisional; from Cadastro screen is always Provisional; Definitive only from back-office screen or SISJURI.
- **SISJURI Matter situation** is one code: A, AD (time blocked), AT (expense blocked), E (closed). LD12 splits it.
- **Dossier** (JUR_ASSUNTO): `SITUACAO` A/E/C (in progress / closed / cancelled), out of scope here.
- **Numbering:** SISJURI assigns numbers via `SSJR.CAD_FN_NUMERACAOCLI` / `CAD_FN_NUMERACAOCASO(cod_cliente)` (source not in repos); client numbering can be structured in blocks: pref `UTILNUMESTRUTCLIENTE`=S, block size `INTRNUMESTRUTCLIENTE` (default 100); group = multiples of block size (ClienteFA :182-220). Matter number per client or global: pref `NUMCASOCLI`. LD12: `TAMANHO_CODIGO_CLIENTE` (6, excl. shop), `CASO_CLIRAIZ`, `PESQUISA_CLIENTE_SIMPLIFICADA`. Back-office L: code typed by user (BO Matter) (MAN Caso).
- **Optional Matter code composition** from segment (`CODIGO_SEGMENTO`) (DDL comment ~:6910).

## 5. Preferences that change Client/Matter behaviour

| Preference | Effect |
|---|---|
| LD_BACKOFFICE (S/P/L) | Which screens exist (Cadastro vs BackOffice variant), who owns the record, who assigns codes. Disappears in new platform |
| INTEGRACAO_PROTHEUS | Auto main address + payer on Client create, payer cascade delete, tax-id validation, trade-name limit, search by root client |
| BLOQUEIA_CLIENTE_CNPJ_CPF_DUPLICADO; SISJURI VALIDACPFCNPJ (N/A/B) | Duplicate / invalid tax id |
| SUGERIR_CAMPOS_MASHUP, MASHUP_API_KEY/_USER/_PASSWORD | Prefill name from tax id and address from postcode (external service) |
| TAMANHO_MAX_NOME_FANTASIA (20), TAMANHO_CODIGO_CLIENTE (6) | Length limits |
| PESQUISA_CLIENTE_SIMPLIFICADA, CASO_CLIRAIZ | Search by root client / code + shop |
| SUGERIR_CAMPOS_CADASTRO_CASO | Which Client fields a new Matter copies (default responsible, currency, service table, 2 languages) |
| QTD_DIAS_ENCERRAMENTO_CASO (0) | Grace days for postings on closed Matter |
| CLIENTE_TEMPOCOMP, CASO_FERIAS | Leave Client/Matter used for holiday time |
| CLIENTEREPESCRITORIO (SISJURI) | Which Client is the firm itself |
| FORMAPGTOPADRAO, CONTACONTOBRIGATORIA, INTCONTABIL, MASCARACAMPOSPESSOAIS, NUMCASOCLI, UTILNUMESTRUTCLIENTE, INTRNUMESTRUTCLIENTE, PRTCPADRAOCLIENTE, HABILITAPRODUTOSCASO, REVISORPORAREA, VINCMOEDAIDIOMA, REPLICARRAZAOPORCNPJ, PERMISSAOGRUPOECM, RANGECASOSECM, INTEGRACAOWEBDESK (SISJURI) | Defaults, mandatory accounting account, masking of personal fields, numbering, product box on Matter, reviewer by area, currency tied to language, name replication by tax id, ECM folder creation |
| Rules per profile (`SIS_PERFIL_RULE`) | Any rule in section 3 can be disabled per profile; some opt-in |

---

## 6. Open questions for the Domain Expert

1. **Shop (LOJA) / root client**: keep a branch model on Client, or use Person + corporate group? Several Clients per Person is the LD12 way to model branches; deleting or renaming propagates to all.
2. **Provisional/Definitive**: only exists to hand records to the back-office. In one product, what replaces it: approval workflow, "complete" flag, or nothing? RN-134 (lock) and RN-148 (Prospect blocks Definitive) both depend on it, and SISJURI's variant ("Provisional Client blocks Definitive Matter") differs from LD12's.
3. Should Matter edits be blocked while the Client is closed or has "new Matters = No" (RN-145/147 today)? Legacy blocks edits of existing Matters, which looks like a side effect.
4. Same name or same tax id on a second Client: warn or block? Today name = warning, tax id = Tenant choice; SISJURI had three levels; the not-deployed ClienteRazaoSocialDuplicada would have blocked.
5. **Payers per Matter**: LD12 has one payer per Matter; SISJURI has a percentage split (CAD_MULTIPAYER_PASTA) and the BO Billing Rule has one 100% payer (bug). Which model for the golden module? Do tax-reform fields (regime, RAD, recipient, export) belong to Payer or to the Matter/payer line?
6. **Origination**: is it per Client and per Matter with copy, or inherited? Which Origination Type rules (mandatory, sum, partner-only, validity) are defaults and which Tenant configuration?
7. Gross-up (type, %), default discount, closing type and "billing rules" per Client: which survive, and are the SISJURI-only flags (`clicnfdespesa`, `acrescishonor`, `cartacobrancaunificada`, tax admin rates) still in use?
8. **Naming**: LD12 "Assunto" on Matter (title) vs Dossier (Assunto): propose Matter `Title`. Propose glossary entries: **Person**, **Payer**, **Origination**, **Billing Rule**, **Contract** (fee contract, not legal contract).
9. **Segment-template Matter**, parent Matter and contract Matter (3 self-links, none asked by either wizard; MAN Anexo C): are all three needed? Is "contract" a Matter flag (as today) or a first-class Contract? Is the segment a classification or a template?
10. Meaning of `COBRAVEL`, `PLANO_DEFINIDO`, `PERCENTUAL_ALOCACAO`, `ORIGEM`, `CODIGO_SEGMENTO` on Matter (no comment in DDL); and `TIPO_CONTRATO` values C/A/P (sync uses P for "standard parent" but DDL comment lists C/A only).
11. **Matter history** (RN-044/057): is the monthly timeline needed for reports, or can effective-dated change history replace it?
12. Which grace-days default for postings on closed Matters (legacy 0)? Are posting blocks and `Active` both needed?
13. Unclear in DDL: `CAD_CLIENTE.CODIGO` used as RCR currency code in the sync (`x.codigo = :new.codigo` for currency); SISJURI table DDL is not in the repos. Confirm column semantics on a real reference database.
14. SISJURI currently auto-creates a 100% payer line on new Matters through an undocumented database trigger (RoadMap pendentes R33a "achado"). Confirm the intended rule.
15. Should deleting a Client delete its orphaned Person? LD12 does; a similar rule exists but is disabled for other roles.

*Uncertainties:* SISJURI column semantics beyond the sync and BCS field lists; SISJURI Definitive/Provisional radio index mapping (ItemIndex=1 assumed D); whether the 28 disabled and 3 undeployed rules affect any customer (RULES "Regras opcionais").
