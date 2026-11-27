# SISJURI One — Plano da Plataforma

Versão de 27/11/2026. Versão de referência (com diagramas): documento compartilhado "SISJURI One — Plano da Plataforma". Versão em inglês: `docs/PLAN.en.md`.

## Resumo executivo

O **SISJURI One** substitui o SISJURI v11 (back-office em Delphi 7 + PL/SQL) e o LegalDesk (front-office em .NET Framework 4.8) por uma única plataforma em C#/.NET 10, React e PostgreSQL, vendida como SaaS na AWS ou instalada pelo cliente. O programa dura 2 anos e é construído por um núcleo de 3 engenheiros e 1 Especialista de Domínio, com agentes de IA (Claude Code) escrevendo a maior parte do código, dos testes e da documentação.

| Marco | Prazo | Resultado |
| --- | --- | --- |
| MVP | Mês 2 | Todos os módulos em seu fluxo essencial, prontos para vender a um escritório novo (sem migração) |
| Pilotos | Mês 3 | 2 clientes atuais migrados do TOTVS Cloud para o SaaS na AWS |
| Ondas 1–4 | Meses 4–22 | Todos os clientes migrados: TOTVS Cloud, on-premises → SaaS, AWS/OCI dedicados, on-premises que permanecem |
| Desligamento | Mês 24 | Legado (SISJURI v11 + LegalDesk) aposentado |

Decisões que mais pesam no resultado:

- **Migração por Cutover único por Tenant**, sem convivência entre legado e nova plataforma. O histórico fechado é pré-carregado semanas antes, e a janela de fim de semana fica só para o Delta (≤ 4 h).
- **Nenhuma regra de negócio no banco** e **nenhum código específico de cliente**: só configuração.
- **Spec Factory**: agentes inferem as especificações do código legado e caçam bugs com dados reais. O Especialista de Domínio só decide Manter / Corrigir / Descartar. Toda entrega de faturamento passa por um **Parity Run** com zero diferenças não explicadas.
- **Tudo como código**, do ambiente de desenvolvimento à produção.
- **Plataforma assistiva**: documentação, tours e assistente gerados da mesma fonte e validados pela CI.
- **Custo baixo**: stack 100% gratuita e open source. Os itens pagos são AWS, GitHub, Linear, assinaturas do Claude e o uso de IA no produto (vendido como add-on).

## Visão, objetivos e escopo

O objetivo é ter um único produto moderno, leve e barato de operar, que leve o maior número possível de escritórios ao SaaS e permita reduzir o time ao longo do tempo.

**Situação atual (levantamento dos repositórios)**

| Sistema | Tecnologia | Tamanho próprio | Pontos críticos |
| --- | --- | --- | --- |
| SISJURI v11 (`C:\ProjetosTotvsDGF`) | Delphi 7 VCL desktop, dbExpress direto no Oracle, 96 relatórios Crystal 11 | ~430 mil linhas Pascal + ~260 mil DFM | ~40% do faturamento em PL/SQL (`SSJR.FAT_FATURAMENTO` ~8,6 mil linhas); sem CI; sem DDL base completa; forks por cliente |
| LegalDesk (`C:\ProjetosLegaldesk`) | .NET Framework 4.8, MVC 5, Web API 2/OData, EF6; front Durandal/Knockout + Vue 3 com Kendo | ~935 mil linhas C#, ~405 mil JS próprio | Sincronismo bidirecional por 293 triggers no mesmo Oracle; licenças pagas (Telerik/Kendo, Hangfire Pro); IIS/Windows |

Ativos que serão reaproveitados como especificação: as 298 regras de `.ia\rules.md`, 4.586 testes xUnit, ~3.160 testes Playwright e o Design System **juriTIs DS Core** no Figma.

**Objetivos**

1. Uma plataforma única (back-office + front-office) em PostgreSQL, sem dependência de Oracle.
2. Migrar 100% dos clientes atuais, de forma previsível e com janela curta.
3. Rodar em SaaS multi-Tenant (AWS) e instalada em qualquer nuvem ou on-premises, com o mesmo artefato.
4. Experiência moderna (referência Conta Azul) mantendo a identidade juriTIs/TOTVS.
5. Multi-idioma (pt-BR, en, es) e multimoeda; fiscal e bancário somente Brasil.
6. Confiável, escalável, leve e performática, com custo mínimo de licenças.

**Princípios**

- Reconstruir apenas o que os clientes usam de fato (medido por uso), não 20 anos de funcionalidades.
- O legado é especificação, não código a traduzir; para regras fiscais, a lei é a especificação.
- Humanos decidem; agentes executam. Tudo que pode ser verificado automaticamente é verificado pela CI.
- Congelamento de funcionalidades no legado a partir de agora: só mudanças legais/fiscais (IBS/CBS, NFS-e Nacional, REINF), bugs críticos e segurança.

## Arquitetura e stack

O SISJURI One é um **monólito modular** em C#/.NET 10 sobre PostgreSQL, com front-end React, empacotado como containers Linux idênticos para SaaS e on-premises. Cada decisão está registrada como ADR em `docs/adr/`.

Quatro canais (navegador/PWA, add-in do Outlook, integrações via REST + webhooks, Console TOTVS) chegam a um único backend. Seus seis módulos (Jurídico, Tempo e despesas, Faturamento e fiscal, Financeiro, Exportação contábil, Plataforma e IA) só conversam por interfaces internas e eventos. O backend se apoia em PostgreSQL (schema por Tenant), armazenamento S3, Keycloak e serviços externos (NFS-e, bancos, PTAX).

| Camada | Escolha | Custo | ADR |
| --- | --- | --- | --- |
| Backend | C# / .NET 10 LTS, ASP.NET Core, EF Core + Npgsql | Gratuito (MIT) | 0005 |
| Estrutura | Monólito modular (Jurídico, Tempo e Despesas, Faturamento, Contas a Receber/Pagar, Exportação Contábil…) + processo worker | — | 0007 |
| Banco | PostgreSQL; um schema por Tenant; banco dedicado para grandes Tenants | Gratuito | 0002 |
| Regras | Somente no código; nada de triggers/procedures de negócio | — | 0003 |
| Modelo de dados | Novo modelo de domínio; toda linha migrada guarda `legacy_source` + `legacy_id` | — | 0016 |
| Front-end | React + TypeScript + Vite + shadcn/ui, tema gerado do juriTIs DS Core | Gratuito | 0006 |
| Identidade | Keycloak (MFA, SSO Entra ID/Google/SAML) | Gratuito | 0010 |
| Empacotamento | Um artefato: Kubernetes (SaaS) e Docker Compose/k3s (on-premises), PostgreSQL embarcado no pacote on-premises | Gratuito | 0004 |
| Customização | Tenant Settings, Custom Fields, regras configuráveis, API + webhooks; zero código por cliente | — | 0009 |
| Idiomas e fiscal | pt-BR, en, es; multimoeda; fiscal/bancário só Brasil | — | 0008 |
| SaaS | AWS `sa-east-1` (EKS, RDS PostgreSQL, S3); dados no Brasil | Pago (uso) | 0011, 0012 |
| Infraestrutura | Tudo como código: OpenTofu, Helm, Argo CD (GitOps) | Gratuito | 0018 |
| Jobs e relatórios | Jobs gratuitos (Quartz.NET ou fila em PostgreSQL) no lugar do Hangfire Pro; QuestPDF + exportação Excel no lugar de Crystal/Telerik; Metabase OSS depois | Gratuito* | 0005 |

\*QuestPDF é gratuito abaixo de um limite de faturamento; a licença precisa ser verificada pelo jurídico.

Integrações do MVP: NFS-e Padrão Nacional (+ São Paulo se necessário), IBS/CBS desde o início, boleto/CNAB e PIX, PTAX do Banco Central. Depois do MVP: SPED/EFD/REINF/DIRF, Protheus, GED (iManage, LegalDocs, OneDrive), TAE, add-in do Outlook.

## Escopo do MVP (mês 2) e dos pilotos (mês 3)

No mês 2, um escritório novo consegue operar todo o ciclo de receita e o núcleo jurídico sozinho, guiado pelo Setup Checklist. No mês 3, 2 clientes atuais do TOTVS Cloud operam no SaaS após Cutover.

| Área | MVP — mês 2 | Pilotos — mês 3 | Depois |
| --- | --- | --- | --- |
| Cadastros | Clients, Matters, profissionais, escritórios/empresas, moedas, tabelas de honorários | Ajustes do uso real dos pilotos | — |
| Jurídico | Lawsuits, Deadlines, agenda, andamentos, importação de Publications (1–2 fornecedores) + triagem manual | Triagem de Publications com IA | Mais fornecedores |
| Tempo e despesas | Timesheet, despesas, adiantamentos | Add-in do Outlook (antes da maioria dos Cutovers) | — |
| Faturamento | Pre-invoice → Invoice → NFS-e Nacional (+ SP) → boleto/PIX → baixa; multipagador, write-off, multimoeda, IBS/CBS | Parity Run aprovado nos dados dos pilotos | Outros municípios sob demanda |
| Financeiro | Contas a receber e a pagar básicas, caixa, conciliação bancária | DDA, CNAB dos bancos dos pilotos | — |
| Contábil | Exportação de lançamentos para a contabilidade do escritório | — | SPED/EFD/REINF/DIRF, Controladoria, Gerencial |
| Outros módulos | — | Conforme uso dos pilotos | Controle orçamentário, CRM, arquivo físico, GED, Protheus |
| Plataforma | Tenant Admin, Console de Operações básico, Keycloak, auditoria, LGPD, pt-BR/en/es | Console completo, Cutover Playbook, Release Rings | Assistente com dados (opt-in) |
| Assistência | Feature Guides, Guided Tours, Setup Checklist, Help Assistant (só documentação), "Novidades" | Primeira funcionalidade de IA no produto | Assistente com dados do Tenant |
| Relatórios | Relatórios padrão (PDF) + Excel em toda grade + documentos ao Client | Relatórios que os pilotos usam | Metabase OSS embarcado |

O que define "pronto" no MVP: um escritório fictício de teste completa o Setup Checklist e emite sua primeira Invoice com NFS-e válida em homologação, sem ajuda humana.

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

Cada Tenant migra em um único Cutover de fim de semana. A janela fica reduzida ao Delta porque todo o histórico fechado já foi pré-carregado e conciliado semanas antes (ADR-0001, ADR-0017).

**Modelo de dados.** O novo banco não copia o legado (ADR-0016). Os três schemas atuais (`RCR`, `SSJR`, `LDESK`) têm tabelas duplicadas mantidas por 293 triggers. No novo banco:
- Há uma tabela por conceito, com tipos corretos: dinheiro em `numeric` + moeda, datas reais, chaves estrangeiras.
- O desempenho é planejado: índices pelo uso real, particionamento por período, modelos de leitura para relatórios.
- Cada entidade tem uma Mapping Spec Legado → Novo, gerada por agentes a partir de um dump de schema real.
- Bugs de dados viram Intentional Divergence ou regra de saneamento na origem.

**Cutover Playbook**

| Quando | Etapa | Critério de saída |
| --- | --- | --- |
| Semana −8 | Readiness Scan automático: módulos e preferências em uso, customizações (→ configuração ou descarte), volume, problemas de dados, Intentional Divergences, bloqueios | Nota de prontidão "go"; nenhum bloqueio |
| Semanas −8 a −4 | Saneamento dos dados no próprio legado, com o cliente | Problemas críticos zerados |
| Semanas −6 a −2 | Pre-load do histórico fechado (anterior ao último período contábil fechado), conciliado | Zero diferenças |
| Semanas −6 a −1 | ≥ 3 ensaios completos cronometrados em cópias novas | Último ensaio: zero diferenças e < 50% da janela |
| Semanas −2 a 0 | Sandbox com os dados do próprio cliente: treinamento + aceite dos usuários | Aceite formal do cliente |
| Sexta 19h | Legado em somente leitura; migração do Delta (hash por linha) | Delta ≤ 4 h |
| Sábado | Conciliação automática: contagens, saldo por Client, aging de recebíveis, Pre-invoices abertas, totais contábeis | Assinada pelo financeiro do cliente |
| Domingo 18h | Go / no-go. No-go = legado reaberto na segunda, intacto | Decisão registrada |
| Semanas +1 e +2 | Hypercare: canal dedicado, saúde do Tenant no Console | Tickets sob controle |
| Dia +30 | Legado (somente leitura) arquivado | — |

**Cuidados que evitam rejeições no primeiro dia:**
- As numerações continuam exatamente de onde o legado parou: NFS-e/RPS, nosso-número do boleto e número da Invoice.
- Certificados digitais e convênios bancários são validados nos ensaios.
- Cada Tenant recebe antes a lista de Intentional Divergences que o afetam.

Depois do go-live não há rollback para o legado, apenas correção para frente. Para Tenants que permanecem on-premises, a mesma ferramenta roda como container na rede do cliente e os dados não saem dela.

## Desenvolvimento agêntico com IA

Agentes escrevem o código, os testes, a documentação e as especificações. Os 3 engenheiros cuidam da arquitetura, das revisões e do pipeline. O Especialista de Domínio decide apenas o que só um humano pode decidir.

**Spec Factory (por Capability, começando pelo faturamento — ADR-0014)**

1. **Catálogo (agentes):** o Rule Catalogue é montado a partir de:
    - PL/SQL: `SSJR.FAT_FATURAMENTO`, `FAT_FN_INDICE_*`, `FNMULTIPAYER` e 66 triggers
    - Delphi: `uFaturamento.pas` e o SQL dos data modules
    - regras do LegalDesk: o projeto `Rule` e `.ia\rules.md`
    - fórmulas dos relatórios Crystal
    - as 194 chaves de preferência
2. **Comportamento real (automático):** cada Invoice histórica vira Acceptance Example, junto com os lançamentos, tabelas e câmbios que a geraram. Quando isso não bastar, o PL/SQL legado é executado no ambiente de referência com dados anonimizados (ADR-0015). Invoices corrigidas manualmente são marcadas como não confiáveis.
3. **Duas redações independentes (agentes):** dois agentes escrevem a Spec sem ver um ao outro, e um terceiro compara. Formato: regras em linguagem simples + tabelas de decisão + exemplos + rastreabilidade.
4. **Caça a bugs (agentes):** cada possível bug vira um Suspect com evidências, e o agente propõe Manter / Corrigir / Descartar. Sinais:
    - divergência PL/SQL × Delphi ou v11 × LegalDesk
    - desacordo entre as duas redações
    - conflito com a Regulation Reference (ISS, IRRF, PIS/COFINS/CSLL, LC 116, LC 214/2025)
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

Módulos menos sensíveis (Jurídico, Tempo e Despesas) usam o fluxo simplificado: Spec inferida do legado, revisada pelo especialista, sem as etapas 3 e 7.

**Fluxo diário de entrega**

1. A Spec aprovada vira issues no Linear.
2. Agentes Claude Code implementam em paralelo, uma funcionalidade por agente, em git worktrees separadas. Cada um escreve testes unitários, de integração e Playwright, atualiza o Feature Guide e abre o PR.
3. A CI roda tudo e sobe um ambiente de preview por PR; um segundo agente revisa o PR.
4. Um engenheiro aprova e faz o merge; o especialista valida o comportamento no preview quando necessário.
5. Convenções no repositório (`CLAUDE.md`, templates de módulo, skills, hooks) e um **módulo de ouro** mantêm a consistência. O módulo de ouro é Clients e Matters, construído à mão nas semanas 1–2.

**Dados:** nenhum agente nem notebook de desenvolvedor toca dados reais. As cópias passam por anonimização dentro de um ambiente de referência Oracle fechado:
- Nomes, CPF/CNPJ, endereços, e-mails e números de Lawsuit são trocados por falsos consistentes.
- Valores, datas, câmbios e relações são preservados.
- Os pilotos autorizam esse uso em contrato ou DPA.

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
| Escalonamento | Quando não resolve, abre ticket no SysAid com a conversa, a tela e o erro; o suporte revisa semanalmente as perguntas sem resposta e melhora os guias | MVP |
| Help Assistant nível 2 | Responde com dados do Tenant (ex.: "quais Pre-invoices esperam minha aprovação?"), com as permissões do User; opt-in com consentimento LGPD; parte do add-on de IA | Após pilotos |
| IA no produto | Triagem de Publications, redação de lançamentos de tempo, revisão de Pre-invoice, busca em linguagem natural. Desligada por padrão, medida e vendida como add-on | A partir dos pilotos |

**Notas de versão automáticas.**
1. Cada PR referencia sua issue do Linear e um rótulo (`feature`, `fix`, `breaking`, `internal`).
2. Ao marcar uma release, uma GitHub Action reúne os PRs e o Claude redige notas para três públicos: Users (em 3 idiomas), Tenant Admins e técnico/integradores.
3. O rascunho chega como PR e o especialista aprova em minutos. O merge publica em "Novidades", no site de documentação e no pacote on-premises.

As notas acompanham os feature flags: o Tenant vê a novidade quando ela é ligada para ele, não quando o código é publicado.

## Operação do SaaS

O SaaS é operado por dois consoles construídos no próprio repositório, sobre uma infraestrutura em que nada é alterado manualmente em produção.

**Consoles**

- **Tenant Admin**, no app, para o administrador do escritório. Entra no MVP. Cobre:
    - Users, perfis e SSO
    - Tenant Settings e Custom Fields
    - log de auditoria e consentimentos de IA
    - uso e plano
- **Console de Operações**, só para a equipe TOTVS. Usa um realm Keycloak separado com MFA, e toda ação é auditada. Versão básica no MVP; completa nos pilotos. Cobre:
    - ciclo de vida do Tenant: criar, suspender, restaurar, exportar, exclusão LGPD
    - planos e direitos: módulos, add-on de IA, limite de Users
    - feature flags e Release Rings (interno → pilotos → early adopters → todos)
    - saúde por Tenant e acompanhamento de Cutovers
    - acesso de suporte com prazo e consentimento
    - medição de uso exportada ao faturamento da TOTVS
    - visão das instalações on-premises: versão, licença, heartbeat

**Tudo como código (ADR-0018)**

| Camada | Ferramenta gratuita |
| --- | --- |
| Ambiente de desenvolvimento | Dev Container + Docker Compose (PostgreSQL, Keycloak, worker) — um comando, para pessoas e agentes |
| Configuração dos agentes | `CLAUDE.md`, `.claude/` (settings, skills, hooks, subagentes, MCP) |
| CI/CD | GitHub Actions |
| Nuvem | OpenTofu (rede, EKS, RDS, S3, KMS, IAM, backups), estado criptografado no cliente |
| Deploy | Helm + Argo CD (GitOps); pacote on-premises gerado dos mesmos charts |
| Banco | Migrações versionadas aplicadas a todos os schemas de Tenant |
| Identidade e monitoramento | Provider Keycloak do OpenTofu; dashboards e alertas Grafana versionados |
| Segurança | Kyverno, Checkov, Renovate, cosign, SBOM (Syft) |
| Segredos | Nunca no Git: AWS Secrets Manager + External Secrets (SaaS), SOPS (on-premises) |
| Preview | Namespace temporário por PR com dados anonimizados |

Exceção: dados e configuração de cada Tenant são operações de runtime pelo Console (auditadas), não IaC. As definições de feature flags continuam no código.

**Confiabilidade, segurança e LGPD**

- Dados do SaaS no Brasil (`sa-east-1`); backup diário + recuperação pontual (PITR), teste de restore mensal.
- Disponibilidade: 99,5% no ano 1, 99,9% no ano 2. Desempenho: telas p95 < 300 ms; Pre-invoice de 1.000 linhas < 5 s.
- Dimensionamento: ~50 Tenants e 2.000 Users simultâneos no ano 1, ~300 Tenants no ano 2, com testes de carga antes dos pilotos.
- Trilha de auditoria append-only por Tenant, criptografia em repouso e em trânsito, criptografia por campo para dados sensíveis, fluxo LGPD (consentimento, acesso, exclusão, retenção).
- On-premises: release mensal estável, ferramenta de atualização com rollback automático, suporte às 2 últimas versões; contrato on-premises mais caro para incentivar o SaaS.
- Observabilidade: OpenTelemetry → Grafana, Prometheus, Loki.

**Portão de avaliação de IA.** O portão existe antes da primeira funcionalidade de IA.
- **Conjunto de avaliação:** cada funcionalidade de IA tem um conjunto versionado de casos reais anonimizados com resultado esperado. Todo 👎 de produção vira caso novo.
- **Notas:** determinísticas quando possível, e Claude como avaliador com checklist para texto livre.
- **Portão:** toda mudança de prompt ou de modelo é um PR que roda as avaliações e mostra qualidade, custo e latência contra o atual. O PR não entra se a qualidade cair abaixo do limite. As avaliações rodam também todas as noites.
- **Liberação:** um modelo novo passa pelos Release Rings.
- **Configuração:** o modelo é configurado por funcionalidade, atrás de uma interface única.

## Métricas, KPIs e acompanhamento semanal

Os indicadores entram em camadas, cada uma respondendo à pergunta daquela fase, e o progresso é medido pelo que está comprovado, não por tickets fechados.

| A partir de | Indicadores | Pergunta que responde |
| --- | --- | --- |
| Dia 1 (engenharia) | DORA (frequência de deploy, lead time, taxa de falha, tempo de restauração), duração da CI, PRs por semana, % de PRs de agentes com retrabalho humano, defeitos em produção, % de Acceptance Examples do legado passando, custo de IA por PR | O modelo de 3 engenheiros + agentes funciona? |
| MVP, mês 2 (operação e produto) | SLOs (disponibilidade, latência p95, erros, fila de jobs), % do Setup Checklist concluído, tempo até a primeira Invoice, adoção por Feature, conclusão de tours, taxa de resolução do Help Assistant, perguntas sem resposta, 👍/👎 | Um escritório novo começa sozinho? Onde trava? |
| Pilotos, mês 3 (Cutover) | Diferenças de conciliação (= 0), ensaios realizados, duração do Cutover, rollbacks, tickets por Tenant nos primeiros 30 dias, taxa de rejeição de NFS-e | A próxima onda pode começar? |
| Ondas, mês 4+ (negócio) | % de clientes migrados por onda, mix SaaS × on-premises, MRR/ARR do SaaS, churn na migração, custo de infraestrutura por Tenant, margem bruta, custo de manutenção do legado, CSAT/NPS, tickets por Tenant, tamanho do time × vazão | Estamos atingindo SaaS, custo menor e time reduzido? |

Ferramentas: OpenTelemetry → Grafana (operação); eventos de produto sem dados pessoais em um schema analítico no PostgreSQL + Metabase OSS (produto e negócio); APIs do GitHub e do Linear (engenharia).

**Relatório semanal automático para a diretoria**

- **Três pipelines de progresso:** Capabilities (catalogada → Spec aprovada → construída → Parity Run aprovado → liberada); Features (construída → Feature Guide → no escopo); Tenants (Readiness Scan → saneado → Pre-load → ensaios n/3 → sandbox → em produção).
- **Fonte:** marcos (MVP, Pilotos, cada onda) como Projects no Linear com datas-alvo; GitHub, CI, resultados de Parity Run e KPIs alimentam automaticamente.
- **Toda sexta-feira** uma GitHub Action agendada coleta os dados e o Claude redige uma página de status em pt-BR. Ela traz:
    - farol geral
    - avanço por marco contra o plano, com burn-up
    - principais riscos
    - decisões pedidas à diretoria
    - KPIs
- **Publicação:** um dashboard vivo, com histórico semanal para mostrar tendência, de onde a apresentação é feita, e um Project update no Linear para o time. O responsável revisa o rascunho em ~10 minutos antes da reunião. Se a diretoria preferir slides, o mesmo dado gera um deck semanal.

## Equipe e papéis

Nos 3 primeiros meses, o SISJURI One é construído por 4 pessoas e agentes; os demais ~37 mantêm o legado e entram na nova plataforma por etapas.

| Papel | Pessoas | Responsabilidades | A partir de |
| --- | --- | --- | --- |
| Engenheiros do núcleo | 3 (os mais fortes) | Arquitetura, módulo de ouro, pipeline de agentes, revisão e merge de PRs, Parity Run, IaC | Mês 0 |
| Especialista de Domínio | 1, dedicação integral (o melhor especialista em faturamento e fiscal) | Decide Suspects, mantém a Regulation Reference, aprova Specs e notas de versão, valida no preview | Mês 0 |
| Designer (emprestado) | 1, ~2 semanas | Estende o juriTIs DS Core: cor de marca, info, modo escuro, paleta de gráficos, combobox, paleta de comandos, drawer, estados vazios, modernização | Semanas 1–2 |
| Equipe de Cutover | 4–6 do time do legado que conhecem os dados dos clientes | Readiness Scans, saneamento, ensaios, sandbox, Hypercare | Mês 3 |
| Squads de módulo | 1 engenheiro + agentes cada | Módulos pós-MVP (SPED/REINF, Controladoria, orçamento, CRM, arquivo, GED, Protheus) seguindo o módulo de ouro | Meses 4–12 |
| Manutenção do legado | Restante do time | Mudanças legais/fiscais, bugs críticos, segurança; diminui a cada onda concluída | Hoje |

Não há QA nem designer dedicados: agentes escrevem e executam os testes, e o design system define a interface. O que a IA não substitui é saber a resposta certa para faturamento, impostos e prazos. Isso fica com o Especialista de Domínio e com o aceite dos usuários de cada cliente antes do Cutover. No mês 6 decide-se o tamanho do time do ano 2 pela vazão medida.

## Ferramentas e custos

Toda a stack de software é gratuita e open source; o custo recorrente se concentra em nuvem, ferramentas de colaboração e assinaturas do Claude, e substitui licenças Oracle, Telerik/Kendo, Hangfire Pro e Crystal.

| Item | Opção | Tipo de custo |
| --- | --- | --- |
| Linguagens e frameworks | .NET 10, React, PostgreSQL, Keycloak, OpenTofu, Argo CD, Grafana, Metabase OSS | Gratuito |
| Editor | VS Code + extensão C# open source + Claude Code (sem Visual Studio nem C# Dev Kit, que exigem licença paga em empresa do porte da TOTVS) | Gratuito |
| Repositório e CI | GitHub pago (Team) com minutos de Actions | Por usuário + uso |
| Gestão | Linear plano pago (o gratuito limita issues ativas) | Por usuário |
| Desenvolvimento com IA | Assinatura Claude Code de nível mais alto para os 3 engenheiros e o especialista | Por usuário; o item pago que mais retorna |
| IA no produto | API do Claude: Help Assistant nível 1 incluído na assinatura; demais recursos vendidos como add-on | Por uso, repassado |
| Nuvem SaaS | AWS `sa-east-1`: 1 cluster EKS pequeno, RDS PostgreSQL primário + réplica, S3, Secrets Manager | Por uso; cresce com Tenants |
| Ambiente de referência | Oracle com licença de dev/teste já existente na TOTVS, desligado após o último Cutover | Sem custo novo |
| Relatórios PDF | QuestPDF (gratuito abaixo de um limite de faturamento — validar licença) | A confirmar |

Os valores mensais devem ser cotados por Compras no início do projeto. O indicador a acompanhar é o **custo de infraestrutura por Tenant**, que precisa cair à medida que o SaaS cresce.

## Riscos e mitigações

O maior risco é o MVP de 2 meses com todos os módulos; ele só é viável no nível de fluxo essencial e com o escopo travado.

| Risco | Impacto | Mitigação |
| --- | --- | --- |
| Escopo do MVP cresce para paridade | MVP atrasa; pilotos deslizam | Escopo travado nesta tabela de MVP; tudo além vai para o backlog pós-MVP; revisão semanal com a diretoria |
| Especialista de Domínio vira gargalo | Specs param | Ele só decide Suspects e aprova; agentes fazem o resto; meta de horas por Capability medida semanalmente |
| Bugs do legado copiados ou regras erradas | Invoices e impostos errados em produção | Caça a Suspects, Regulation Reference prevalece, testes de invariantes, Parity Run com zero diferenças não explicadas |
| Código de agentes inconsistente ou frágil | Dívida técnica rápida | Módulo de ouro, `CLAUDE.md`, templates, revisão por segundo agente + engenheiro, CI obrigatória |
| Janela de Cutover estoura em clientes grandes | Escritório parado na segunda | Pre-load do histórico, Delta por hash, ≥ 3 ensaios com < 50% da janela, go/no-go no domingo |
| Clientes dependem de comportamentos antigos ou customizações | Resistência e churn | Readiness Scan, lista de Intentional Divergences antes do Cutover, sandbox com dados próprios, incentivo comercial |
| Vazamento de dados de escritórios | Fim do programa | Somente dados anonimizados fora do ambiente fechado, schema por Tenant, criptografia, auditoria, DPA |
| Mudanças fiscais (IBS/CBS, NFS-e Nacional) durante o programa | Retrabalho em dois sistemas | IBS/CBS desenhado desde o início; legado congelado exceto mudanças legais |
| Diretrizes de marca exigirem PO UI ou serviço de identidade corporativo | Troca de front-end ou de Keycloak | Validar com Marca/Design e Arquitetura TOTVS na semana 1 (ADR-0006, ADR-0010) |
| Nome "SISJURI One" indisponível | Rebranding | Busca no INPI pelo Jurídico/Marketing antes de anunciar |

## Primeiras 2 semanas

Ao fim da semana 2, o módulo de ouro (Clients e Matters) roda de ponta a ponta no ambiente de preview, e os agentes começam a escalar a partir dele.

**Semana 1 — decisões e fundação**

- [ ] Nomear os 3 engenheiros e o Especialista de Domínio; liberar o designer por 2 semanas
- [ ] Anunciar o congelamento de funcionalidades do legado
- [ ] Validar com Marca/Design se PO UI é obrigatório, com Arquitetura se há identidade corporativa obrigatória e com Infra se há padrão de IaC
- [ ] Pedir busca de marca "SISJURI One" no INPI
- [ ] Contratar GitHub (Team), Linear e assinaturas Claude Code; criar a conta/organização AWS
- [ ] Criar o repositório `sisjuri-one` no GitHub a partir de `C:\ProjetosSisjuriNext` (glossário e 18 ADRs já prontos)
- [ ] Dev Container + Docker Compose, `CLAUDE.md`, esqueleto do monólito modular, pipeline de CI
- [ ] Designer: corrigir a cor de marca e exportar os tokens do juriTIs DS Core para o tema shadcn
- [ ] Escolher os 2 Pilot Customers no TOTVS Cloud e iniciar o aditivo/DPA para uso de dados anonimizados

**Semana 2 — módulo de ouro e Spec Factory**

- [ ] Construir Clients e Matters à mão com Claude: domínio, API, telas, testes, Feature Guide, tour
- [ ] Keycloak, schema por Tenant, Tenant Admin mínimo, auditoria
- [ ] OpenTofu do ambiente de desenvolvimento na AWS + Argo CD + preview por PR
- [ ] Montar o ambiente de referência Oracle e o pipeline de anonimização com a primeira cópia de piloto; extrair dump completo de schema
- [ ] Rodar o Rule Catalogue do faturamento e a primeira Spec (conversão de moeda) até o portão do especialista
- [ ] Configurar o Linear com marcos (MVP, Pilotos, Ondas) e o primeiro relatório semanal automático
- [ ] Designer: componentes faltantes (combobox, paleta de comandos, drawer, estados vazios) e passe de modernização

## Glossário e referências

Os termos canônicos do programa estão definidos, com os termos a evitar, em `GLOSSARY.md`.

| Termo | Significado |
| --- | --- |
| Tenant | Escritório que assina a plataforma; unidade de isolamento de dados |
| Client (Cliente) | Pessoa ou empresa que o Tenant representa e fatura |
| User | Pessoa que entra na plataforma em nome de um Tenant |
| Matter (Caso) | Unidade de trabalho para um Client onde se lançam tempo, despesas e Invoices (substitui "Pasta") |
| Lawsuit (Processo) | Processo judicial vinculado a um Matter |
| Publication / Deadline | Publicação de diário oficial / prazo dela derivado |
| Pre-invoice → Invoice → Service Tax Invoice | Pré-fatura (absorve a minuta) → Fatura → NFS-e |
| Functional / Billing Currency, Exchange Rate | Moeda dos livros (BRL) / moeda de cobrança do Client / câmbio registrado (PTAX por padrão) |
| Cutover, Wave, Pre-load, Delta, Hypercare | Migração única de um Tenant, grupo de Cutovers, carga antecipada do histórico fechado, carga do fim de semana, suporte intensivo pós-migração |
| Readiness Scan | Análise automática do banco legado do Tenant antes do Cutover |
| Spec, Capability, Acceptance Example | Especificação aprovada / pedaço de comportamento de negócio / exemplo concreto entrada → resultado |
| Rule Catalogue, Suspect, Intentional Divergence | Inventário de regras do legado / possível bug aguardando decisão / diferença aprovada em relação ao legado |
| Regulation Reference, Parity Run | Regras fiscais e legais vigentes mantidas pelo especialista / comparação automática com o legado |
| Feature Guide, Guided Tour, Help Assistant, Setup Checklist | Fonte única da ajuda por Feature / tour da primeira visita / assistente de IA / passos de implantação do Tenant |
| Tenant Admin, Console de Operações, Release Ring | Administração do escritório / console da equipe TOTVS / grupo de Tenants por estágio de liberação |

**Registros de decisão (ADRs)** em `docs/adr/`:
- 0001 Cutover por Tenant sem convivência
- 0002 schema por Tenant
- 0003 sem regra no banco
- 0004 um artefato SaaS/on-premises
- 0005 C#/.NET 10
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
- 0018 tudo como código (OpenTofu)

**Fontes internas:** levantamento dos repositórios `C:\ProjetosTotvsDGF` e `C:\ProjetosLegaldesk` (27/11/2026) e Design System juriTIs DS Core no Figma.
