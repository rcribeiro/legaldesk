# LegalDesk 2027 — Plano da Plataforma

Versão de 27/11/2026. Versão de referência, com diagramas: documento compartilhado "LegalDesk 2027 — Plano da Plataforma". Versão em inglês: `docs/PLAN.en.md`.

## Resumo executivo

O **LegalDesk 2027** une o back-office do SISJURI v11 (Delphi 7 + PL/SQL, da TOTVS) e o front-office LegalDesk 12 (.NET Framework 4.8) em uma única plataforma em C#/.NET 10, React e PostgreSQL, vendida como SaaS na AWS ou instalada pelo cliente. A plataforma é da **Legal Desk**, que a constrói; a **TOTVS a revende** à base atual de clientes SISJURI. O programa dura 2 anos e começa com 1 engenheiro e 1 Especialista de Domínio da Legal Desk (o 2º engenheiro entra até a semana 3; o 3º, a confirmar), com agentes de IA (Claude Code) escrevendo a maior parte do código, dos testes e da documentação.

| Marco | Prazo | Resultado |
| --- | --- | --- |
| MVP | Mês 2 | Todos os módulos em seu fluxo essencial, prontos para vender a um escritório novo (sem migração) |
| Pilotos | Mês 3 | 2 clientes atuais migrados do TOTVS Cloud para o SaaS na AWS |
| Ondas 1–4 | Meses 4–22 | Todos os clientes migrados: TOTVS Cloud, on-premises → SaaS, AWS/OCI dedicados, on-premises que permanecem |
| Desligamento | Mês 24 | Legado (SISJURI v11 + LegalDesk 12) aposentado |

Decisões que mais pesam no resultado:

- **Acordo escrito com a TOTVS na semana 1**: direito de analisar o código do SISJURI v11, executá-lo no ambiente de referência e cooperação na migração dos clientes. Sem ele, o trabalho de faturamento não começa.
- **Migração por Cutover único por Tenant**, sem convivência entre legado e nova plataforma. O histórico fechado é pré-carregado semanas antes, e a janela de fim de semana fica só para o Delta (≤ 4 h).
- **Motor de configuração em tempo de execução** desde a fundação: Dossier Types, Custom Fields, Custom Records, Layouts e Automations substituem a geração de DLLs por cliente do LegalDesk 12. Nenhum código específico de cliente e nenhuma regra de negócio no banco.
- **Spec Factory**: agentes inferem as especificações do código legado e caçam bugs com dados reais. O Especialista de Domínio só decide Manter / Corrigir / Descartar. Faturamento, prazos e correção monetária passam por **Parity Run** com zero diferenças não explicadas.
- **Pronto para IA**: servidor MCP no MVP para usuários trabalharem a partir do Claude e de outros clientes de IA, com as permissões do próprio User.
- **Tudo como código** e **plataforma assistiva** (documentação, tours e assistente gerados da mesma fonte, validados pela CI).
- **Custo baixo**: stack gratuita e open source, mais Telerik Reporting (já licenciado). Os itens pagos são AWS, GitHub, Linear, assinaturas do Claude e o uso de IA no produto (vendido como add-on).

## Visão, objetivos e escopo

O objetivo é ter um único produto moderno, leve e barato de operar, que leve o maior número possível de escritórios ao SaaS e permita reduzir o time ao longo do tempo.

| Sistema | Tecnologia | Tamanho próprio | Pontos críticos |
| --- | --- | --- | --- |
| SISJURI v11 (`C:\ProjetosTotvsDGF`, código da TOTVS) | Delphi 7 VCL desktop, dbExpress direto no Oracle, 96 relatórios Crystal 11 | ~430 mil linhas Pascal + ~260 mil DFM | ~40% do faturamento em PL/SQL (`SSJR.FAT_FATURAMENTO` ~8,6 mil linhas); sem CI; sem DDL base completa; forks por cliente |
| LegalDesk 12 (`C:\ProjetosLegaldesk`) | .NET Framework 4.8, MVC 5, Web API 2/OData, EF6; front Durandal/Knockout + Vue 3 com Kendo | ~935 mil linhas C#, ~405 mil JS próprio | Sincronismo bidirecional por 293 triggers no mesmo Oracle; configurador que reescreve DLLs por cliente; Hangfire Pro e Kendo pagos; IIS/Windows |

Ativos reaproveitados como especificação: as 298 regras de `.ia\rules.md`, 4.586 testes xUnit, ~3.160 testes Playwright e o Design System **juriTIs DS Core** no Figma.

**Objetivos**

1. Uma plataforma única (back-office + front-office) em PostgreSQL, sem dependência de Oracle.
2. Migrar 100% dos clientes atuais, de forma previsível e com janela curta.
3. Rodar em SaaS multi-Tenant (AWS) e instalada em qualquer nuvem ou on-premises, com o mesmo artefato.
4. Experiência moderna (referência Conta Azul) com a identidade LegalDesk/juriTIs ("distribuído pela TOTVS" onde for revendido).
5. Multi-idioma (pt-BR, en, es) e multimoeda; fiscal e bancário somente Brasil.
6. Confiável, escalável, leve e performática, com custo mínimo de licenças.

**Princípios**

- Reconstruir apenas o que os clientes usam de fato (medido por uso), não 20 anos de funcionalidades.
- O legado é especificação, não código a traduzir; para regras fiscais, a lei é a especificação.
- Humanos decidem; agentes executam. Tudo que pode ser verificado automaticamente é verificado pela CI.
- Congelamento de funcionalidades no legado a partir de agora: só mudanças legais/fiscais (IBS/CBS, NFS-e Nacional, REINF), bugs críticos e segurança.

## Arquitetura e stack

O LegalDesk 2027 é um **monólito modular** em C#/.NET 10 sobre PostgreSQL, com front-end React, empacotado como containers Linux idênticos para SaaS e on-premises. Todas as telas são desenhadas pelo motor de configuração. Cada decisão está registrada como ADR em `docs/adr/`.

Quatro canais (navegador/PWA, add-in do Outlook, integrações via REST + webhooks + MCP, Console Legal Desk) chegam a um único backend, cujos módulos só conversam por interfaces internas e eventos, sobre PostgreSQL (schema por Tenant), armazenamento S3, Keycloak e serviços externos (NFS-e, bancos, PTAX).

| Camada | Escolha | Custo | ADR |
| --- | --- | --- | --- |
| Backend | C# / .NET 10 LTS, ASP.NET Core, EF Core + Npgsql | Gratuito (MIT) | 0005 |
| Estrutura | Monólito modular (Jurídico, Tempo e Despesas, Faturamento, Contas a Receber/Pagar, Exportação Contábil…) + processo worker | — | 0007 |
| Configuração | Motor em tempo de execução: Dossier Types, Custom Fields, Custom Records, Layouts, permissões por campo, linguagem de expressões segura | — | 0019 |
| Automação | Um único motor de Automation (evento → condição → ações), sem scripts | — | 0020 |
| Banco | PostgreSQL; um schema por Tenant; banco dedicado para grandes Tenants | Gratuito | 0002 |
| Regras | Somente no código; nada de triggers/procedures de negócio | — | 0003 |
| Modelo de dados | Novo modelo de domínio; toda linha migrada guarda `legacy_source` + `legacy_id` | — | 0016 |
| Front-end | React + TypeScript + Vite + shadcn/ui, tema gerado do juriTIs DS Core (identidade LegalDesk/juriTIs) | Gratuito | 0006 |
| Identidade | Keycloak (MFA, SSO Entra ID/Google/SAML) | Gratuito | 0010 |
| IA externa | Servidor MCP remoto sobre a API pública, com as permissões do User, habilitado pelo Tenant Admin | — | 0022 |
| Empacotamento | Um artefato: Kubernetes (SaaS) e Docker Compose/k3s (on-premises), PostgreSQL embarcado no pacote on-premises | Gratuito | 0004 |
| Customização | Somente configuração, Automations, API + webhooks; zero código por cliente | — | 0009 |
| Idiomas e fiscal | pt-BR, en, es; multimoeda; fiscal/bancário só Brasil | — | 0008 |
| SaaS | AWS `sa-east-1` (EKS, RDS PostgreSQL, S3), contas da Legal Desk; dados no Brasil | Pago (uso) | 0011, 0012, 0021 |
| Infraestrutura | Tudo como código: OpenTofu, Helm, Argo CD (GitOps) | Gratuito | 0018 |
| Relatórios | Telerik Reporting (já licenciado; .NET 8+ em Linux via SkiaSharp): relatórios `.trdp` do LegalDesk 12 migrados e designer web para os Tenants | Licença existente | 0005 |
| Jobs | Gratuitos (Quartz.NET ou fila em PostgreSQL) no lugar do Hangfire Pro | Gratuito | 0005 |

Integrações do MVP: NFS-e Padrão Nacional (+ São Paulo se necessário), IBS/CBS desde o início, boleto/CNAB e PIX, PTAX do Banco Central, LegalData (publicações e monitoramento). Depois do MVP: SPED/EFD/REINF/DIRF, Protheus, GED (iManage, LegalDocs, OneDrive), TAE, peticionamento Loy, add-in do Outlook.

## Escopo do MVP (mês 2) e dos pilotos (mês 3)

No mês 2, um escritório novo consegue operar todo o ciclo de receita e o núcleo jurídico sozinho, guiado pelo Setup Checklist. No mês 3, 2 clientes atuais do TOTVS Cloud operam no SaaS após Cutover.

| Área | MVP — mês 2 | Pilotos — mês 3 | Depois |
| --- | --- | --- | --- |
| Cadastros | Clients, Matters, profissionais, escritórios/empresas, moedas, tabelas de honorários | Ajustes do uso real dos pilotos | — |
| Jurídico | Dossiers com 6 Dossier Types padrão (Cível, Trabalhista, Tributário, Consultivo, Contratos, Atos Societários), Lawsuits e Instances, partes, Deadlines pelo Court Holiday Calendar, agenda, andamentos, Publications via LegalData + triagem manual, Automation "andamento cria prazo" | Claims, Provisions e correção monetária por índices oficiais, relatório de contingência, Automation completa, triagem de Publications com IA | Mais fornecedores |
| Tempo e despesas | Timesheet, despesas, adiantamentos | Add-in do Outlook (antes da maioria dos Cutovers) | — |
| Faturamento | Pre-bill → Invoice → NFS-e Nacional (+ SP) → boleto/PIX → baixa; multipagador, write-off, multimoeda, IBS/CBS | Parity Run aprovado nos dados dos pilotos | Outros municípios sob demanda |
| Financeiro | Contas a receber e a pagar básicas, caixa, conciliação bancária | DDA, CNAB dos bancos dos pilotos | — |
| Contábil | Exportação de lançamentos para a contabilidade do escritório | — | SPED/EFD/REINF/DIRF, Controladoria, Gerencial |
| Outros módulos | — | Conforme uso dos pilotos | Controle orçamentário, CRM, arquivo físico, GED, Protheus |
| Plataforma | Motor de configuração (Custom Fields, Custom Records, Layouts), Tenant Admin, Console de Operações básico, Keycloak, auditoria, LGPD, pt-BR/en/es, servidor MCP (leitura + lançamentos seguros) | Console completo, Cutover Playbook, Configuration Translator, Release Rings | Assistente com dados (opt-in) |
| Assistência | Feature Guides, Guided Tours, Setup Checklist, Help Assistant (só documentação), "Novidades" | Primeira funcionalidade de IA no produto | Assistente com dados do Tenant |
| Relatórios | Telerik Reporting: relatórios padrão + Excel em toda grade + documentos ao Client | Relatórios .trdp dos pilotos migrados + designer web de relatórios | Metabase OSS embarcado |

O que define "pronto" no MVP: um escritório fictício de teste completa o Setup Checklist e emite sua primeira Invoice com NFS-e válida em homologação, sem ajuda humana.

### Marcos do faturamento (linha de base de 30/11/2026, revista em 04/12/2026)

A linha de faturamento acima é entregue por etapas. Uma data quer dizer "na main, CI verde, revisado". Cada etapa inclui sua Pre-load do SISJURI v11 / LegalDesk 12 e uma verificação de paridade com o legado na base legada sintética; a paridade com dados reais depende do ambiente de referência isolado (ADR-0015, ADR-0025).

| # | Marco | Linha de base | Agora |
| --- | --- | --- | --- |
| M1 | Tabelas de honorários e valorização, Pre-load das tabelas, paridade da valorização | ~4–5/12/2026 | Concluído em 01/12/2026 |
| M2 | Pré-faturas por hora e honorário fixo, revisão por caso, Pre-load das Regras de faturamento, Parity Report v1 | ~10–12/12 | Em andamento |
| M3 | Todos os Tipos de honorário conhecidos (Misto, Valor mínimo, limites, parcelas, correção monetária, conversão de moeda), com migração e paridade | ~18–20/12 | Em andamento; êxito adiado pelo dono do produto |
| M4 | Lotes de pré-faturas (em segundo plano, agendáveis) | ~22/12 | Núcleo na main |
| M5 | Minuta → Fatura (continuidade da numeração, documento, cancelamento e reemissão), Pre-load do histórico de faturas, paridade dos totais | ~29–30/12 | Em andamento |
| **5b** | **Despesas** (`docs/specs/expenses.md`): lançamentos de despesa em Tempo e despesas, Tipos de despesa com classe reembolsável ou tributável por unidade do escritório, faturadas na mesma pré-fatura e fatura por padrão (separadas quando a regra de faturamento pede), faixa de numeração só de despesas, revisão das linhas de despesa, Pre-load das despesas do legado e paridade dos totais de despesa faturados | — | **Incluído em 04/12/2026**: ~1,5–2 semanas depois do M5 (início a meados de janeiro de 2027) |
| M6 | NFS-e Padrão Nacional (+ São Paulo) em homologação | ~meados de jan/2027 | **~1 semana depois** (~fim de janeiro de 2027), após o 5b, porque as despesas tributáveis mudam a base da NFS-e. Dependências externas: certificado, inscrição municipal |
| M7 | Boleto/PIX, baixa, migração dos títulos em aberto | ~fim de jan/2027 | Sem mudança (decidido pelo dono do produto em 04/12/2026): não espera o M6 (precisa das faturas emitidas do M5, não da NFS-e), então corre em paralelo com o M6 |

A paridade com os dados reais dos pilotos continua na prontidão dos pilotos (mês 3).

## Módulo Jurídico e motor de configuração

O módulo Jurídico é o mais usado e o mais configurado do LegalDesk 12. Por isso a flexibilidade dele vira o motor de configuração da plataforma inteira, construído na fundação (ADR-0019, ADR-0020).

**O que o LegalDesk 12 tem hoje (levantamento do código)**

- **Um registro polimórfico:** `JUR_ASSUNTO` (136 colunas) serve a processos, contratos, atos societários, pareceres e solicitações, em 11 tipos. Em volta dele estão 119 tabelas `JUR_*` e 1.615 colunas:
    - partes
    - desdobramentos (recursos e incidentes)
    - andamentos
    - compromissos e prazos
    - pedidos com valores provável/possível/remoto
    - garantias e depósitos judiciais
- **Variação por tipo e perfil:**
    - 67 classes de tela escritas à mão
    - um configurador que **reescreve as DLLs por cliente**, exige reinício e é operado por consultores
    - um cliente real (Vezzi) tem cerca de 1.484 telas customizadas
- **Cinco mecanismos de automação diferentes**, incluindo um interpretador de scripts configurado por SQL.
- **Cálculos:**
    - prazos contados só com feriados do escritório, sem calendário forense
    - correção monetária por fórmulas em texto no banco

**Como fica no LegalDesk 2027**

| Tema | Decisão | Quando |
| --- | --- | --- |
| Modelo | Matter (Caso, faturamento) → Dossiers (Assunto) de um Dossier Type → Lawsuit com Instances (Desdobramentos) | MVP |
| Dossier Types | Metadados em tempo de execução definem campos, seções, registros filhos, Layouts, regras e Automations por tipo, com variantes por perfil; 6 tipos padrão editáveis | MVP |
| Motor de configuração | Custom Fields, Custom Records, Layouts, listas e lookups em cascata, permissões por campo, linguagem de expressões segura (CEL ou JsonLogic, decidida em spike na semana 2), versionado com histórico e rollback, editável no Tenant Admin. Nada de SQL ou código | Fundação (semanas 1–6) |
| Automation | Um motor único: evento → condição → ações. Ações: criar prazo ou árvore de tarefas; distribuir por rodízio, carga, responsável, área, UF, comarca ou Client; notificar; alterar campo; chamar webhook. Log de execução e proteção contra loop | Básico no MVP; completo antes da Onda 1 |
| Court Holiday Calendar | Feriados nacionais, estaduais e municipais, recesso forense (20/12–20/01), suspensões por tribunal mantidas no Console, feriados do escritório; contagem em dias úteis ou corridos conforme a lei. Passa pela Spec Factory completa | MVP; feed de suspensões nos pilotos |
| Claims e Provisions | Índices oficiais tipados e versionados (IPCA-E, INPC, Selic, TR, tabelas dos tribunais) no lugar das fórmulas; relatório de contingência auditável (CPC 25 / IAS 37); Parity Run contra o `LegalCalculator` | Pilotos |
| Publicações | LegalData primeiro, atrás de uma interface de provedor; mapeamento padrão no lugar dos layouts XSL | MVP |
| Migração da configuração | Configuration Translator converte dicionário (E/T/O/S), classes de tela, campos `C_*`, tabelas `LDESK_CUSTOM`, preferências e regras por perfil. O Readiness Scan lista o que não traduz (scripts `SIS_GATILHO`, restrições em SQL, layouts XSL) para decisão explícita | Pilotos |

O motor de configuração é o maior item novo do plano e o principal motivo para começar com 2 engenheiros: um constrói a plataforma e o motor, o outro o domínio.

## Roadmap de 2 anos e ondas de migração

As ondas avançam do ambiente que mais controlamos para o que menos controlamos; o legado é desligado no mês 24. Dentro de cada onda, escritórios pequenos e simples vão primeiro e os mais customizados por último.

| Onda | Meses | Quem | Destino |
| --- | --- | --- | --- |
| Fundação e MVP | 0–2 | — | — |
| Pilotos | 2–3 | 2 clientes do TOTVS Cloud | SaaS AWS |
| Módulos pós-MVP | 3–22 | — | — |
| Onda 1 | 4–9 | Demais clientes do TOTVS Cloud | SaaS AWS |
| Onda 2 | 6–15 | On-premises que aceitam ir para SaaS (com incentivo: desconto ou congelamento de preço) | SaaS AWS |
| Onda 3 | 9–18 | Clientes dedicados em AWS e OCI | SaaS ou instalação dedicada na nuvem do cliente |
| Onda 4 | 12–22 | On-premises que permanecem on-premises | Pacote on-premises |
| Folga | 22–24 | — | Desligamento do legado no mês 24 |

Em paralelo às ondas, módulos pós-MVP entram por ordem de necessidade dos Tenants da próxima onda: um Tenant só migra quando todo módulo que ele usa existe na nova plataforma (ADR-0001). No mês 6, o tamanho do time do ano 2 é decidido com base na vazão real medida.

## Estratégia de migração

Cada Tenant migra em um único Cutover de fim de semana. A janela fica reduzida ao Delta porque todo o histórico fechado já foi pré-carregado e conciliado semanas antes (ADR-0001, ADR-0017). Clientes revendidos mantêm o contrato com a TOTVS: o Cutover é uma atualização de produto, não uma troca de fornecedor (ADR-0021).

**Modelo de dados.** O novo banco não copia o legado (ADR-0016). Os três schemas atuais (`RCR`, `SSJR`, `LDESK`) têm tabelas duplicadas mantidas por 293 triggers. No novo banco:
- Há uma tabela por conceito, com tipos corretos: dinheiro em `numeric` + moeda, datas reais, chaves estrangeiras.
- O desempenho é planejado: índices pelo uso real, particionamento por período, modelos de leitura para relatórios.
- Cada entidade tem uma Mapping Spec Legado → Novo, gerada por agentes a partir de um dump de schema real.
- Bugs de dados viram Intentional Divergence ou regra de saneamento na origem.

**Configuração e relatórios do cliente.** No mesmo Cutover, o Configuration Translator converte a configuração do LegalDesk 12 do Tenant em metadados do novo motor, e um teste confirma que cada tela migrada mostra os mesmos campos. Os relatórios Telerik `.trdp` do Tenant são migrados trocando a fonte de dados.

**Cutover Playbook**

| Quando | Etapa | Critério de saída |
| --- | --- | --- |
| Semana −8 | Readiness Scan automático: módulos e preferências em uso, customizações (→ configuração ou descarte), volume, problemas de dados, Intentional Divergences, bloqueios | Nota de prontidão "go"; nenhum bloqueio |
| Semanas −8 a −4 | Saneamento dos dados no próprio legado, com o cliente | Problemas críticos zerados |
| Semanas −6 a −2 | Pre-load do histórico fechado (anterior ao último período contábil fechado), conciliado | Zero diferenças |
| Semanas −6 a −1 | ≥ 3 ensaios completos cronometrados em cópias novas | Último ensaio: zero diferenças e < 50% da janela |
| Semanas −2 a 0 | Sandbox com os dados do próprio cliente: treinamento + aceite dos usuários | Aceite formal do cliente |
| Sexta 19h | Legado em somente leitura; migração do Delta (hash por linha) | Delta ≤ 4 h |
| Sábado | Conciliação automática: contagens, saldo por Client, aging de recebíveis, Pre-bills abertas, totais contábeis | Assinada pelo financeiro do cliente |
| Domingo 18h | Go / no-go. No-go = legado reaberto na segunda, intacto | Decisão registrada |
| Semanas +1 e +2 | Hypercare: canal dedicado, saúde do Tenant no Console | Tickets sob controle |
| Dia +30 | Legado (somente leitura) arquivado | — |

**Cuidados que evitam rejeições no primeiro dia:**
- As numerações continuam exatamente de onde o legado parou: NFS-e/RPS, nosso-número do boleto e número da Invoice.
- Certificados digitais e convênios bancários são validados nos ensaios.
- Cada Tenant recebe antes a lista de Intentional Divergences que o afetam.

Depois do go-live não há rollback para o legado, apenas correção para frente. Para Tenants que permanecem on-premises, a mesma ferramenta roda como container na rede do cliente e os dados não saem dela.

## Desenvolvimento agêntico com IA

Agentes escrevem o código, os testes, a documentação e as especificações. Os engenheiros cuidam da arquitetura, das revisões e do pipeline. O Especialista de Domínio decide apenas o que só um humano pode decidir.

**Spec Factory (por Capability, começando pelo faturamento — ADR-0014)**

1. **Catálogo (agentes):** o Rule Catalogue é montado a partir de:
    - PL/SQL: `SSJR.FAT_FATURAMENTO`, `FAT_FN_INDICE_*`, `FNMULTIPAYER` e 66 triggers
    - Delphi: `uFaturamento.pas` e o SQL dos data modules
    - regras do LegalDesk 12: o projeto `Rule` e `.ia\rules.md`
    - fórmulas dos relatórios Crystal
    - as 194 chaves de preferência

    A análise do SISJURI v11 depende do acordo com a TOTVS (ADR-0021).
2. **Comportamento real (automático):** cada Invoice histórica vira Acceptance Example, junto com os lançamentos, tabelas e câmbios que a geraram. Quando isso não bastar, o PL/SQL legado é executado no ambiente de referência com dados anonimizados (ADR-0015). Invoices corrigidas manualmente são marcadas como não confiáveis.
3. **Duas redações independentes (agentes):** dois agentes escrevem a Spec sem ver um ao outro, e um terceiro compara. Formato: regras em linguagem simples + tabelas de decisão + exemplos + rastreabilidade.
4. **Caça a bugs (agentes):** cada possível bug vira um Suspect com evidências, e o agente propõe Manter / Corrigir / Descartar. Sinais:
    - divergência PL/SQL × Delphi ou v11 × LegalDesk 12
    - desacordo entre as duas redações
    - conflito com a Regulation Reference (ISS, IRRF, PIS/COFINS/CSLL, LC 116, LC 214/2025, regras de prazo do CPC)
    - anomalias nos dados
    - histórico de correções e tickets do SysAid
    - código nunca usado
5. **Portão do Especialista de Domínio:** revisa as tabelas de decisão e decide cada Suspect. Cada "Corrigir" vira Intentional Divergence. Meta: poucas horas por Capability.
6. **Construção (agentes):** testes gerados dos exemplos, mais testes de invariantes com milhares de entradas aleatórias. Exemplos de invariantes:
    - os itens somam o total
    - o rateio multipagador soma 100%
    - a retenção nunca é negativa
    - a ida e volta de câmbio fica dentro da tolerância
7. **Parity Run (portão automático):** nova plataforma × legado nas mesmas entradas. Só passa com zero diferenças que não sejam Intentional Divergences. É repetido por Tenant nos ensaios de Cutover.
8. **Comunicação:** cada Tenant recebe a lista de Intentional Divergences que o afetam antes do Cutover.

Faturamento, prazos e Claims/correção monetária usam o fluxo completo. Áreas menos sensíveis usam o fluxo simplificado: Spec inferida do legado, revisada pelo especialista, sem as etapas 3 e 7.

**Fluxo diário de entrega**

1. A Spec aprovada vira issues no Linear.
2. Agentes Claude Code implementam em paralelo, uma funcionalidade por agente, em git worktrees separadas. Cada um escreve testes unitários, de integração e Playwright, atualiza o Feature Guide e abre o PR.
3. A CI roda tudo e sobe um ambiente de preview por PR; um segundo agente revisa o PR.
4. Um engenheiro aprova e faz o merge; o especialista valida o comportamento no preview quando necessário.
5. Convenções no repositório (`CLAUDE.md`, templates de módulo, skills, hooks) e um **módulo de ouro** mantêm a consistência. O módulo de ouro é Clients e Matters, construído à mão sobre o motor de configuração nas semanas 1–2.

**Dados:** nenhum agente nem notebook de desenvolvedor toca dados reais. As cópias passam por anonimização dentro de um ambiente de referência Oracle fechado:
- Nomes, CPF/CNPJ, endereços, e-mails e números de Lawsuit são trocados por falsos consistentes.
- Valores, datas, câmbios e relações são preservados.
- Os pilotos autorizam esse uso em contrato ou DPA.

**Rotina diária do núcleo**

| Horário | Engenheiros (cada um com 1–2 frentes) | Especialista de Domínio |
| --- | --- | --- |
| 08:30 | Revisar o que os agentes produziram durante a noite: CI, PRs abertos por agentes em segundo plano, relatórios de Parity Run | Fila de Suspects da Spec Factory: Manter / Corrigir / Descartar |
| 09:00 | Daily de 15 minutos (todos): merges de ontem, Specs bloqueadas, o que o especialista decide hoje | Idem |
| 09:15–12:00 | Transformar Specs aprovadas em briefings; disparar 3–5 agentes Claude Code em paralelo (um por worktree); revisar e fazer merge dos PRs à medida que terminam | Aprovar Specs e tabelas de decisão; conferir funcionalidades prontas no ambiente de preview |
| 13:00–16:00 | Segunda leva de agentes; arquitetura e problemas difíceis à mão com o Claude (motor de configuração, plataforma, ferramenta de migração); corrigir testes instáveis | Plantão de dúvidas de engenheiros e agentes; manter a Regulation Reference; escrever os Acceptance Examples que os dados do legado não fornecem |
| 16:00–17:00 | Programar os jobs noturnos de agentes: mineração do Rule Catalogue, Parity Runs, testes, tradução de Feature Guides | Aprovar o rascunho das notas de versão (em dia de release) |
| Sexta | Revisar o relatório semanal (~10 min); meio dia de retrospectiva e melhoria do `CLAUDE.md`, skills e templates com base nos erros dos agentes | Idem |

O Claude Code no terminal é a ferramenta principal. O VS Code (gratuito, com a extensão C# open source) fica instalado como opcional, para depurar passo a passo, ver diffs e navegar no código. Ninguém é obrigado a usar uma IDE.

## Plataforma assistiva

Toda ajuda ao usuário nasce de uma única fonte por Feature, o Feature Guide, e a CI impede que ela fique desatualizada (ADR-0013).

| Recurso | Como funciona | Quando |
| --- | --- | --- |
| Feature Guide | Pasta junto ao código de cada Feature: documentação em pt-BR/en/es, definição do Guided Tour, ajuda de campo, screenshots. CI falha se faltar guia, idioma ou se um tour apontar para elemento inexistente; screenshots recapturados pelo Playwright a cada release | MVP |
| Documentação técnica | Gerada: referência da API (OpenAPI), módulos e arquitetura, ADRs, diagrama do banco. Site estático gratuito (Docusaurus ou Astro Starlight) + dentro do app | MVP |
| Guided Tour | Na primeira visita a cada Feature; pulável, repetível pelo menu de ajuda, progresso por User. Biblioteca MIT (ex.: driver.js) | MVP |
| Setup Checklist | Empresa e escritórios, certificado para NFS-e, contas bancárias, importação de Clients e Matters por planilha, convite de Users | MVP |
| Estados vazios e "Novidades" | Telas vazias explicam o próximo passo; painel "Novidades" alimentado pelas notas de versão | MVP |
| Help Assistant nível 1 | Responde só com base nos Feature Guides, com links diretos para a tela e botão "mostre-me" que inicia o tour. Ligado por padrão (não envia dados do Tenant), modelo pequeno e barato, incluído na assinatura | MVP |
| Escalonamento | Quando não resolve, abre ticket de suporte com a conversa, a tela e o erro; o suporte revisa semanalmente as perguntas sem resposta e melhora os guias | MVP |
| Help Assistant nível 2 | Responde com dados do Tenant, com as permissões do User, reaproveitando as ferramentas do MCP; opt-in com consentimento LGPD; parte do add-on de IA | Após pilotos |
| IA no produto | Triagem de Publications, redação de lançamentos de tempo, revisão de Pre-bill, busca em linguagem natural. Desligada por padrão, medida e vendida como add-on | A partir dos pilotos |

**Notas de versão automáticas.**
1. Cada PR referencia sua issue do Linear e um rótulo (`feature`, `fix`, `breaking`, `internal`).
2. Ao marcar uma release, uma GitHub Action reúne os PRs e o Claude redige notas para três públicos: Users (em 3 idiomas), Tenant Admins e técnico/integradores.
3. O rascunho chega como PR e o especialista aprova em minutos. O merge publica em "Novidades", no site de documentação e no pacote on-premises.

As notas acompanham os feature flags: o Tenant vê a novidade quando ela é ligada para ele, não quando o código é publicado.

## Ambientes

No começo são 2 ambientes na nuvem; no mês 2 são 4, todos criados pelos mesmos módulos OpenTofu.

**Ambiente local (um comando: `devcontainer up` ou `make up`)**

| Serviço | Para quê |
| --- | --- |
| Docker Desktop (gratuito para a Legal Desk: menos de 250 pessoas e de US$ 10 milhões de receita) | Host dos containers no Windows |
| .NET 10 SDK, Node LTS, navegadores do Playwright, Claude Code | Ferramentas, dentro do dev container |
| PostgreSQL | Um banco; cada worktree de agente usa seu próprio schema, para agentes em paralelo não colidirem |
| Keycloak | Login com Tenants e Users de teste |
| API + worker + web do LegalDesk (hot reload) | A aplicação |
| Mailpit e MinIO | E-mail de saída e armazenamento S3, só local |
| Dados de exemplo | Um Tenant de demonstração anonimizado + geradores de dados sintéticos |

Testes de integração usam Testcontainers. Agentes rodam os mesmos comandos da CI. Nenhum dado real de cliente fica em notebook.

**Ambientes compartilhados**

| Ambiente | Para quê | Quando |
| --- | --- | --- |
| CI | Temporário por execução (Testcontainers) | Semana 1 |
| Cluster de desenvolvimento (AWS) | Previews por PR + um namespace "demo" compartilhado para o especialista e demonstrações comerciais | Semana 2 |
| Referência do legado (Oracle, fechado) | Anonimização, captura de comportamento, Parity Runs | Semana 2 (após o acordo com a TOTVS) |
| Staging | Cópia da produção: validação de release, testes de carga, ensaios de Cutover | Mês 2 |
| Produção SaaS | Clientes | Mês 2 |
| Teste on-premises | Uma VM com o pacote on-premises em k3s, instalado e atualizado toda noite pela CI | Mês 3 |

## Operação do SaaS

O SaaS é operado por dois consoles construídos no próprio repositório, sobre uma infraestrutura em que nada é alterado manualmente em produção.

**Consoles**

- **Tenant Admin**, no app, para o administrador do escritório. Entra no MVP. Cobre:
    - Users, perfis e SSO
    - Tenant Settings, Custom Fields e Layouts (editor de configuração)
    - log de auditoria
    - consentimentos de IA e MCP
    - uso e plano
- **Console de Operações**, só para a equipe Legal Desk. Usa um realm Keycloak separado com MFA, e toda ação é auditada. Versão básica no MVP; completa nos pilotos. Cobre:
    - ciclo de vida do Tenant: criar, suspender, restaurar, exportar, exclusão LGPD
    - planos e direitos
    - feature flags e Release Rings (interno → pilotos → early adopters → todos)
    - saúde por Tenant e acompanhamento de Cutovers
    - suspensões dos tribunais para o Court Holiday Calendar
    - acesso de suporte com prazo e consentimento
    - medição de uso exportada ao faturamento: TOTVS para Tenants revendidos, Legal Desk para vendas diretas
    - visão das instalações on-premises: versão, licença, heartbeat

**Tudo como código (ADR-0018)**

| Camada | Ferramenta gratuita |
| --- | --- |
| Ambiente de desenvolvimento | Dev Container + Docker Compose — um comando, para pessoas e agentes |
| Configuração dos agentes | `CLAUDE.md`, `.claude/` (settings, skills, hooks, subagentes, MCP) |
| CI/CD | GitHub Actions |
| Nuvem | OpenTofu (rede, EKS, RDS, S3, KMS, IAM, backups), estado criptografado no cliente |
| Deploy | Helm + Argo CD (GitOps); pacote on-premises gerado dos mesmos charts |
| Banco | Migrações versionadas aplicadas a todos os schemas de Tenant |
| Identidade e monitoramento | Provider Keycloak do OpenTofu; dashboards e alertas Grafana versionados |
| Segurança | Kyverno, Checkov, Renovate, cosign, SBOM (Syft) |
| Segredos | Nunca no Git: AWS Secrets Manager + External Secrets (SaaS), SOPS (on-premises) |
| Preview | Namespace temporário por PR com dados anonimizados |

Exceção: dados e configuração de cada Tenant são operações de runtime pelo Tenant Admin ou pelo Console (auditadas), não IaC. As definições de feature flags continuam no código.

**Confiabilidade, segurança e LGPD**

- Dados do SaaS no Brasil (`sa-east-1`); backup diário + recuperação pontual (PITR), teste de restore mensal.
- Disponibilidade: 99,5% no ano 1, 99,9% no ano 2. Desempenho: telas p95 < 300 ms; Pre-bill de 1.000 linhas < 5 s.
- Dimensionamento: ~50 Tenants e 2.000 Users simultâneos no ano 1, ~300 Tenants no ano 2, com testes de carga antes dos pilotos.
- Trilha de auditoria append-only por Tenant, criptografia em repouso e em trânsito, criptografia e permissões por campo para dados sensíveis, fluxo LGPD (consentimento, acesso, exclusão, retenção). Cadeia de DPAs: cliente → TOTVS → Legal Desk para Tenants revendidos.
- On-premises: release mensal estável, ferramenta de atualização com rollback automático, suporte às 2 últimas versões; contrato on-premises mais caro para incentivar o SaaS.
- Observabilidade: OpenTelemetry → Grafana, Prometheus, Loki.
- Segurança de borda e endurecimento da plataforma (ADR-0058): AWS WAF + Shield Standard no SaaS (Coraza + OWASP CRS nos demais), Gateway API com Envoy Gateway, limites de requisições por Tenant e User, cabeçalhos de segurança, endurecimento do Keycloak, ClamAV nos uploads, limites contra vizinho barulhento, fluxo de eventos de segurança, backups Multi-AZ sem cópia fora do Brasil, varredura da cadeia de suprimentos e teste de intrusão antes do primeiro Cutover piloto.
- Modelos de operação (ADR-0059): o escritório escolhe na implantação, e troca depois, como fatura (Faturamento centralizado ou Escritório enxuto); o modelo marca as permissões dos perfis padrão e algumas configurações, mostra antes tudo o que muda e nunca desfaz um ajuste do escritório sem que o administrador marque. Só configuração, nenhum código por tipo de escritório.

**Portão de avaliação de IA.** O portão existe antes da primeira funcionalidade de IA.
- **Conjunto de avaliação:** cada funcionalidade de IA tem um conjunto versionado de casos reais anonimizados com resultado esperado. Todo 👎 de produção vira caso novo.
- **Notas:** determinísticas quando possível, e Claude como avaliador com checklist para texto livre.
- **Portão:** toda mudança de prompt ou de modelo é um PR que roda as avaliações e mostra qualidade, custo e latência contra o atual. O PR não entra se a qualidade cair abaixo do limite. As avaliações rodam também todas as noites.
- **Liberação:** um modelo novo passa pelos Release Rings.
- **Configuração:** o modelo é configurado por funcionalidade, atrás de uma interface única.

**Versionamento**

| Camada | Esquema | Exemplo | Regra |
| --- | --- | --- | --- |
| Nome comercial | Geração + ano | LegalDesk 2027 | Muda só em um salto de geração, não todo ano |
| SaaS | Entrega contínua; build no "Sobre" | `2027.3.14+a1b2c3d` | Todo Tenant sempre na versão atual; Release Rings e feature flags controlam o que cada um vê |
| On-premises e dedicados | Calendário `AAAA.M.patch` | `2027.3.0`, `2027.3.1` | Uma release estável por mês; as 2 últimas têm suporte |
| API pública e servidor MCP | Semântico, versão maior na URL | `/api/v1`, MCP `v1` | Mudança incompatível = nova versão maior; a anterior funciona por pelo menos 12 meses após o aviso de descontinuação |
| Configuração e schema | Migrações versionadas | — | Exportações de configuração registram a versão de schema em que foram feitas |

## Métricas, KPIs e acompanhamento semanal

Os indicadores entram em camadas, cada uma respondendo à pergunta daquela fase, e o progresso é medido pelo que está comprovado, não por tickets fechados.

| A partir de | Indicadores | Pergunta que responde |
| --- | --- | --- |
| Dia 1 (engenharia) | DORA (frequência de deploy, lead time, taxa de falha, tempo de restauração), duração da CI, PRs por semana, % de PRs de agentes com retrabalho humano, defeitos em produção, % de Acceptance Examples do legado passando, custo de IA por PR | O modelo de núcleo pequeno + agentes funciona? |
| MVP, mês 2 (operação e produto) | SLOs (disponibilidade, latência p95, erros, fila de jobs), % do Setup Checklist concluído, tempo até a primeira Invoice, adoção por Feature, conclusão de tours, taxa de resolução do Help Assistant, perguntas sem resposta, 👍/👎, uso do MCP | Um escritório novo começa sozinho? Onde trava? |
| Pilotos, mês 3 (Cutover) | Diferenças de conciliação (= 0), cobertura da tradução de configuração, ensaios realizados, duração do Cutover, rollbacks, tickets por Tenant nos primeiros 30 dias, taxa de rejeição de NFS-e | A próxima onda pode começar? |
| Ondas, mês 4+ (negócio) | % de clientes migrados por onda, mix SaaS × on-premises, MRR/ARR do SaaS, churn na migração, custo de infraestrutura por Tenant, margem bruta, custo de manutenção do legado, CSAT/NPS, tickets por Tenant, tamanho do time × vazão | Estamos atingindo SaaS, custo menor e time reduzido? |

Ferramentas: OpenTelemetry → Grafana (operação); eventos de produto sem dados pessoais em um schema analítico no PostgreSQL + Metabase OSS (produto e negócio); APIs do GitHub e do Linear (engenharia).

**Relatório semanal automático para a diretoria**

- **Três pipelines de progresso:** Capabilities (catalogada → Spec aprovada → construída → Parity Run aprovado → liberada); Features (construída → Feature Guide → no escopo); Tenants (Readiness Scan → saneado → Pre-load → ensaios n/3 → sandbox → em produção).
- **Fonte:** marcos (MVP, Pilotos, cada onda) como Projects no Linear com datas-alvo; GitHub, CI, resultados de Parity Run e KPIs alimentam automaticamente.
- **Toda sexta-feira** uma GitHub Action agendada coleta os dados e o Claude redige uma página de status em pt-BR. Ela traz:
    - farol geral
    - avanço por marco contra o plano, com burn-up
    - principais riscos
    - decisões pedidas à diretoria e ao patrocinador TOTVS
    - KPIs
- **Publicação:** um dashboard vivo, com histórico semanal, de onde a apresentação é feita, e um Project update no Linear para o time. O responsável revisa o rascunho em ~10 minutos antes da reunião. Se a diretoria preferir slides, o mesmo dado gera um deck semanal.

## Equipe e papéis

Todo o time do LegalDesk 2027 vem da Legal Desk (cerca de 120 pessoas, 40 no desenvolvimento, 18 engenheiros). O núcleo começa com 1 engenheiro (plataforma) e o Especialista de Domínio; o engenheiro de domínio entra até a semana 3; o restante mantém o legado e entra por etapas. Um patrocinador nomeado da TOTVS aprova escopo, o relatório semanal e decisões comerciais da revenda.

| Papel | Pessoas | Responsabilidades | A partir de |
| --- | --- | --- | --- |
| Engenheiro de plataforma | 1 | Infraestrutura, Keycloak, motor de configuração, CI/CD, pipeline de agentes | Semana 1 |
| Engenheiro de domínio | 1 | Módulo de ouro (Clients e Matters), Spec Factory, Parity Run, ferramenta de migração | Até a semana 3 |
| 3º engenheiro | 1 | Faturamento e fiscal, quando as Specs começam a fluir | A confirmar |
| Especialista de Domínio | 1, dedicação integral | Decide Suspects, mantém a Regulation Reference, aprova Specs e notas de versão, valida no preview | Semana 1 |
| Designer (emprestado) | 1, ~2 semanas | Estende o juriTIs DS Core: cor de marca, info, modo escuro, paleta de gráficos, combobox, paleta de comandos, drawer, estados vazios, modernização | Semanas 1–2 |
| Equipe de Cutover | 4–6 do time do legado que conhecem os dados dos clientes | Readiness Scans, saneamento, ensaios, sandbox, Hypercare | Mês 3 |
| Squads de módulo | 1 engenheiro + agentes cada | Módulos pós-MVP (SPED/REINF, Controladoria, orçamento, CRM, arquivo, GED, Protheus) seguindo o módulo de ouro | Meses 4–12 |
| Manutenção do legado | Restante do time | Mudanças legais/fiscais, bugs críticos, segurança; diminui a cada onda concluída | Hoje |
| Patrocinador TOTVS | 1 | Escopo, relatório semanal, incentivos da Onda 2, acordo de IP | Semana 1 |

Não há QA nem designer dedicados: agentes escrevem e executam os testes, e o design system define a interface. O que a IA não substitui é saber a resposta certa para faturamento, impostos e prazos. Isso fica com o Especialista de Domínio e com o aceite dos usuários de cada cliente antes do Cutover. Enquanto há um só engenheiro (semanas 1–2), ele faz a trilha de plataforma (bootstrap, motor de configuração, Keycloak, tenancy) e o Especialista de Domínio já roda a Spec Factory sobre o código do LegalDesk 12, que é da Legal Desk e não depende do acordo com a TOTVS. O MVP de 2 meses se mantém se o 2º engenheiro entrar até a semana 3; cada semana de atraso move o MVP em cerca de uma semana, e o relatório semanal mostra isso. No mês 6 decide-se o tamanho do time do ano 2 pela vazão medida.

## Ferramentas e custos

A stack de software é gratuita e open source, mais o Telerik Reporting que a Legal Desk já licencia. O custo recorrente se concentra em nuvem, ferramentas de colaboração e assinaturas do Claude, e substitui as licenças de Oracle, Kendo, Hangfire Pro e Crystal. Todas as contas e licenças são da Legal Desk (ADR-0021).

| Item | Opção | Custo |
| --- | --- | --- |
| Linguagens e frameworks | .NET 10, React, PostgreSQL, Keycloak, OpenTofu, Argo CD, Grafana, Metabase OSS | Gratuito |
| Ferramentas do desenvolvedor | Claude Code no terminal (principal); VS Code + extensão C# open source (opcional); Docker Desktop (gratuito abaixo de 250 pessoas e US$ 10 milhões de receita). Sem Visual Studio nem C# Dev Kit | Gratuito |
| Relatórios | Telerik Reporting, licença existente. Se a versão atual não suportar .NET 10 em Linux, a atualização custa cerca de US$ 499–1.199 por desenvolvedor por ano, conforme o nível de suporte (~US$ 1,5–3,6 mil/ano para 3 engenheiros), sem royalties de execução. Confirmar com a Telerik | Licença existente |
| Repositório e CI | GitHub pago (Team) com minutos de Actions | Por usuário + uso |
| Gestão | Linear plano pago (o gratuito limita issues ativas) | Por usuário |
| Desenvolvimento com IA | Assinatura Claude Code de nível mais alto para os engenheiros e o especialista | Por usuário; o item pago que mais retorna |
| IA no produto | API do Claude: Help Assistant nível 1 incluído na assinatura; demais recursos vendidos como add-on | Por uso, repassado |
| Nuvem SaaS | AWS `sa-east-1`: 1 cluster EKS pequeno, RDS PostgreSQL primário + réplica, S3, Secrets Manager | Por uso; cresce com Tenants |
| Ambiente de referência | Oracle com licença de dev/teste a acertar no acordo com a TOTVS; desligado após o último Cutover | A definir no acordo |

Alternativa avaliada para relatórios: QuestPDF exigiria a licença Professional (US$ 1.999) e só gera PDFs escritos por desenvolvedores, sem migrar os `.trdp` nem oferecer designer ([preços QuestPDF](https://questpdf.com/pricing.html), [preços Telerik Reporting](https://www.telerik.com/purchase/individual/reporting)). O indicador a acompanhar é o **custo de infraestrutura por Tenant**, que precisa cair à medida que o SaaS cresce.

## Riscos e mitigações

Os dois maiores riscos são o acordo com a TOTVS sobre o código do SISJURI v11 e o MVP de 2 meses agora com o motor de configuração na fundação.

| Risco | Impacto | Mitigação |
| --- | --- | --- |
| Acordo com a TOTVS atrasa ou não cobre análise do código, ambiente de referência e migração | Spec Factory do faturamento e Cutovers param | Bloqueador da semana 1, tratado pelo patrocinador TOTVS; enquanto isso, a Spec Factory começa pelo LegalDesk 12 (código da Legal Desk) |
| Escopo do MVP cresce para paridade | MVP atrasa; pilotos deslizam | Escopo travado na tabela de MVP; tudo além vai para o backlog pós-MVP; revisão semanal |
| Motor de configuração fica complexo demais ou atrasa | Todas as telas dependem dele | Escopo mínimo na fundação (Custom Fields, Layouts, Dossier Types), spike da linguagem de expressões na semana 2, módulo de ouro como primeiro usuário |
| Configurações de clientes grandes não traduzem | Cutover vira reimplantação | Configuration Translator + Readiness Scan com decisão explícita para cada item não traduzível |
| Especialista de Domínio vira gargalo | Specs param | Só decide Suspects e aprova; agentes fazem o resto; horas por Capability medidas semanalmente |
| Bugs do legado copiados ou regras erradas (faturamento, prazos, correção monetária) | Valores, impostos ou prazos errados em produção | Caça a Suspects, Regulation Reference prevalece, testes de invariantes, Parity Run com zero diferenças não explicadas |
| Código de agentes inconsistente ou frágil | Dívida técnica rápida | Módulo de ouro, `CLAUDE.md`, templates, revisão por segundo agente + engenheiro, CI obrigatória |
| Janela de Cutover estoura em clientes grandes | Escritório parado na segunda | Pre-load do histórico, Delta por hash, ≥ 3 ensaios com < 50% da janela, go/no-go no domingo |
| Clientes dependem de comportamentos antigos | Resistência e churn | Lista de Intentional Divergences antes do Cutover, sandbox com dados próprios, revenda pela TOTVS mantém o contrato atual |
| Vazamento de dados de escritórios | Fim do programa | Somente dados anonimizados fora do ambiente fechado, schema por Tenant, criptografia, auditoria, cadeia de DPAs |
| Mudanças fiscais (IBS/CBS, NFS-e Nacional) durante o programa | Retrabalho em dois sistemas | IBS/CBS desenhado desde o início; legado congelado exceto mudanças legais |

## Primeiras 2 semanas

Ao fim da semana 2, o módulo de ouro (Clients e Matters) roda de ponta a ponta sobre o motor de configuração no ambiente de preview, e os agentes começam a escalar a partir dele.

**Semana 1 — decisões e fundação**

- [ ] **Bloqueador:** assinar com a TOTVS o acordo para analisar o código do SISJURI v11, executá-lo no ambiente de referência e cooperar na migração (revenda e cadeia de DPAs no mesmo acordo)
- [ ] Nomear o patrocinador TOTVS; o engenheiro de plataforma e o Especialista de Domínio começam; confirmar a entrada do engenheiro de domínio até a semana 3; liberar o designer por 2 semanas
- [ ] Anunciar o congelamento de funcionalidades do legado
- [ ] Contratar GitHub (Team), Linear e assinaturas Claude Code; confirmar a versão do Telerik Reporting; criar a organização AWS da Legal Desk
- [ ] Criar o repositório `legaldesk` no GitHub pessoal do responsável pelo programa (migra para o GitHub Enterprise da Legal Desk quando contratado) a partir de `C:\ProjetosSisjuriNext` (glossário, 22 ADRs, `CLAUDE.md`, guia de onboarding e skill `/bootstrap` prontos); o engenheiro segue `docs/ONBOARDING.md` e roda `/bootstrap` no Claude Code
- [ ] Dev Container + Docker Compose, `CLAUDE.md`, esqueleto do monólito modular, pipeline de CI
- [ ] Designer: corrigir a cor de marca e exportar os tokens do juriTIs DS Core para o tema shadcn
- [ ] Escolher os 2 Pilot Customers no TOTVS Cloud e iniciar o aditivo/DPA para uso de dados anonimizados

**Semana 2 — motor de configuração, módulo de ouro e Spec Factory**

- [ ] Spike da linguagem de expressões (CEL ou JsonLogic) e primeira versão do motor de configuração (Custom Fields, Layouts)
- [ ] Construir Clients e Matters à mão com Claude sobre o motor: domínio, API, telas, testes, Feature Guide, tour
- [ ] Keycloak, schema por Tenant, Tenant Admin mínimo, auditoria
- [ ] OpenTofu do cluster de desenvolvimento na AWS + Argo CD + preview por PR
- [ ] Após o acordo: ambiente de referência Oracle e pipeline de anonimização com a primeira cópia de piloto; dump completo de schema
- [ ] Especialista de Domínio: primeiras Specs a partir do LegalDesk 12 (Clients, Matters, Dossier Types); após o acordo, Rule Catalogue do faturamento e a primeira Spec (conversão de moeda)
- [ ] Linear com marcos (MVP, Pilotos, Ondas) e o primeiro relatório semanal automático
- [ ] Designer: componentes faltantes (combobox, paleta de comandos, drawer, estados vazios) e passe de modernização

## Glossário e referências

Os termos canônicos do programa estão definidos, com os termos a evitar, em `GLOSSARY.md`.

| Termo | Significado |
| --- | --- |
| LegalDesk / LegalDesk 2027 | A nova plataforma (front-office + back-office); 2027 é o nome da primeira geração |
| LegalDesk 12, SISJURI v11 | O front-office atual (linha 12.1.x) e o back-office atual da TOTVS; juntos, a Legacy Solution |
| Legal Desk (Development Partner) | A empresa que constrói e possui a nova plataforma |
| Tenant | Escritório que assina a plataforma; unidade de isolamento de dados |
| Client (Cliente) | Pessoa ou empresa que o Tenant representa e fatura |
| User | Pessoa que entra na plataforma em nome de um Tenant |
| Matter (Caso) | Unidade de trabalho e faturamento para um Client; agrupa Dossiers (substitui "Pasta") |
| Dossier (Assunto), Dossier Type | Registro jurídico (processo, contrato, ato societário, parecer, solicitação) / sua definição configurável |
| Lawsuit (Processo), Instance (Desdobramento) | Dossier judicial ou administrativo / recurso, incidente ou instância superior |
| Claim (Pedido), Provision (Provisão) | Valor pedido com prognóstico e correção / valor a provisionar pelo Client (CPC 25) |
| Publication, Deadline, Court Holiday Calendar | Publicação / prazo dela derivado / dias não úteis que contam para o prazo |
| Custom Field, Custom Record, Layout, Automation | Campo extra / lista filha definida pelo Tenant / arranjo configurado da tela / regra evento → condição → ações |
| Pre-bill → Draft Invoice → Invoice → Service Tax Invoice | Pré-fatura → Minuta (etapa própria; um lote pode gerar pré-faturas já marcadas para minuta ou fatura, ADR-0047) → Fatura → NFS-e |
| Functional / Billing Currency, Exchange Rate | Moeda dos livros (BRL) / moeda de cobrança do Client / câmbio registrado (PTAX por padrão) |
| Cutover, Wave, Pre-load, Delta, Hypercare, Readiness Scan | Migração única de um Tenant, grupo de Cutovers, carga antecipada do histórico fechado, carga do fim de semana, suporte pós-migração, análise automática do banco legado |
| Spec, Capability, Acceptance Example, Rule Catalogue, Suspect, Intentional Divergence, Regulation Reference, Parity Run | Peças da Spec Factory |
| Feature Guide, Guided Tour, Help Assistant, Setup Checklist | Fonte única da ajuda por Feature / tour da primeira visita / assistente de IA / passos de implantação do Tenant |
| Tenant Admin, Console de Operações, Release Ring | Administração do escritório / console da equipe Legal Desk / grupo de Tenants por estágio de liberação |

**Registros de decisão (ADRs)** em `docs/adr/`:
- 0001 Cutover por Tenant
- 0002 schema por Tenant
- 0003 sem regra no banco
- 0004 um artefato SaaS/on-premises
- 0005 C#/.NET 10 + Telerik Reporting
- 0006 React + shadcn + juriTIs DS
- 0007 monólito modular
- 0008 três idiomas, fiscal só Brasil
- 0009 configuração, não código de cliente
- 0010 Keycloak
- 0011 dados no Brasil
- 0012 AWS
- 0013 Feature Guides na CI
- 0014 Specs do legado + Parity Run
- 0015 ambiente de referência anonimizado
- 0016 novo modelo de dados
- 0017 Pre-load + Delta
- 0018 tudo como código
- 0019 motor de configuração
- 0020 motor único de Automation
- 0021 Legal Desk possui, TOTVS revende
- 0022 servidor MCP no MVP

**Fontes internas:** levantamentos de `C:\ProjetosTotvsDGF` e `C:\ProjetosLegaldesk` (27/11/2026), incluindo o estudo do módulo Jurídico, e o Design System juriTIs DS Core no Figma.
