# LegalDesk terminology: pt-BR / en (North America) / es (South America)

The wording for UI text, docs and Feature Guides in the three languages (ADR-0008). `GLOSSARY.md` defines the concepts; this file says how each language names them. Researched 2026-11-28; the Domain Expert reviews the pt-BR column. Input: `GLOSSARY.md` (58 defined terms; the 56th bold line is part of the Legacy Solution definition). Decisions on English canonical terms are in §5.

**Legacy source keys** (all under `/mnt/e/Projetos/_trunk/LegalDesk/.ia/`):
CAD = `manual-cadastros/index.html`, ADV = `manual-advogado/index.html` (Despesa, Timesheet, Tabelado), FIN = `manual-financeiro/index.html` (this is the Caixinha manual), GER = `manual-gerencial/index.html`, REG = `manual-regras/index.html`, RUL = `rules.md`, BKO = `BackOffice/*.md` (new pré-fatura), CFG = `configurador-tela/README.md`.
`manual-telas/` and `manual-caixinha/` do not exist. The Caixinha content is in FIN.

**Caution on the legacy manuals:** their running prose is in European Portuguese (*ecrã, utilizador, registo, contacto, telemóvel, partilhada, controlo*). Those words are **not** LegalDesk 12 vocabulary and must not reach pt-BR UI text. Only the quoted screen labels (field names, «values», buttons) count as evidence. Where the screen says *Usuário*, *Contato* or *Celular*, use those words.

"—" in the pt-BR column means the term does not appear in the legacy screens (it is internal to the programme). The pt-BR shown there is a proposal.

---

## 1. Glossary terms

### Product and programme (internal; mostly team and docs vocabulary)

| English (canonical) | pt-BR | es (South America) | Notes |
|---|---|---|---|
| LegalDesk | LegalDesk | LegalDesk | Brand; never translate. |
| SISJURI v11 | SISJURI v11 | SISJURI v11 | Brand. |
| LegalDesk 12 | LegalDesk 12 | LegalDesk 12 | Brand. |
| Development Partner | — Parceiro de desenvolvimento | Socio de desarrollo | es: avoid *partner* untranslated. *Socio* is fine here, but it clashes with the law-firm sense of *socio*; *Proveedor de desarrollo* is an alternative. |
| Legacy Solution | — Solução legada | Solución heredada | es: *heredada* is the usual software term in LatAm. *Legada* is also understood. |
| Pilot Customer | — Cliente piloto | Cliente piloto | |
| Cutover | — Virada | Paso a producción (*cutover*) | pt-BR IT jargon *virada*. es: *cutover* is often kept in English in IT projects. |
| Wave | — Onda | Ola | |
| Readiness Scan | — Varredura de prontidão | Análisis de preparación | |
| Pre-load | — Pré-carga | Precarga | |
| Migration Report | — Relatório de migração | Informe de migración | Shown to Tenant Admins (Administração › Relatório de migração). |
| Delta | — Delta | Delta | |
| Hypercare | — Hypercare | Hypercare (soporte intensivo) | Kept in English in all three languages (common usage in TOTVS and SAP projects). |
| Domain Expert | — Especialista de domínio | Experto de dominio | |
| Spec | — Spec (especificação) | Especificación | |
| Acceptance Example | — Exemplo de aceite | Ejemplo de aceptación | pt-BR *aceite* is the Brazilian IT usage, as in "critério de aceite". |
| Capability | — Capacidade | Capacidad | BKO already says "chaves de capacidade". |
| Rule Catalogue | Catálogo de regras (RUL calls them "Regras de Negócio") | Catálogo de reglas | en-US spelling is *Catalog*. See §5. |
| Suspect | — Suspeita | Sospecha | Do not confuse with the client stage «Suspect» (CAD). |
| Intentional Divergence | — Divergência intencional | Divergencia intencional | |
| Regulation Reference | — Referência regulatória | Referencia normativa | es: *normativa* is the usual LatAm word for a body of rules. |
| Parity Run | — Execução de paridade | Ejecución de paridad | |

### Assistance

| English | pt-BR | es | Notes |
|---|---|---|---|
| Feature | Tela / funcionalidade (CAD: "tela") | Pantalla / funcionalidad | LD12 users say **tela** for what they open. Use *tela* in UI text and keep *Feature* as the internal term. |
| Feature Guide | — Guia da tela | Guía de la pantalla | |
| Guided Tour | — Tour guiado | Recorrido guiado | es: *tour guiado* is also common in SaaS. |
| Help Assistant | — Assistente de ajuda | Asistente de ayuda | In LD12, *Assistente* means the step-by-step form wizard (CAD, Terminologia). Always write the full *Assistente de ajuda*. |
| Setup Checklist | — Lista de configuração inicial | Lista de configuración inicial | |
| Help Reference | — Referência | Referencia | UI tab name in the help panel. In docs, write *Referência da ajuda* / *Referencia de la ayuda* when it could be confused with the developer-only Regulation Reference. |
| Rule Note | — Nota de regra | Nota normativa | Always shown with its sources and "Regras vigentes em {data}" / "Rules as of {date}" / "Normas vigentes al {fecha}". |

### Operations

| English | pt-BR | es | Notes |
|---|---|---|---|
| Tenant Admin | — Administração do escritório | Administración del estudio | |
| Operations Console | — Console de operações | Consola de operaciones | es: *consola* (LatAm and Spain). |
| Export | Exportação (LD12 button «Exportar») | Exportación | Page: Minhas exportações / My exports / Mis exportaciones. States: Na fila, Gerando, Pronta, Falhou, Cancelada, Expirada / Queued, Running, Ready, Failed, Canceled, Expired / En cola, Generando, Lista, Falló, Cancelada, Vencida. Action Baixar / Download / Descargar (ADR-0048). |
| Notification | Notificação (the bell: «Notificações») | Notificación | en "Notifications"; page Preferências de notificação / Notification preferences / Preferencias de notificación; choices «No sino» / "In the bell" / «En la campana» and «Por e-mail» / "By email" / «Por correo» (ADR-0047 §10). |
| Release Ring | — Anel de liberação | Anillo de lanzamiento | |
| Profile | Perfil (LD12 «Perfil», "Perfil do usuário") | Perfil | **en UI: Role.** North American practice-management and billing software calls these *roles* ("Roles & permissions", "user roles"). The glossary term stays *Profile* in code and docs, because *role* already means what a Person is to the Tenant. Built-in names (Tenant data, pt-BR): Administrador, Sócio revisor, Advogado, Paralegal, Estagiário, Secretariado, Faturista, Somente consulta, Administrador de faturamento (en: Billing administrator; es: Administrador de facturación), Administrador financeiro (en: Finance administrator; es: Administrador financiero), Coordenador (en: Supervising attorney; es: Coordinador; LD12 firms' usual team-lead profile, also called Supervisor), Gerente jurídico (en: Practice group leader; es: Gerente jurídico; "Gerente" alone reads as finance). |
| Active Profile | — Perfil ativo (LD12 asks which profile to use at sign-in) | Perfil activo | en UI: "Acting as" in the switcher, "Switch role". |
| Permission | — Permissão | Permiso | Exemptions read "Pode lançar em caso encerrado" / "May record time in a closed matter" / "Puede registrar en un asunto cerrado". |
| Workflow Template | — Modelo de operação (not *Modelo de fluxo de trabalho*, which REG:4949 uses for task automation, an Automation) | Modelo de operación | en UI: *Workflow template*, never "workflow" alone. First two: Faturamento centralizado (en: Centralized billing; es: Facturación centralizada) and Escritório enxuto (en: Small firm, the North American "solo and small firm" term; es: Estudio pequeño). ADR-0059. |

### Parties and configuration

| English | pt-BR | es | Notes |
|---|---|---|---|
| Tenant | Escritório (LD12 internally calls it «Licença», CAD) | Estudio jurídico | User-facing text: **escritório** / **estudio**. es alternatives: *firma* (Colombia, Chile), *despacho* (Mexico and Spain; avoid), *bufete* (Spain; avoid). Inside the platform *Escritório* is also a field (a branch office), so use *escritório* for Tenant only in prose. |
| Client | Cliente (CAD) | Cliente | |
| User | Usuário (CAD «Usuário», "Configurações do Usuário") | Usuario | LD12 also has **Profissional**, a person on staff who need not be a User. Keep the distinction. |
| Professional | Profissional (CAD «Profissional»; SISJURI v11 «Advogado») | Profesional | **en UI: Timekeeper.** North American billing systems and the LEDES e-billing standard call everyone whose time is recorded a *timekeeper* (LEDES `TIMEKEEPER_ID`, `TIMEKEEPER_CLASSIFICATION`; Elite 3E sets up timekeepers before clients and matters). The glossary term stays *Professional* in code and docs. Not *lawyer*: paralegals and interns are Professionals too. |
| Category | Categoria (CAD «Categoria»; SISJURI v11 «Categoria do advogado») | Categoría | **en UI: Classification**, after LEDES's timekeeper classification. Tenants name their own Categories; an E-billing Mapping turns each into a LOC 2014 Timekeeper Classification (`PARTNR`, `ASSOC`, `OFCOUN`, `PARALG`…). The former 1998B codes PT/AS/OC/LA/OT are written only for vendors that ask (`docs/legacy/ledes-formats.md` §5.2). |
| Professional Period | — Período do profissional (LD12 keeps it as «Histórico» by month) | Período del profesional | en UI: "Effective from" (month) on the editor, "History" for the list of periods. |
| Contact Point | — Meio de contato | Medio de contacto | ADR-0035. Users rarely see the umbrella word: screens say *Endereços*, *E-mails*, *Telefones*, *Redes sociais*. LD12 kept them on the address row (*Telefone*, *Celular*, *Fax*, *E-mail*). |
| Social Profile | Rede social (LD12 party screen and CAD_PESSOA.REDE_SOCIAL) | Red social | en UI: "Social profile"; networks keep their brand names (LinkedIn, Instagram, X). |
| Other Name | — Outro nome (kinds *Nome anterior* / *Também conhecido como*) | Otro nombre (*Nombre anterior* / *También conocido como*) | en UI: "Other names" (*Former name* / *Also known as*, a.k.a.). Never *nome social*, a distinct legal concept in Brazil. |
| Invoice Contact | Contato (LD12 Pagador wizard, "Contato existente", `DefaultClientePagadorView.cs:63`) → **Contato de faturamento** | Contacto de facturación | **en UI: Billing contact**, the usual North American term. The printed form is *A/C* (pt-BR), *Attn:* (en), *At.:* (es). |
| Client Contact | Contato (CAD «Contatos» on the Client) | Contacto | en UI: "Contact" on the Client screen. |
| Tenant Setting | Preferência (CAD "Preferência do sistema") | Preferencia / configuración | pt-BR UI can keep **Preferência**, which LD12 users know. The glossary avoids the word only in code. |
| Custom Field | Campo customizado (seen once in the repo) / Campo adicional | Campo personalizado | es: *personalizado* is the standard. Avoid *customizado* in es. |
| Custom Record | Tabela customizada (RUL, REG) | Registro personalizado / tabla personalizada | |
| Layout | Configurador de Tela → "tela configurada" (CFG) | Diseño de pantalla | en: Salesforce's *page layout* is the familiar North American usage. |
| Condition | Condição (REG; "Regras por Perfil") | Condición | |
| Formula | Fórmula | Fórmula | |
| Automation | — Automação (LD12 has *Gatilho* in RUL and *Workflow* via Fluig) | Automatización | North America: Clio calls these "automated workflows". |

### Home Dashboard (ADR-0040)

| English | pt-BR | es | Notes |
|---|---|---|---|
| Home Dashboard | Área de trabalho (GER: "Área de Trabalho" is the widget panel of the Página Inicial; button "Configurações da Área de Trabalho") | Panel de inicio | Sidebar entry stays **Início** / **Home** / **Inicio**. Avoid *Dashboard* in pt-BR UI: LD12 users know "Gerencial › Dashboard" as the managerial APEX application. en: Clio, MyCase and PracticePanther all say *Dashboard* on the home screen, so the en UI can label the page "Dashboard". |
| Widget | Widget (GER "widgets", "Widgets disponíveis", "Widgets selecionadas") | Widget | LD12 uses the feminine (*a widget*); keep it in pt-BR UI text. es uses the masculine (*el widget*). |
| Widget Catalogue | — Catálogo de widgets (GER calls the list "Widgets disponíveis") | Catálogo de widgets | en-US UI: "Add widgets" dialog; *catalog* in en-US spelling. |
| Dataset | — Conjunto de dados | Conjunto de datos | Shown only in the Custom Widget editor (Tenant Admin). |
| Custom Widget | — Widget personalizado | Widget personalizado | |
| Hours Target | Meta de horas (GER/LD12 widget "Horas x Meta do Profissional") | Meta de horas | **en UI: Target hours.** North American firms say *billable hours target* or *hours target*; avoid *quota*. |
| Missing Time | Timesheets atrasados (LD12 widget title) | Horas faltantes | en: *missing time* is the North American law-firm term (missing-time reports and reminders). |
| as of (refresh time) | Atualizado às 14:05 | Actualizado a las 14:05 | |
| Others (folded categories) | Outros | Otros | |
| View as table | Ver como tabela | Ver como tabla | |

### Legal work

| English | pt-BR | es | Notes |
|---|---|---|---|
| Matter | Caso (CAD) | Asunto | **Asunto** is the South American legal-billing term (LemonSuite uses "asuntos"). Risk: pt-BR *Assunto* = Dossier. Bilingual staff must be warned. Alternatives: *causa*, *caso*. *Expediente* is not a billing unit. |
| Dossier | Assunto / Assunto jurídico (REG, RUL) | Expediente | *Expediente* is the generic legal record or file (Argentina, Colombia, Peru, Uruguay). In Chile a court file is a *causa* or *rol*. Unverified by a product source. |
| Dossier Type | Tipo de Assunto (CAD) | Tipo de expediente | |
| Lawsuit | Processo (REG, RUL) | Proceso judicial | *Proceso* (Colombia's CGP, Peru, Uruguay's CGP); *juicio* (Chile, Argentina); *causa*. |
| Instance | Desdobramento (REG, RUL) | Instancia / incidente | The Spanish *instancia* (primera/segunda instancia) is natural. See §5 for the English term. |
| Claim | Pedido (RUL: Pedido with ValorProvavel/Possivel/Remoto) | Pretensión | *Pretensión* is the procedural term (Colombia CGP art. 82). *Reclamo* is too generic. |
| Provision | Provisão (RUL: "valores de provisão") | Provisión | IAS 37 = NIC 37 in Spanish. Probability scale: provável / possível / remota → probable / posible / remota. en-US GAAP says *loss contingency accrual* (ASC 450). |
| Court Holiday Calendar | Feriados (REG/RUL "Feriado"), plus suspensões | Calendario judicial / días inhábiles | es: court recess = *feria judicial* (Argentina, Uruguay), *vacancia judicial* (Colombia). Public holiday = *feriado* (Southern Cone, Peru), *festivo* (Colombia). See §5. |
| Publication | Publicação (REG: "tombamento de publicações") | Publicación (Diario de Justicia) | Brazil-specific (Diário de Justiça). en and es keep a gloss. |
| Deadline | Prazo (REG/RUL; shown on the agenda as a **Compromisso**) | Plazo / vencimiento | *Plazo* is the period. *Vencimiento* is also used for invoices, so prefer *plazo*. |

### Billing and currency

| English | pt-BR | es | Notes |
|---|---|---|---|
| Billing Arrangement | Regra de faturamento (BKO menu "Regras de Faturamento", `SIS_MENU (Provisório).sql:276`); users also say *contrato de faturamento* | Acuerdo de facturación | ADR-0045. en: *billing arrangement*, the neutral North American phrase for how a matter is billed (hourly, flat fee, contingency, AFA). Web searches (2026-11-29) found no single product term: Elite 3E documents *payors* and multipayor/split billing on the matter, Legal Tracker *fee arrangements* per matter and *consolidated billing matters*, Clio a per-matter billing method. *Contract*, *fee agreement* and *engagement* name the signed document, not the system setting; *billing group* names only the grouping. es: *acuerdo* rather than *regla* (a *regla* is a Condition); *contrato* is avoided as in pt-BR. |
| Billing Coverage | — Abrangência (new; LD12 lists "Casos" of a Regra) | Cobertura | ADR-0045. Screens say *Casos e lançamentos cobertos* / *Covered matters and items* / *Asuntos y registros cubiertos*; item kinds: *Honorários, Tabelado, Despesas, Êxito* / *Fees, Flat-fee services, Expenses, Success fees* / *Honorarios, Servicios tarifados, Gastos, Honorarios de éxito*. |
| Billing Issue | Pendência de faturamento (new; LD12 BackOffice says "problemas de emissão", `FAT_EMIS_PROBLEMA_BKO`) | Pendiente de facturación | ADR-0045 §11. Parallel to Data Issue (*Pendência de cadastro* / *Pendiente de registro*). en: *issue* keeps the pair with Data Issue; avoid *exception*, which suggests a technical error. |
| Pre-bill Batch | Lote de pré-faturas (SISJURI "Emissão de Pré-Fatura", LD12 BKO "lote de emissão") | Lote de prefacturas | ADR-0047. en: *pre-bill batch*. Avoid *job* and *run* in the UI. |
| Batch Filter | Filtro de lote | Filtro de lote | ADR-0047. Saved criteria per operator; a list tab says *Meus / Compartilhados*. |
| Batch Schedule | Agendamento de lote | Programación de lote | ADR-0047. es: *programación* (South America) rather than *agendamiento*. |
| Check only (batch option) | Somente conferência (SISJURI) | Solo verificación | ADR-0047. en: *check only*; a dry run that saves nothing. |
| Fee Type | Tipo de honorário (BKO; SISJURI "Tipo de Honorário") | Tipo de honorario | ADR-0045. en: *fee type* ("hourly", "flat fee", "mixed"). Not *billing type* (Clio's *billing method* is the platform's computation behind a Fee Type). |
| Pre-bill | Pré-fatura (ADV; screen "Revisão de Pré-Faturas") | Prefactura | Chile's LemonSuite uses *borrador* / *liquidación* ("Pre-liquidación"). *Prefactura* is generic and understood everywhere. North America says **pre-bill** (Aderant, BigHand) or **proforma** (Elite 3E). See §5. |
| Invoice | Fatura (ADV, GER) | Factura | Clio says *bill*. MyCase, PracticePanther and most firms say *invoice*. Keep. |
| Service Tax Invoice | NFS-e | NFS-e (factura electrónica de servicios brasileña) | Keep the code in every language. Never translate as *factura electrónica* alone, which in LatAm means each country's own scheme (AFIP/ARCA, SII, DIAN). |
| Functional Currency | Moeda nacional (GER "Moeda Nacional") | Moneda funcional | en: ASC 830 / IAS 21 term. pt-BR UI: LD12 users know *Moeda Nacional*. |
| Billing Currency | Moeda (do cliente/caso) (CAD "Moeda"); GER "Moeda Original" | Moneda de facturación | |
| Exchange Rate | Cotação (GER, RUL "cotação") | Tipo de cambio | es: *tipo de cambio* (LatAm). *Cotización* is also used in Argentina. Keep **PTAX** untranslated. |
| Rate Table | Tabela de Honorários (CAD; SISJURI v11 «Tabela de Honorários») | Tarifario | LemonSuite: "tarifario". en: Elite 3E and Aderant say *rate table*. |
| Matter Rate Terms | Honorários do caso (tabela, «Tarifa» Único / Limite) | Tarifas del asunto | en UI: "Rates" tab on the Matter; *flat hourly rate* (Único) and *maximum hourly rate* (Limite; pt-BR «Valor-hora máximo», es «Tarifa horaria máxima»). Not *cap*: the Billing Arrangement's overall and per-invoice caps limit billed amounts (ADR-0045). |
| Rate Rule | Exceção de honorários (SISJURI v11 tab «Exceção Tab. Honor.») | Excepción de tarifa | **en UI: Rate exception**, as Elite 3E names them (rate exceptions, rate exception lists). Code and docs say *Rate Rule* (ADR-0039). pt-BR "Cumulativa?" becomes «Somar às exceções anteriores» / «Substituir». |
| Valuation | Valorização (SISJURI v11 «Revalorizar») | Valorización | en UI: "Value" on the entry; the action is *Revalue*. |
| Valuation Trace | Memória de cálculo | Detalle del cálculo | en UI: "How this rate was calculated" ("Explain rate"). |

---

## 2. Everyday fields and operations (Clients, Matters, time and billing)

Labels are quoted from the legacy screens. Brazil-specific identifiers keep their Brazilian names, with a gloss.

### Client (Cliente) form, CAD

| English | pt-BR (LD12 label) | es | Notes |
|---|---|---|---|
| Client type | Tipo (Física / Jurídica / Estrangeira) | Tipo de persona (humana o física / jurídica / extranjera) | en: Individual / Company / Foreign. es: Argentina says *persona humana* (CCyC); elsewhere *persona natural* (Colombia, Chile, Peru) or *física*. |
| CNPJ / CPF | CNPJ/CPF | CNPJ/CPF | Gloss: Brazilian company and individual tax IDs. Do not equate them with RUT, CUIT, NIT or RUC. |
| Legal name | Razão Social | Razón social | |
| Trade name | Nome Fantasia | Nombre comercial | *Nombre de fantasía* in Argentina, Chile and Uruguay. en: "DBA". |
| State / municipal registration | Inscrição Estadual / Inscrição Municipal | Inscripción Estadual / Municipal (IE/IM) | Brazil-only. Gloss: state (ICMS) and municipal (ISS) taxpayer numbers. |
| Code | Código | Código | |
| Existing relationship? | Relacionamento Já Existente? | ¿Relación existente? | en: "Existing contact?" |
| Responsible attorney | Profissional Responsável | Abogado responsable / socio responsable | en: Clio "Responsible Attorney". Large firms say "Billing partner". LD12 only allows partners or reviewers here. |
| Client stage | Tipo de Cliente (Suspect / Prospect / Efetivo) | Etapa (sospechoso / prospecto / cliente activo) | en: Lead / Prospect / Active client. Do not copy the legacy word *Suspect*. |
| Status | Situação (Em Andamento / Encerrado) | Estado (vigente / cerrado) | en: Active / Closed. |
| Record status | Situação do Cadastro (Provisório / Definitivo) | Estado del registro (provisorio / definitivo) | en: Provisional / Confirmed. Do not use *Draft*, which belongs to bills. es: *provisorio* (Southern Cone) or *provisional*. |
| Opening date | Data de Abertura | Fecha de apertura | en: Open date (Clio `open_date`). |
| Closing date | Data do Encerramento | Fecha de cierre | en: Close date. |
| Firm's own client? | Cliente do Escritório? | ¿Cliente interno? | en: "Internal (firm) client". |
| Uses e-billing? | Utiliza e-Billing? | ¿Usa facturación electrónica LEDES? | en: e-billing (LEDES/UTBMS). In es, plain *e-billing* reads as tax e-invoicing, so name LEDES. |
| Corporate group | Grupo de Empresas | Grupo económico | en: Corporate family / client group. |
| Payor only | Somente Pagador | Solo pagador | en: Elite 3E's term is *payor*. |
| Payor | Pagador / Cliente Pagador | Pagador | en: *Payor*. The spelling *payer* also appears. |
| Primary payor | Pagador — Principal | Pagador principal | |
| Rate table | Tabela de Honorários | Tarifario / tabla de tarifas | LemonSuite: "tarifario". |
| Service price list | Tabela de Serviços | Tabla de servicios | en: "flat-fee schedule". |
| Currency | Moeda | Moneda | |
| Report language | Idioma do Relatório | Idioma del informe | |
| Billing letter language | Idioma da Carta de Cobrança | Idioma de la carta de cobro | |
| Billing cover letter | Carta de Cobrança | Carta de cobro | LemonSuite: "carta de cobro". |
| Payment method | Forma de Pagamento | Forma de pago | |
| Bank account | Conta Corrente | Cuenta bancaria | es: *cuenta corriente* is also the name of a bank account type in LatAm; acceptable. |
| Collections contact | Profissional de Cobrança | Responsable de cobranza | es: *cobranza* (LatAm). *Cobro* is the act of charging. |
| Default discount | Desconto Padrão | Descuento predeterminado | |
| Billing cycle | Tipo de Fechamento | Ciclo de facturación | |
| Gross-up | Tipo / Percentual de Gross-up | Gross-up (tipo / porcentaje) | Kept in English in all three. |
| Payment installments require approval | Requer Aprovação de Parcelas | Cuotas requieren aprobación | |
| Itemize expenses | Imprimir Despesas Discriminadas | Detallar gastos | |
| E-mail invoices | Enviar Faturas por E-mail | Enviar facturas por correo electrónico | |
| Accept new matters | Novos Casos | Acepta nuevos asuntos | |
| Due date rule | Definir Vencimento Por; Dias de Vencimento no Mês/na Semana; Dias Após a Emissão; Apenas Dias Úteis | Vencimiento por; días del mes/de la semana; días desde la emisión; solo días hábiles | en: Payment terms (Net 30); "business days only". |
| Contacts | Contatos | Contactos | pt-BR **Contato**, not *contacto*. |
| Address fields | Endereço; CEP; Logradouro; Número; Complemento; Bairro; Cidade; Estado; País | Dirección; código postal; calle; número; piso/depto; barrio; ciudad; provincia / departamento / región; país | en: ZIP code / Postal code (Canada), State/Province. es: the subdivision name differs by country. |
| Mobile phone | Celular | Celular | Not *telemóvel*. es-AR/CL/CO/PE: *celular*. |
| Notes | Observação / Observações | Observaciones | en: Notes. |
| Origination credit | Participações; Tipo de Originação | Participación; tipo de originación | en: "Originating attorney" / "origination credit". |
| Credit start / end date | Data Inicial / Data Final | Fecha de inicio / fin | |

### Matter (Caso) form, CAD

| English | pt-BR | es | Notes |
|---|---|---|---|
| Matter description | Assunto (title of the Caso) | Descripción del asunto | LD12 labels the Caso's title *Assunto*. Rename it in the new UI (e.g. *Título*), because *Assunto* is the Dossier. |
| Matter number | Código do Caso | Número de asunto | en: Clio "Matter number" (`display_number`). |
| Practice area | Área Jurídica | Área de práctica | en: Clio `practice_area`. |
| Practice sub-area | Subárea Jurídica | Subárea | |
| Office | Escritório | Oficina / sede | |
| Requested by | Solicitante | Solicitante | |
| Responsible attorney | Responsável | Abogado responsable | |
| Billing reviewer | Revisor do Caso | Revisor | en: "Billing attorney" / "pre-bill reviewer". |
| Discount % | Percentual Desconto | Porcentaje de descuento | |
| Entry language | Idioma do Lançamento | Idioma de los registros | |
| Contingency / success fee | Êxito; condição de êxito | Honorarios de éxito / pacto de cuota litis | en: *contingency fee* (percentage of recovery). Brazilian *êxito* can be a fixed bonus; say "success fee" when it is not a percentage. Billing of success fees is deferred to the Assuntos Jurídicos module (owner, 2026-12-02; `docs/specs/billing-methods-m3b.md` §9). |
| Block time / expense / flat-fee entries | Bloqueia Timesheet / Despesa / Tabelado | Bloquear horas / gastos / servicios | |
| Matter status | Situação do Caso (Andamento / Encerrado) | Estado (en curso / cerrado) | en: Open / Closed (Clio adds Pending). |
| Reopen date | Data de Reabertura | Fecha de reapertura | |
| Closing / reopening reason | Motivo Encerramento / Motivo Reabertura | Motivo de cierre / de reapertura | |
| Active record | Cadastro Ativo | Activo | |
| Confidential | Confidencial | Confidencial | |
| Bill expenses / flat fees | Cobrar Despesas / Cobrar Tabelado | Facturar gastos / servicios | |
| Umbrella matter | O caso é um contrato? | ¿Es un asunto contrato marco? | en: "Master matter". es: *contrato marco* (LatAm). ADR-0045: the legacy flag becomes membership of a Billing Arrangement (its lead matter), not a Matter field. |
| Favorite matters | Casos Favoritos | Asuntos favoritos | |

### Time, expenses and flat-fee services, ADV

| English | pt-BR | es | Notes |
|---|---|---|---|
| Time entry | Lançamento de horas (ADV also says *lançamento de timesheet*, about a third as often) | Registro de horas | LemonSuite: "registro de horas", "trabajos". Argentina: *carga de horas*. Action: *Lançar horas* / Record time / *Registrar horas*. |
| Timesheet | Timesheet | Hoja de tiempo / registro de horas | pt-BR users say *timesheet*. Keep it. |
| Date | Data | Fecha | |
| Time worked | Tempo (in UTs or hh:mm) | Tiempo trabajado | *UT* (unidade de tempo) → en "billing increment" (e.g. 0.1 h), es "unidad de tiempo". |
| Activity type | Tipo de atividade (ADV; *Tipo Atividade* on old labels) | Tipo de actividad | Not the UTBMS activity code, which is an e-billing classification. |
| Decimal hours | Horas decimais (1,50 h) | Horas decimales (1,50 h) | en UI shows "1.50 hrs". Two decimals, from the total in minutes (ADR-0044). |
| Daily hour limit | Limite de horas por dia (LD12 *Limite de horas* on the Category) | Límite de horas por día | Typical: 6 h for *estagiários* (es *pasantes*), Lei 11.788/2008 art. 10. |
| Complementary time client | Cliente de tempo complementar (LD12 preference label) | Cliente de tiempo complementario | The firm's own internal client; its matters accept future dates. |
| Vacation matter | Caso de férias | Asunto de vacaciones | |
| Settings (Tenant Settings) | Configurações | Configuración | Admin menu entry; LD12 calls the old screen *Preferências*, avoided (glossary). |
| Narrative | Descrição | Descripción | en: "narrative" is the billing term for the text the client sees. |
| Internal note | Observação | Nota interna | |
| Billable | Cobrável | Facturable | |
| Worked time | Tempo trabalhado (LD12 *Tempo trabalhado*, `HORA_TRABALHADA`) | Tiempo trabajado | Glossary: Worked Time. |
| Billable time | Tempo revisado (LD12 *Tempo revisado*, `HORA_REVISADA`) | Tiempo facturable | Glossary: Billable Time. en: North American billing says "billable time/hours" against "worked hours"; not "adjusted time". es: *tiempo/horas facturables*; *tiempo revisado* is a literal translation. |
| Reviewed (Billing Review) | Revisado (Revisão por caso: Pendente / Revisado) | Revisado (Revisión por asunto: pendiente / revisado) | en: Matter review (Not reviewed / Reviewed). LD12 screen *Revisão de Timesheet por Caso*. |
| Other reviewers (of a Matter) | Outros revisores (LD12 *Revisores do Caso*, `CAD_CASO_REVISORES`) | Otros revisores | en: Additional reviewers. LD12's label would read as the single Matter Reviewer field. |
| Review status | Revisão (Pendente / Aprovado / Recusado) | Revisión (pendiente / aprobado / rechazado) | |
| Billing status | Situação (Pendente / Faturada / Write-off) | Estado (pendiente / facturado / castigado) | en: Unbilled / Billed / Written off. |
| After-hours | Horário Especial? | Fuera de horario | |
| Cut-off | Período de corte (ADV; preferências PERIODO_CORTE_*) | Cierre de horas | en: *time entry cutoff* / "timesheet close". Kinds: mensal / quinzenal / no dia / semanal / por dias úteis → monthly / semi-monthly / on day / weekly / rolling; es: mensual / quincenal / el día / semanal / móvil. |
| Cut-off Unlock | Desbloqueio (Monitor de timesheet) | Desbloqueo de período | en: "Reopen period". |
| Reclassification Window | Exceção de corte (FAT_EXCECAO_CORTE_TIMESHEET) | Ventana de reclasificación | en: "Reclassification window". |
| Grace Window | Prazo para correção (CORTE_FLUXO_REVISAO) | Plazo de corrección | en: "Days to fix rejected entries". |
| Firm Holiday | Feriado do escritório (cadastro de feriados, CAD_FERIADO) | Feriado del estudio | en: "Firm holiday". A dated or yearly day off of the firm; with weekends it decides business days. |
| Business Day | Dia útil | Día hábil | en: "Business day". Monday to Friday minus Firm Holidays (not court days: those are the Court Holiday Calendar's). |
| Time Approval | Revisão (Pendente / Aprovado / Recusado) | Aprobación (pendiente / aprobado / rechazado) | en: *Approval* (Approve / Reject). Not "review", which North American billing uses for pre-bill review. On the Pre-bill review screen (entries' filter, line panel) the pt-BR label is *Aprovação* (Pendente / Aprovado / Recusado), because there "Revisão" would read as the Pre-bill review or Billing Review ("Marcado como revisado"). |
| Work Group | Grupo de Trabalho (CAD); Responsável / Integrante | Grupo de trabajo; responsable / integrante | en: Work group; *Leader* / *Member*. Not *Grupo Jurídico*, which is a practice group. |
| Rejection reason | Motivo Reprovação | Motivo de rechazo | |
| Professional's justification | Justificativa do Profissional; JUSTIFICAR | Justificación | |
| Timer | Cronômetro | Cronómetro | en: Timer. |
| Copy / replicate entry | Replicar; Copiado? | Replicar / duplicar | en: Duplicate. |
| Phase / Task / Activity (e-billing) | Fase / Tarefa / Atividade (E-billing) | Fase / tarea / actividad (LEDES) | UTBMS codes. |
| Code set (e-billing) | Documento (LD12 `CAD_EBILLINGDOCUMENTO`) → Conjunto de códigos | Conjunto de códigos | en: code set (UTBMS litigation, counseling…). |
| E-billing profile | Empresa de e-billing (LD12) → Perfil de e-billing | Perfil de facturación LEDES | |
| E-billing vendor | — | Plataforma de e-billing | en: e-billing vendor (Legal Tracker, TyMetrix 360°, CounselLink, Collaborati, Brightflag). |
| Client matter ID | — | ID del asunto en el cliente | LEDES `CLIENT_MATTER_ID`: the Client's own key for the Matter. |
| Law firm ID | Código do escritório (SISJURI `EBILL_CODESCRITORIO`) | ID del estudio | LEDES `LAW_FIRM_ID`: the firm's tax ID by default. |
| Expense | Despesa (Cliente / Escritório) | Gasto (de cliente / del estudio) | en: *Expense* (GLOSSARY: Expense; "disbursement" and "client cost" are avoided, `docs/specs/expenses.md` §2). LegalDesk 12's *Despesa de Escritório* is a firm's own cost, a Payables record (en: Firm expense), not an Expense. |
| Expense type | Tipo de Despesa | Tipo de gasto | |
| Mileage / route | Quilometragem / Localidade / Ida e Volta | Kilometraje / trayecto / ida y vuelta | en: mileage (miles in the US). |
| Expense classification | Classificação de Despesa | Clasificación contable del gasto | en: GL expense category. |
| Cost center / practice group | Grupo Jurídico; Centro de Custo | Centro de costos; grupo de práctica | en: "Practice group" / "cost center". es: *centro de costos* (LatAm). |
| Budget project / item | Projeto / Finalidade; Item | Proyecto presupuestario; ítem | |
| Expense status | Situação (Pendente / Aprovada / Cancelada) | Estado (pendiente / aprobado / anulado) | |
| Flat-fee service entry | Tabelado; Serviço; Quantidade; Concluído?; Data de Conclusão | Servicio tarifado; servicio; cantidad; ¿concluido?; fecha de conclusión | en: flat-fee activity (Clio "flat rate"). |
| Calendar appointment | Compromisso (agenda) | Evento de agenda | en: Calendar event. A Deadline is a kind of Compromisso in LD12. |

### Professional (Profissional) form, CAD and BCS

| English | pt-BR (LD12 label) | es | Notes |
|---|---|---|---|
| Timekeepers (list) | Profissionais | Profesionales | See §1. |
| Initials | Sigla | Sigla / iniciales | en: Elite 3E and Aderant show timekeeper *initials* or a timekeeper number. |
| Display name | Apelido | Nombre para mostrar | LD12 shows the *apelido* in lists when there is one, otherwise the full name. |
| Bar number (OAB) | OAB | Matrícula (OAB) | Brazilian bar registration; es: *matrícula* is the usual word for a bar licence number in South America. |
| Classification | Categoria | Categoría | See §1. |
| Partner | Sócio | Socio | |
| Reviewer | Revisor | Revisor | A non-partner who may review pre-bills or be responsible for a matter. |
| Expected hours per day | Horas/dia | Horas diarias esperadas | en: Aderant and Elite call the yearly figure a *billable hours target*; ours is daily. |
| Start date / End date | Data de entrada / Data de saída | Fecha de ingreso / Fecha de egreso | |
| Sign-in (user name) | Usuário | Usuario de acceso | The User's login (Keycloak user name). |
| Active / Inactive | Ativo / Inativo | Activo / Inactivo | Deactivate = *Inativar*, Reactivate = *Reativar*. |
| Effective from | Vigência a partir de | Vigente desde | A month, for Category, partner and hours per day. |

### Billing, finance and Caixinha (ADV, BKO, GER, FIN)

| English | pt-BR | es | Notes |
|---|---|---|---|
| Pre-bill review | Revisão de Pré-Faturas | Revisión de prefacturas | |
| Generate pre-invoice | Emitir (pré-fatura) | Generar prefactura | BKO uses *emitir* for both pré-fatura and fatura. In en, *issue* applies only to invoices. |
| Pre-bill statuses | Em revisão (P), Revisada (R), Em ajuste (AF), Encaminhada (EF/EM), Faturada (FT), Cancelada (C) | En revisión, revisada, en ajuste, enviada a facturar, facturada, anulada | en: In review, Reviewed, Returned for changes, Ready to bill, Billed, Canceled (US spelling, one *l*). |
| Draft invoice | Minuta (status EM/ME in BKO; SISJURI menu "Minutas") | Borrador de factura | Glossary **Draft Invoice** (ADR-0047, 2026-11-29): the invoice draft the Client approves, distinct from the Pre-bill. en: *draft invoice*. es: *borrador de factura*. |
| Forwarded for draft invoice / for invoice (Pre-bill statuses) | Encaminhada para minuta / Encaminhada para faturar (BKO `EM` / `EF`; SISJURI "Marcado p/ Emitir Minuta / Fatura") | Enviada a borrador / Enviada a facturar | ADR-0047 §13b. en: *Ready for draft invoice* / *Ready to bill*. |
| Fixed-fee installment | Parcela (SISJURI "Parcelar", `FAT_CONDVENCIMENTOS`; BKO `_PARCELA`) | Cuota | Glossary **Fixed-fee Instalment** (ADR-0055). en UI: *installment* (North American spelling); docs use *instalment*. |
| Included in the fixed fee (time line at no charge) | Incluído no honorário fixo | Incluido en el honorario fijo | `docs/specs/prebill-emission.md` §3.4 (SISJURI `VINCTSFATFIXO`). |
| Cancel pre-bill | Cancelar pré-fatura | Cancelar prefactura | Permission `prebills.cancel` (ADR-0055). |
| Forward / recall / return to review | Encaminhar / Recolher / Retornar à revisão | Enviar / retirar / devolver a revisión | |
| Section reviewer (pre-bill) | Revisor do caso na pré-fatura (LD12 "Revisor") | Revisor del asunto en la prefactura | Glossary **Section Reviewer** (ADR-0057). en UI: *Matter reviewer* on the prebill screens. |
| Pre-bill reviewers (arrangement) | Revisores da pré-fatura (aba Revisão da regra) | Revisores de la prefactura | Glossary **Pre-bill Reviewers** (ADR-0060). en UI: *Prebill reviewers*. |
| Default prebill reviewer | Revisor padrão de pré-faturas | Revisor predeterminado de prefacturas | Glossary **Default Pre-bill Reviewer** (ADR-0060); a Tenant Setting. |
| Reviewer origin | Origem do revisor («pelo revisor do caso», «pela regra», «pelo sócio do cliente», «pelo padrão do escritório») | Origen del revisor («por el revisor del asunto», «por el acuerdo», «por el socio del cliente», «por el predeterminado del estudio») | Glossary **Reviewer Origin** (ADR-0060). en: «from the matter», «from the parent matter», «from the arrangement», «from the client's attorney», «firm default». |
| Section states | Pendente / Em revisão / Devolvida / Concluída / Concluída com restrições | Pendiente / En revisión / Devuelta / Concluida / Concluida con restricciones | en: Not started / In review / Returned / Done / Done with exceptions. |
| Edit total | Editar total (LD12 "Alterar total do caso / da pré-fatura") | Ajustar total | Glossary **Edit Total**. en: *Adjust total* (proposal; not yet checked against a North American prebill product). |
| Defer | Acumular (LD12 "Acumular lançamento") | Diferir | Glossary **Defer**. en: *Hold for later* (proposal, unverified); avoid *accumulate*. |
| Remove from prebill | Retirar da pré-fatura | Quitar de la prefactura | |
| Restore original | Voltar ao original (LD12 "Voltar valor original") | Volver al original | |
| Billing instruction / invoice text / service phrase | Instrução ao faturamento / Texto da fatura (LD12 "Redação") / Frase de serviço | Instrucción a facturación / Texto de la factura / Frase de servicio | `docs/specs/prebill-review.md` §3.7. |
| Productive time | Tempo produtivo (LD12) | Tiempo productivo | Glossary **Productive Time**. |
| Update exchange rate | Atualizar câmbio | Actualizar tipo de cambio | At Draft Invoice / Invoice issue (`prebill-review.md` §3.10). |
| Request changes | Solicitar ajuste | Solicitar ajuste | |
| Mark reviewed / zero out | Marcar revisado / Zerar | Marcar como revisado / poner en cero | en: "Mark as reviewed" / "No charge". |
| Transfer entry | Transferir | Transferir | en: "Transfer to another matter". |
| Write-off | W.O. / WO (baixa de lançamento) | Castigo (write-off) | en: *write-down* before billing and *write-off* after (Clio). LD12 WO is on unbilled entries, so en = "write-down" or "write-off (unbilled)". es: *castigo* is the accounting term in Chile and Colombia, and LatAm firms often keep *write-off*. Unverified in a South American product. |
| Issue invoice | Emitir fatura | Emitir factura | |
| Invoice number series | Série de numeração de faturas (SISJURI "Exceção de numeração de faturas" for reserved ranges) | Serie de numeración de facturas | Glossary **Invoice Numbering Series** (`docs/specs/invoices.md`). Per billing office. |
| Payment terms | Condição de vencimento (SISJURI "Dias de vencimento") | Condiciones de pago | Glossary **Payment Terms**. en: *payment terms* (Net 30 style). es: *condiciones de pago* is the usual South American invoice wording. |
| Invoice template | Modelo de fatura (LD12 "Tipo de relatório") | Modelo de factura | Glossary **Invoice Template**. |
| Reissue / replaces / replaced by | Reemitir / Substitui a fatura N / Substituída pela fatura N | Reemitir / Reemplaza la factura N / Reemplazada por la factura N | Glossary **Reissue**. |
| Cancel and correct / cancel and release entries | Cancelar e corrigir / Cancelar e liberar lançamentos | Anular y corregir / Anular y liberar registros | `docs/specs/invoices.md` §3.7. es *anular* for issued documents (invoices are annulled, not cancelled, in South American usage). |
| Record approval (draft invoice) | Registrar aprovação / Desfazer aprovação (SISJURI "Aprovar / Desfazer aprovação") | Registrar aprobación / Deshacer aprobación | |
| Draft invoice states | Aguardando aprovação / Aprovada / Faturada / Cancelada (SISJURI P/A/F/C) | Pendiente de aprobación / Aprobado / Facturado / Anulado | en: Awaiting approval / Approved / Billed / Canceled. |
| Invoice states | Emitida / Cancelada | Emitida / Anulada | en: Issued / Canceled. Receivable states (Pendente, Parcialmente recebida, Recebida) come with Receivables (M7). |
| Invoice date / due date | Data de emissão / Data de vencimento | Fecha de emisión / Fecha de vencimiento | en: *invoice date* (North American invoices), not "issue date". |
| Fixed fee installment | Honorário Fixo; Parcela Fixa | Honorario fijo; cuota | en: Flat fee / fixed fee installment. LemonSuite: "Flat fee", "Hitos". |
| Additional fee | Adicional | Adicional | |
| Accounts receivable | Contas a Receber; Recebimento | Cuentas por cobrar; cobro recibido | en: A/R; Payment received. |
| Client advance | Adiantamento | Anticipo | en: Advance payment / retainer. Brazil has no IOLTA, so do not call it "trust" unless real trust accounting is built. |
| Unbilled (to be billed) | A Faturar; Total A Faturar | Por facturar | en: WIP / Unbilled. |
| Realization metrics | Receita bruta / líquida; Margem de contribuição; Lucro | Ingreso bruto / neto; margen de contribución; utilidad | es: *utilidad* (LatAm) or *ganancia*. |
| Matter financial position | Posição Financeira do Caso | Situación financiera del asunto | en: "Matter financial summary". |
| Period close | Fechamento de Período | Cierre de período | |
| Petty cash advance | Caixinha; Solicitação / Aprovação de Caixinha; Liberar | Caja chica; solicitud / aprobación; liberar | en: Cash advance; Release funds. |
| Expense report | Prestação de Contas | Rendición de gastos / de cuentas | |
| Withheld taxes | ISS, IRRF, PIS/COFINS/CSLL | ISS, IRRF, PIS/COFINS/CSLL | Brazilian tax codes, kept with a gloss (e.g. "ISS – Brazilian municipal service tax"). |

### Legal-work fields (REG, RUL)

| English | pt-BR | es | Notes |
|---|---|---|---|
| Party | Envolvido | Parte / interviniente | |
| Plaintiff / defendant side | Polo ativo / Polo passivo | Parte actora / demandada | |
| Opposing party | Parte contrária | Contraparte | |
| Name as filed | — Nome no processo | Nombre en el expediente | ADR-0035. en: "Name as filed" ("as named in the complaint"). The name a Party has in that Dossier, e.g. a maiden name. |
| Docket entry | Andamento | Movimiento procesal / actuación | Argentina "movimientos" (SHAP); Colombia "actuación". |
| Court number | Número do processo (CNJ) | Número de proceso / de expediente | en: "Docket number" (avoids *case*). |
| Court / judicial district | Vara / Comarca / Foro | Juzgado / circunscripción o distrito judicial | |
| Amount in controversy | Valor da causa | Cuantía | |
| Outcome assessment | Prognóstico (Provável / Possível / Remoto) | Pronóstico (probable / posible / remoto) | en: Likelihood of loss (probable / reasonably possible / remote, ASC 450). |
| Monetary correction | Correção monetária | Actualización monetaria / indexación / reajuste | Chile *reajuste*, Colombia *indexación*. |
| Correspondent counsel | Correspondente | Abogado corresponsal | en: Local counsel. |
| Conflict check | Conflito de interesse (Oportunidade) | Verificación de conflictos | |
| Intake / opportunity | Oportunidade | Oportunidad | en: Matter intake / lead. |
| Task | Tarefa | Tarea | |
| Holiday | Feriado | Feriado (festivo in Colombia) | |

### Common actions (all screens)

| English | pt-BR | es | Notes |
|---|---|---|---|
| New | Novo | Nuevo | |
| Save | Salvar (LD12 prose also says *gravar*) | Guardar | Use *Salvar* on buttons. es: *guardar* (not *salvar*). |
| Cancel | Cancelar | Cancelar | |
| Edit | Editar | Editar | |
| View details | Detalhe / Visualizar | Ver detalle | |
| Delete | Excluir | Eliminar | Physical removal only. *Borrar* is too casual. |
| Deactivate / reactivate | Inativar / Ativar | Desactivar / activar | Not the same as Close (CAD §4). |
| Close | Encerrar | Cerrar | Blocks new entries. |
| Reopen | Reabrir | Reabrir | |
| Approve / reject | Aprovar / Reprovar (Recusar on timesheet) | Aprobar / rechazar | Pick *Reprovar* for both in the new UI. |
| Review | Revisar | Revisar | |
| Search / filter | Pesquisar / Filtrar | Buscar / filtrar | |
| Export to Excel | Exportar | Exportar | |
| Attach | Anexo | Adjunto | |
| Copy | Copiar | Copiar | |
| Release | Liberar | Liberar | |
| Generate report | Gerar Relatório | Generar informe | es: *informe* (Southern Cone, Peru); *reporte* (Colombia; widely understood). |

---

## 3. Conventions

**Capitalization**
- **pt-BR and es:** sentence case for every label, button, title and menu item ("Data de abertura", "Fecha de apertura"). LD12 uses Title Case ("Data do Encerramento"). Do not carry that over. Sentence case is the common convention in current Brazilian and Latin American SaaS; this was not checked against the Microsoft guides. Proper names, acronyms (CNPJ, NFS-e, PTAX) and the product name keep their capitals. Spanish never capitalizes months or weekdays.
- **en-US:** sentence case for labels, buttons and messages ("Open date", "Save draft"). Title case for page and module titles is acceptable, but use one rule consistently. Glossary terms are not capitalized in UI text ("matter", not "Matter").

**Address**
- **pt-BR: *você*.** Universal in Brazilian SaaS. Prefer impersonal or imperative phrasing ("Informe o CNPJ"). Never *tu* or *o senhor*.
- **en: "you".** Use the imperative ("Enter the tax ID").
- **es: *tú*, in neutral Latin American form**, with no voseo (*seleccionás*) and no Spanish *vosotros*. LemonSuite, the leading South American legal-billing SaaS, writes in *tú* ("te diriges… seleccionas"). Microsoft's neutral and Mexico Spanish style guides cover tú/usted per product, but the rule was **not verified** for this report. *Usted* remains the conservative choice for formal business letters. Recommendation: *tú* in UI, *usted* in generated client-facing documents such as cartas de cobro.

**Formats** (checked with ICU `Intl` in Node)

| | Date | Number | Time | Currency |
|---|---|---|---|---|
| pt-BR | 28/11/2026 | 1.234.567,89 | 14:30 | R$ 1.234,56 |
| en-US | 11/28/2026 | 1,234,567.89 | 2:30 PM | $1,234.56 (write BRL amounts as R$ or "BRL 1,234.56") |
| en-CA | 2026-11-28 | 1,234,567.89 | 2:30 p.m. | |
| es-419 | 28/11/2026 | **1,234,567.89** | 2:30 p.m. | |
| es-AR / es-CO / es-UY | 28/11/2026 | 1.234.567,89 | | |
| es-CL | **28-11-2026** | 1.234.567,89 | | |
| es-PE | 28/11/2026 | 1,234,567.89 | | |

Most South American countries use a decimal comma, but CLDR's `es-419` uses a decimal point. Do not hard-code `es-419` for numbers. Format with the user's country locale (es-AR, es-CL, es-CO, es-PE…), and default to es-AR-style comma decimals when the locale is unknown. `es-419` remains the translation locale. Prefer 24-hour time in pt-BR and es.

---

## 4. Sources

**Legacy (pt-BR):** the files listed at the top, read 2026-11-28.

**English**
- Clio Matters API (fields `responsible_attorney`, `originating_attorney`, `practice_area`, `status` open/pending/closed, `display_number`, custom fields): https://docs.developers.clio.com/guides/clio-manage/matters/
- Clio, write-down vs write-off: https://www.clio.com/blog/law-firm-write-downs/ ; write-offs and credit notes: https://help.clio.com/hc/en-us/articles/9285299888539
- Clio custom fields: https://help.clio.com/hc/en-au/articles/9285496802331 ; billing manager (draft, approval): https://www.clio.com/roles/billing-manager/
- Aderant prebill: https://www.aderant.com/blog/friday-feature-paperless-billing-inbox/ ; BigHand PrebillManager: https://www.bighand.com/en-au/our-solutions/prebillmanager/
- Elite 3E Proforma: https://legal.thomsonreuters.com/en/products/3e/proforma ; https://legal.thomsonreuters.com/blog/streamline-the-proforma-process-to-maximize-lawyers-billable-time/
- Trust and IOLTA (Rule 1.15 "Safekeeping Property"): https://www.calbar.ca.gov/index%2Ephp/legal-professionals/maintaining-compliance/client-trust-accounting-iolta/client-trust-account-guidelines-attorneys ; https://iardc.org/Files/ClientTrustAccountHandbook.pdf
- Deadline rolling for weekends and court holidays: https://lawtoolbox.freshdesk.com/support/solutions/articles/16000132316-faq-rolling-rules-for-weekends-and-holidays ; https://www.typelaw.com/?p=3403
- ASC 450 (probable / reasonably possible / remote): https://dart.deloitte.com/USDART/home/codification/liabilities/asc450-10/deloitte-s-roadmap-contingencies-loss-recoveries/chapter-2-loss-contingencies-commitments/2-1-overview
- Timekeeper and timekeeper classification (LEDES 1998B: `TIMEKEEPER_ID`, `TIMEKEEPER_CLASSIFICATION` with PT/AS/PL/OC/LA codes): https://success.mitratech.com/Suite/eCounsel_User_Guides/eCounsel_User_Guide/05_Invoices/50_Smart_Invoice/LEDES_1998B_Format_Schema ; https://ledes.org/ledes-98b-format/ ; Elite 3E timekeepers (set up before clients and matters): https://developerportal.elite.com/doc/3e/odataapi-timekeeper ; CosmoLex "Manage Timekeepers": https://support.cosmolex.com/?p=1435

**Spanish**
- LemonSuite help center (Chile): "asuntos", "formas de cobro", "tarifario", "Socio", tú form: https://intercom.help/ls-enterprise/es/articles/12953888-formas-de-cobro-en-lemonsuite-enterprise ; billing stages *Borrador*, *Pendiente de facturar*, "registro de horas", "trabajos": https://intercom.help/lemonsuite/es/articles/11486266-como-es-el-proceso-de-liquidacion-en-lemonsuite
- Argentine practice software ("asuntos", "causa", "movimientos procesales"): https://aldiaargentina.microjuris.com/2019/06/06/herramienta-recomendada-soft-class-para-abogados/
- NIC 37 in Spanish (provisiones; probable / posible / remota): https://www.ifrs.org/content/dam/ifrs/publications/html-standards/spanish/2025/issued/ias37.html ; Uruguay: https://www.gub.uy/ministerio-economia-finanzas/institucional/normativa/norma-internacional-contabilidad-n-37-nic-37
- Cuota litis: Chile https://www.diarioconstitucional.cl/2024/05/07/honorarios-de-abogado-en-base-a-cuota-litis-debe-ser-pactado-claramente-entre-las-partes-resuelve-la-corte-suprema/ ; Córdoba (Argentina) https://www.rentascordoba.gob.ar/cms/wp-content/uploads/2025/05/ley_n°_11042_–_modifica_co-Codigo-Arancelario-para-Abogados-y-Procuradores.pdf
- Feria judicial and días hábiles: Uruguay CGP https://impo.com.uy/bases/codigo-general-proceso/15982-1988/94 ; Argentina https://www.lanacion.com.ar/sociedad/cuando-es-la-feria-judicial-de-invierno-2025-nid08072025/ ; DPEJ "día feriado" https://dpej.rae.es/lema/d%C3%ADa-feriado
- Pretensiones (Colombia CGP art. 82): https://procesal.uexternado.edu.co/codigo-general/articulo-82-requisitos-de-la-demanda/
- Microsoft localization style guides (Spanish neutral, Mexico; Brazilian Portuguese): https://download.microsoft.com/download/4/3/1/431d9836-40dc-4f2b-aafc-def5c7b5d0f3/spa-neu-StyleGuide.pdf ; https://download.microsoft.com/download/8/e/3/8e349e32-9eb9-4b63-9909-7586b94a24dd/por-bra-StyleGuide.pdf

**Not verified by a source:** *expediente* for Dossier; *castigo* for write-off in a South American legal product; *nombre comercial* vs *nombre de fantasía* by country; *verificación de conflictos*; the exact tú/usted rule in Microsoft's guides. The Domain Expert or a South American reviewer should confirm these.

---

## 5. Decisions on English canonical terms (2026-11-28)

1. **Pre-invoice → Pre-bill: adopted.** North American law-firm finance says *prebill* or *pre-bill* (Aderant, BigHand PrebillManager, "pre-bill review") or *proforma* (Elite 3E). "Pre-invoice" was a calque of *Pré-fatura*; the glossary now lists it under _Avoid_.
2. **Court Calendar → Court Holiday Calendar: adopted.** In US usage a "court calendar" is a court's schedule of hearings. Deadline tools speak of *court holidays* and *non-court days* (LawToolBox, TypeLaw).
3. **Instance: open, for the Domain Expert.** "Instance" for an appeal is a civil-law calque, and in software it also means a running deployment. Candidates: **Proceeding** or **Related Proceeding**.
4. **Rule Catalogue: kept.** The repository's documentation uses British spelling throughout. English UI text follows US spelling ("catalog", "behavior").

No change for **Matter, Client, Invoice, Deadline, Custom Field, Provision** (US GAAP synonym: *loss contingency accrual*), **Functional/Billing Currency** or **Exchange Rate**. These already match North American usage.
