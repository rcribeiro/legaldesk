# LegalDesk 2027 — Stack tecnológico e implantação

> Trazido para cá em 2026-12-05 do Claude Doc do dono do produto, "LegalDesk 2027 — Tech stack and deployment"; este arquivo passa a ser a fonte, mantido junto com [a versão em inglês](tech-stack.md). Os ADRs ([índice](../adr/README.md)) prevalecem; este é o resumo legível deles. [Central de documentação](../README.md).

## Visão geral

O LegalDesk 2027 é um monólito modular em C#/.NET 10 com front-end em React. Roda em PostgreSQL, ou no Oracle do próprio cliente, e é entregue nos mesmos contêineres Linux para o SaaS na AWS e para instalações on-premises. A aplicação é compilada e testada nos dois bancos a cada mudança. O empacotamento de produção (infraestrutura como código, charts Helm, imagens de release, instalador on-premises) está desenhado nos ADRs, mas ainda não foi construído; veja Prontidão.

| Camada | Escolha (versão em uso) | Por quê, em uma linha | ADR |
| --- | --- | --- | --- |
| Backend | C# em .NET 10 LTS, ASP.NET Core, EF Core 10 | O time revisa C# mais rápido, e as regras e testes em C# do LegalDesk 12 continuam servindo de referência | 0005 |
| Estrutura | Monólito modular: host da API + host do worker, do mesmo código | 3 engenheiros e instalações on-premises leves; as fronteiras entre módulos permitem separar depois | 0007 |
| Banco de dados | PostgreSQL 18 por padrão; Oracle 19c/23ai suportado | Gratuito e portável para o SaaS; o Oracle remove uma objeção de clientes on-premises | 0026 |
| Multi-tenant | Um schema de banco por Tenant (escritório) | Um filtro esquecido nunca expõe dados de um escritório a outro; backup, restauração e exclusão por escritório | 0002 |
| Front-end | React 19, TypeScript 6, Vite 8, shadcn/ui, Tailwind 4 | Sem licença paga de UI (Kendo), visual moderno do juriTIs DS Core, escrito principalmente por agentes de IA | 0006 |
| Identidade | Keycloak 26 (login, MFA, SSO); permissões na plataforma | Identidade open source consolidada, sem mantermos código de login crítico para segurança | 0010, 0036 |
| Configuração | Motor de configuração em tempo de execução, expressões CEL, um único motor de Automações | Tenants diferem só por configuração: nenhum código por cliente | 0009, 0019, 0020, 0023 |
| Arquivos | API S3 (AWS S3 no SaaS; SeaweedFS local e on-premises) | Uma única interface de armazenamento em todo lugar | 0012, 0004 |
| Relatórios | Telerik Reporting (licença existente) | Migra os relatórios `.trdp` do LegalDesk 12 e mantém o designer web | 0005 |
| Empacotamento | Contêineres Linux: Kubernetes no SaaS, Docker Compose ou k3s on-premises | Um único artefato; só a configuração muda | 0004 |
| Nuvem do SaaS | AWS `sa-east-1` (EKS, RDS para PostgreSQL, S3) | Dados no Brasil; só serviços com equivalentes portáveis | 0011, 0012 |
| Infraestrutura | OpenTofu, Helm, Argo CD (GitOps) | Nada em produção é alterado à mão | 0018 |
| Qualidade | GitHub Actions; xUnit v3 + Testcontainers em PostgreSQL e Oracle; Playwright e2e | Os mesmos comandos rodam no notebook, nos agentes e no CI | 0013, 0026 |

## Arquitetura

```mermaid
flowchart TB
  subgraph canais["Canais"]
    web["App web<br/>React, 3 idiomas"]
    rest["API REST pública<br/>webhooks, planejada"]
    mcp["Servidor MCP<br/>para IA, planejado"]
    outlook["Add-in do Outlook<br/>depois"]
  end
  subgraph backend["Backend LegalDesk: um código .NET 10"]
    apihost["Host da API<br/>ASP.NET Core, requisições curtas"]
    worker["Host do worker<br/>lotes de pré-faturas, exportações"]
    negocio["Módulos de negócio<br/>Jurídico · Tempo e Despesas<br/>Faturamento · Receber · Contábil"]
    plataforma["Módulos de plataforma<br/>Identidade · Configuração<br/>Automação · Calendário · Jobs …"]
  end
  keycloak["Keycloak<br/>login, MFA, SSO<br/>Entra ID, Google, SAML"]
  db[("PostgreSQL 18 ou Oracle 19c/23ai<br/>um schema por Tenant:<br/>platform · tenant_a · tenant_b …")]
  arquivos[("Arquivos, API S3<br/>Amazon S3 ou SeaweedFS<br/>uma pasta por Tenant")]
  externos["Serviços externos<br/>BrasilAPI, PTAX, SMTP<br/>NFS-e, bancos: depois"]
  canais --> backend
  backend -->|token validado pela API| keycloak
  backend --> db
  backend --> arquivos
  backend --> externos
```

*Módulos só se chamam pelos seus Contracts. Os mesmos contêineres rodam no SaaS (Kubernetes) e no on-premises (Docker Compose ou k3s).*

Clientes web, de API, de IA e o Outlook chegam todos ao mesmo backend. O host da API responde às requisições e o worker executa as tarefas longas; os dois são construídos com os mesmos módulos. Os dados de cada escritório ficam no seu próprio schema de banco e na sua própria pasta de arquivos.

## Backend: C#/.NET 10, um único monólito modular

O backend é uma solução .NET 10 LTS que gera dois processos: o **host da API** (ASP.NET Core) e o **host do worker**, para tarefas em segundo plano. Os dois são compostos pelos mesmos módulos, listados em `ModuleRegistration.cs`.

**Módulos.** Os módulos de negócio ficam em `src/Modules` (Jurídico, Tempo e Despesas, Faturamento, Contas a Receber e a Pagar, Exportação Contábil). Os módulos de plataforma ficam em `src/Platform` (Tenancy, Identidade, Configuração, Automação, Calendário, Localidades, Armazenamento, Jobs, Exportações, Notificações, Auditoria, Pendências de cadastro, Dashboard, Indicadores, Migração, Mensageria). Cada módulo tem as pastas Domain, Application, Infrastructure e Api, mais um projeto `.Contracts`. Outro módulo só pode referenciar o projeto `.Contracts`; caso contrário, um teste de arquitetura quebra o build.

**Acesso a dados.** EF Core 10, com Npgsql para PostgreSQL e `Oracle.EntityFrameworkCore` para Oracle. Cada módulo é dono das suas tabelas por meio do seu próprio DbContext. Regras de negócio ficam só em C#, nunca em triggers ou stored procedures (ADR-0003).

**Trabalho em segundo plano.** O worker pega tarefas de uma fila durável numa tabela do schema de cada Tenant (`worker_job`). Ele roda a emissão de pré-faturas, as exportações grandes e outros trabalhos longos, para que as requisições web continuem curtas. Construímos essa fila pequena em vez de comprar o Hangfire Pro, e ela funciona igual nos dois bancos.

**Por que C# e não TypeScript de ponta a ponta.** Os agentes de IA escrevem os dois igualmente bem. O limite da nossa vazão é a velocidade com que 3 engenheiros revisam o código escrito pelos agentes, e eles revisam C# mais rápido. As regras de negócio e os testes em C# do LegalDesk 12 também continuam servindo de referência (ADR-0005).

**Por que monólito e não microsserviços.** Com 3 engenheiros, e instalações on-premises que precisam ser leves (API, worker, web, banco, Keycloak), o custo de operar muitos serviços supera o benefício. Fronteiras rígidas entre módulos permitem separar um módulo depois, se um dia ele precisar escalar sozinho (ADR-0007).

```mermaid
flowchart LR
  s1["1. Login no Keycloak<br/>o token indica o Tenant<br/>MFA ou SSO do escritório"]
  s2["2. API valida o token<br/>ASP.NET Core JWT bearer<br/>acha o Tenant no catálogo"]
  s3["3. Escolhe o schema<br/>definido em toda conexão<br/>search_path / CURRENT_SCHEMA"]
  s4["4. Verifica a Permissão<br/>do Perfil ativo<br/>403 quando ela falta"]
  s5["5. Serviço do módulo<br/>regras de negócio só em C#<br/>outros módulos via Contracts"]
  s6["6. EF Core lê e grava<br/>só as tabelas do Tenant<br/>coluna de versão protege edições"]
  s1 --> s2 --> s3 --> s4 --> s5 --> s6
```

*Toda requisição roda num schema de Tenant e num Perfil ativo. Uma conexão sem Tenant vê um schema vazio, nunca dados de outro escritório.*

O Tenant vem do token assinado, nunca da URL nem do corpo da requisição. O schema é definido quando a conexão abre, então uma query não alcança as tabelas de outro escritório mesmo que falte um filtro.

## Dados: PostgreSQL por padrão, Oracle suportado, um schema por Tenant

Cada Tenant (escritório) tem seu próprio schema de banco. No SaaS os schemas dividem um cluster PostgreSQL, um Tenant grande ou regulado pode pagar por um banco dedicado, e uma instalação on-premises tem um único Tenant. Um schema de catálogo, `platform`, lista os Tenants.

**Por que um schema por Tenant (ADR-0002).** Um modelo de tabelas compartilhadas com coluna `tenant_id` é mais barato, mas um filtro esquecido mostraria dados sigilosos de um escritório a outro. Backup, restauração e exclusão LGPD por schema também correspondem um a um aos schemas Oracle por cliente de hoje e à virada (Cutover) de um fim de semana por escritório. O custo é que toda migração roda em todos os schemas de Tenant; o `make migrate` e as ferramentas de release fazem isso.

**Por que PostgreSQL, e por que Oracle também (ADR-0026).** O PostgreSQL é gratuito, roda em qualquer lugar e tem serviço gerenciado em todas as nuvens. O Oracle 19c e 23ai é suportado porque muitos clientes on-premises já pagam pelo Oracle e têm DBAs que o conhecem. O SaaS em si nunca roda Oracle.

**O que custa suportar os dois.** Cerca de 20–30% a mais de esforço na camada de dados, para sempre. As regras que fazem funcionar:

- **Um modelo, dois provedores.** Toda mudança de schema gera duas migrações EF, uma por banco.
- **Só SQL portável no código compartilhado.** Nada de `xmin`, `ILIKE`, `ON CONFLICT` ou operadores `jsonb`; nada exclusivo do Oracle também. A concorrência usa uma coluna de versão explícita.
- **Oracle em compatibilidade 19c,** para que um mesmo script funcione no 19c e no 23ai.
- **Toda a suíte de testes do backend roda nos dois,** PostgreSQL 18 e Oracle Database Free 23ai, no CI. Uma funcionalidade só está pronta quando passa nos dois.

**Nenhuma regra de negócio no banco (ADR-0003).** Nada de triggers ou stored procedures de negócio. O banco só garante integridade: chaves, chaves estrangeiras, índices únicos e restrições CHECK em colunas de enumeração e de faixa.

**Regras de desempenho.** Listas paginam com cursores (keyset), nunca com OFFSET sobre a tabela inteira (ADR-0048). Endpoints críticos têm orçamentos de queries que os testes verificam e que só podem diminuir. Toda Spec tem uma seção "Volumes e desempenho", com linhas por Tenant hoje e em 5 anos, antes de o código começar.

**Diagramas do banco.** Todas as tabelas, colunas, chaves e chaves estrangeiras entre módulos, por módulo: [database/README.md](database/README.md). São gerados do schema migrado por `make db-diagram`, e o CI falha quando uma mudança de schema não os inclui.

**Dados do sistema anterior.** Cada linha migrada guarda sua origem e seu id no sistema anterior, para que a Pré-carga possa rodar de novo com segurança (ADR-0016, ADR-0017). Toda linha e toda coluna das tabelas que a plataforma assume também são copiadas para um Arquivo do sistema anterior por Tenant (ADR-0029, ADR-0030).

## Front-end: React, TypeScript, Vite, shadcn/ui

O app web é uma aplicação React 19 de página única, em TypeScript 6, compilada pelo Vite 8. Os componentes vêm do shadcn/ui (primitivos Radix com Tailwind CSS 4), com o tema do design system juriTIs DS Core. As páginas são declaradas uma vez numa tabela de rotas e carregadas sob demanda, para que o código que toda página carrega na abertura fique abaixo de um limite de 170 kB (gzip) que o lint verifica.

**Por que esta stack (ADR-0006).**

- **Não Vue 3 (o front-end do LegalDesk 12):** está preso a uma licença paga do Kendo UI.
- **Não Angular com PO UI (a biblioteca da TOTVS):** carrega a identidade da TOTVS e parece um ERP corporativo, não o produto moderno e simples que queremos.
- **React com shadcn/ui:** os componentes são copiados para o nosso repositório, não alugados de um fornecedor. Os agentes de IA, que escrevem a maior parte da interface, conhecem esta stack melhor.

**Bibliotecas em uso.** React Router 8 para navegação, TanStack Virtual para listas longas, Recharts para os gráficos do dashboard, `@bufbuild/cel` para avaliar Condições no navegador.

**Regras que toda tela segue.**

- **Visual e acessibilidade:** cores só dos tokens do DS, nos temas claro e escuro, e o lint verifica o contraste WCAG 2.2 AA nos dois.
- **Três idiomas:** nenhum texto fica fixo no código. Toda mensagem existe em pt-BR, en e es, ou o TypeScript não compila.
- **Aprendizado:** toda funcionalidade vem com seu Guia (textos de ajuda nos três idiomas), um Tour guiado por página e ajuda nos campos. O CI reprova uma página sem guia ou tour (ADR-0013).
- **Padrões de interação:** as telas seguem os nossos padrões (chips de filtro, abas de situação com contagens, ações por linha). Ações desabilitadas dizem o porquê. `alert` e `confirm` do navegador são proibidos.

## Identidade e acesso: o Keycloak autentica, a plataforma decide o que cada um pode fazer

O Keycloak 26 cuida só da autenticação. O módulo de Identidade da plataforma cuida da autorização, com os Perfis e Permissões de cada Tenant guardados no schema do próprio Tenant (ADR-0010, ADR-0036).

| Assunto | Responsável | O que cobre |
| --- | --- | --- |
| Quem é você | Keycloak | Senhas, MFA, SSO com o Entra ID, Google ou provedor SAML do escritório, tokens para o app web e a API pública, a claim `tenant`, telas de login com o tema da marca (ADR-0050) |
| O que você pode fazer | Plataforma (módulo de Identidade) | Perfis, suas Permissões, quais Usuários têm quais Perfis, o Perfil ativo que o Usuário escolheu para a sessão |
| Campos sensíveis | Plataforma | Sem a Permissão de leitura (valores, CPFs, tabelas de honorários), o campo sai da API, dos filtros, das exportações e dos dashboards |
| Acesso da equipe Legal Desk | Keycloak, realm separado com MFA | A equipe da Legal Desk entra no Console de Operações |

**Todo endpoint verifica uma Permissão, nunca um papel do Keycloak.** Um teste de arquitetura mantém os papéis do realm fora do código de autorização. A única exceção é uma rede de segurança: um Usuário com o papel `tenant-admin` no Keycloak sempre tem o Perfil Administrador, para que um escritório nunca fique trancado do lado de fora.

**Por que as permissões não são papéis do Keycloak.** O administrador do Tenant precisaria de direitos de administração no Keycloak, e papéis valem para o realm inteiro, enquanto Perfis pertencem a um Tenant. Trocar o Perfil ativo, como os usuários do LegalDesk 12 fazem, exigiria um novo token. As instalações on-premises também se afastariam do SaaS.

**Por que Keycloak e não um login próprio.** É open source, pode ser hospedado por nós ou pelo cliente e entra como mais um contêiner no SaaS e no on-premises. Construir o login com ASP.NET Core Identity e OpenIddict economizaria um contêiner, mas nos deixaria donos de código crítico para segurança.

**Ainda falta construir:** criar e convidar contas do Keycloak pelo próprio app (um passo do Checklist de implantação). Hoje as contas são criadas no Keycloak, e o administrador do Tenant pode atribuir Perfis a um login antes do primeiro acesso do Usuário.

## Configuração, expressões e Automações: nenhum código por cliente

Os Tenants diferem só por configuração, Automações, a API e webhooks; nunca há código escrito para um cliente específico (ADR-0009). Isso substitui a geração de DLLs por cliente do LegalDesk 12.

**O motor de configuração (ADR-0019, ADR-0044).**

- **O que guarda:** Campos personalizados, Registros personalizados, Layouts, listas de opções e regras por campo, além das Configurações do Tenant.
- **Como muda:** é versionado. O administrador do Tenant edita um rascunho, publica e pode voltar a uma versão anterior.
- **Como os módulos se conectam:** um módulo torna uma entidade configurável registrando-a no motor. As regras de Layout então rodam do mesmo jeito no servidor, antes de salvar, e no navegador, enquanto o Usuário digita.

**CEL para Condições e Fórmulas (ADR-0023).** Toda Condição e Fórmula que um Tenant escreve é em CEL, a Common Expression Language. Ela roda com a biblioteca `Cel` no servidor e `@bufbuild/cel` no navegador, e uma suíte de conformidade compartilhada mantém os dois de acordo. Escolhemos CEL em vez de JsonLogic depois de um teste com 28 casos tirados do sistema anterior:

|  | CEL | JsonLogic |
| --- | --- | --- |
| Casos que passam no navegador e no servidor | 26 de 28 | 23 de 28 |
| Navegador e servidor discordam | 0 casos | 3 casos, todos com dinheiro |
| Campo com nome errado | Erro | Falso, sem avisar |
| Texto comparado com número | Erro | Convertido, sem avisar |

CEL não tem tipo decimal, então uma Fórmula de dinheiro precisa terminar com uma função de arredondamento explícita (meio para cima, ou ABNT NBR 5891). Uma Condição nunca executa SQL nem chama um serviço.

**Um único motor de Automações (ADR-0020).** Evento, depois condição, depois ações, com cada execução registrada e proteção contra laços. Deixamos de lado uma linguagem de script genérica: ela causava os bugs de recursão e de erros engolidos registrados no LegalDesk 12, e não pode ser suportada com segurança num SaaS multi-tenant.

## Serviços da plataforma

São serviços compartilhados que todo módulo usa por meio de uma interface pequena. Assim o mesmo código roda na AWS, em outra nuvem ou no servidor de um cliente.

| Serviço | Como funciona | Por quê |
| --- | --- | --- |
| Arquivos (ADR-0012) | `IFileStore` guarda os arquivos de cada Tenant em `tenants/{slug}/` pela API S3 (AWS SDK): Amazon S3 no SaaS, SeaweedFS local e on-premises | S3 é a API padrão de fato; o SeaweedFS substituiu o MinIO, cujo repositório foi arquivado em 2025 |
| E-mail | Notificações enviadas com MailKit por SMTP; o Mailpit captura todas as mensagens no ambiente local | Gratuito, funciona com qualquer provedor (Amazon SES, o servidor SMTP do próprio cliente) |
| Tarefas em segundo plano (ADR-0047) | Fila durável `worker_job` por Tenant, executada pelo host do worker | Trabalho longo (lotes de pré-faturas, exportações grandes) nunca trava uma requisição web; sem o Hangfire Pro pago |
| Exportações (ADR-0048) | Toda exportação de lista é auditada. Até 10.000 linhas roda na requisição; as maiores (até 1.000.000) rodam no worker e são baixadas por um link assinado de curta duração | Nenhum navegador ou servidor fica sem memória; o escritório vê quem exportou o quê |
| Relatórios (ADR-0005) | Telerik Reporting em .NET para Linux (SkiaSharp) | Licença existente; migra os relatórios `.trdp` do LegalDesk 12 e mantém o designer web. Ainda não integrado |
| Cache | Só por meio do `BoundedCache`: toda entrada tem tamanho e validade, e as chaves começam pelo schema do Tenant | Nenhum cache cresce sem limite nem vaza entre Tenants; uma mudança aparece na hora em todas as instâncias |
| Calendário (ADR-0054) | Dias úteis por unidade, a partir dos feriados do escritório e dos municípios do IBGE | Vencimentos e prazos usam uma única regra em todo lugar |
| Auditoria, Pendências de cadastro, Relatório de migração | Histórico de alterações, problemas encontrados na migração, o registro de cada Pré-carga | Todo valor migrado pode ser rastreado até sua origem no sistema anterior |

## Integrações e IA

Todo canal chega ao mesmo backend pelas mesmas regras: o app web, a API REST pública com webhooks, o servidor MCP para clientes de IA e, mais tarde, o add-in do Outlook. Nenhum canal tem lógica de negócio própria.

| Integração | Para quê | Situação |
| --- | --- | --- |
| BrasilAPI (ADR-0027) | Consultar uma empresa pelo CNPJ ao cadastrar um Cliente | Pronta |
| PTAX do Banco Central | Cotações para faturamento em moeda estrangeira | Pronta |
| e-billing LEDES (ADR-0037, ADR-0038) | Tabelas de códigos UTBMS nos lançamentos de horas; um gerador por formato LEDES | Tabelas de códigos prontas; arquivos com as faturas (M5) |
| NFS-e Padrão Nacional, IBS/CBS | Notas fiscais de serviço e os novos tributos sobre consumo | Planejada (marco 6) |
| Boleto/CNAB, PIX, conciliação bancária | Contas a receber | Planejada |
| API REST pública + webhooks (ADR-0009) | Integrações feitas por clientes e parceiros | Planejada |
| Servidor MCP (ADR-0022) | Claude ou outros clientes de IA agem por um Usuário, com as Permissões desse Usuário, com login OAuth pelo Keycloak; o administrador do Tenant liga o recurso | Planejado |
| Assistente de ajuda (ADR-0046) | Responde dúvidas dos Usuários só com base nos Guias das funcionalidades e na Referência de ajuda | Planejado; os guias que ele lê já são escritos com cada funcionalidade |

**Residência de dados para IA (ADR-0011).** O nível de documentação do Assistente de ajuda vem ligado por padrão porque envia só a documentação e a pergunta, nunca dados do Tenant. Todo outro recurso de IA é opcional por Tenant e precisa do consentimento explícito do Tenant, porque os dados saem da plataforma.

## Engenharia e qualidade

Os mesmos comandos rodam no notebook, na worktree de um agente de IA e no CI. `make up seed` sobe o ambiente, e `make lint test e2e` roda o que o CI roda. O dev container traz toda a cadeia de ferramentas (.NET 10 SDK, Node, Playwright).

| Verificação | Ferramentas | O que garante |
| --- | --- | --- |
| Testes do backend | xUnit v3, test host do ASP.NET Core, Testcontainers | Cada API e regra testada contra um banco real, não contra mocks |
| Os dois bancos | A mesma suíte em PostgreSQL 18 e Oracle Free 23ai, em 3 grupos PostgreSQL e 8 grupos Oracle paralelos | Código de dados portável (ADR-0026) |
| Ponta a ponta | Playwright sobre o ambiente completo em Docker Compose | Telas, login e todos os Tours guiados funcionam no navegador |
| Testes de arquitetura | Testes sobre os módulos compilados | Módulos usam só os Contracts uns dos outros; nenhuma verificação de papel do Keycloak; ordem de registro |
| Orçamentos de queries | Testes `[QueryBudget]` contra `tests/budgets.json` | Endpoints críticos não ficam mais caros sem que se perceba |
| Conformidade | Casos JSON compartilhados, executados em C# e em TypeScript | Expressões, regras de Layout e durações dão o mesmo resultado no servidor e no navegador |
| Guias das funcionalidades (ADR-0013) | Script do CI sobre todas as rotas | Nenhuma página sem guia, tour e ajuda nos campos nos três idiomas |
| Lint | ESLint, `dotnet format`, verificação de contraste, limite do bundle | Estilo, acessibilidade (WCAG 2.2 AA) e peso das páginas |

**Como o código é escrito.** Agentes de IA (Claude Code) escrevem a maior parte do código: uma tarefa por worktree e branch do git, PRs pequenos ligados à sua issue no Linear. Os engenheiros especificam o trabalho e revisam. Cada PR recebe uma revisão independente antes do merge, e só entra quando todas as verificações passam. As convenções ficam no `CLAUDE.md`, nos ADRs, no glossário e nas Specs, para que todo agente trabalhe com as mesmas regras.

## Onde implantar: SaaS na AWS, on-premises, GCP e outras nuvens

Um único build roda em todo lugar como contêineres Linux, e só a configuração muda (ADR-0004). A AWS é o SaaS oficial (ADR-0012). O on-premises é um alvo de primeira classe, e o desenho mantém o GCP e outras nuvens em aberto, porque o núcleo da plataforma usa só serviços com equivalentes portáveis: Kubernetes, PostgreSQL gerenciado e armazenamento compatível com S3. Lambda, DynamoDB e outros serviços exclusivos da AWS não são permitidos no núcleo.

```mermaid
flowchart TB
  release["Release: as mesmas imagens de contêiner e charts Helm<br/>API · worker · web · Keycloak, gerados uma vez por release"]
  subgraph aws["AWS sa-east-1 (SaaS): oficial, dados no Brasil"]
    aws1["EKS: app + Keycloak"]
    aws2["RDS PostgreSQL + réplica"]
    aws3["S3 e Secrets Manager"]
    aws4["Argo CD, GitOps"]
  end
  subgraph onprem["On-premises: o servidor do próprio cliente"]
    op1["Docker Compose ou k3s"]
    op2["PostgreSQL ou o Oracle do cliente"]
    op3["SeaweedFS, segredos SOPS"]
    op4["Atualizador + rollback"]
  end
  subgraph outras["GCP, Azure ou OCI: possível, ainda não testado"]
    ot1["GKE, AKS ou OKE"]
    ot2["PostgreSQL gerenciado"]
    ot3["Storage compatível com S3"]
    ot4["Novo módulo OpenTofu"]
  end
  release -->|contínua, por Anel de release| aws
  release -->|release estável mensal| onprem
  release -->|mesmos charts| outras
```

*Só a configuração muda; nenhum serviço exclusivo da AWS no núcleo.*

O SaaS na AWS é o destino oficial e recebe todas as releases continuamente. As instalações on-premises recebem uma release estável por mês, dos mesmos charts. Outras nuvens precisam só de um novo módulo de infraestrutura, sem mudar a aplicação.

| Componente | SaaS na AWS (oficial) | On-premises | GCP (possível, ainda não testado) | Azure / OCI (possível, ainda não testado) |
| --- | --- | --- | --- | --- |
| Contêineres | EKS | Docker Compose ou k3s no servidor Linux do cliente | GKE | AKS / OKE |
| Banco de dados | RDS para PostgreSQL, primário + réplica | PostgreSQL embutido com backup e monitoramento, ou o Oracle 19c/23ai do cliente | Cloud SQL para PostgreSQL | Azure Database for PostgreSQL / OCI Database with PostgreSQL |
| Arquivos | Amazon S3 | Contêiner SeaweedFS | Cloud Storage pela API compatível com S3, ou SeaweedFS no cluster | OCI Object Storage (compatível com S3); no Azure, SeaweedFS no cluster (o Blob não é compatível com S3) |
| Login | Keycloak no cluster | Contêiner Keycloak | Keycloak no cluster | Keycloak no cluster |
| Segredos | Secrets Manager + External Secrets | Arquivos criptografados com SOPS | Secret Manager + External Secrets | Key Vault / OCI Vault + External Secrets |
| E-mail | Amazon SES ou qualquer SMTP | O servidor SMTP do cliente | Qualquer relay SMTP | Qualquer relay SMTP |
| Região | `sa-east-1` São Paulo, dados no Brasil (ADR-0011) | O local do cliente | `southamerica-east1` São Paulo recomendada | Uma região no Brasil recomendada |
| Código de infraestrutura | Módulos OpenTofu + Helm + Argo CD | Pacote gerado dos mesmos charts Helm; ferramenta de atualização com rollback automático | Novo módulo OpenTofu; os mesmos charts Helm | Novo módulo OpenTofu; os mesmos charts Helm |

**Ritmo de releases.** O SaaS recebe releases contínuas por Anéis de release: interno, depois pilotos, primeiros clientes e todos. O on-premises recebe uma release estável por mês, versionada `AAAA.M.patch`, e só as 2 últimas são suportadas.

**Requisito do on-premises.** Clientes que hoje usam Windows/IIS precisam hospedar contêineres Linux. Uma instalação com Docker Compose ou k3s precisa de um servidor ou VM Linux.

**O que o GCP exigiria.** A aplicação não muda. O trabalho é um módulo OpenTofu para GKE, Cloud SQL e armazenamento, uma verificação de que o cliente S3 funciona com a API compatível com S3 do Cloud Storage (senão, SeaweedFS no cluster) e uma rodada completa de testes nesse ambiente. Nenhum trabalho de GCP está planejado hoje.

## Prontidão: o que está pronto e o que falta para produção

A aplicação está bem avançada e roda localmente com o ambiente completo. A implantação em produção ainda não está pronta: a infraestrutura em nuvem, as imagens de release e o pacote on-premises estão desenhados nos ADRs, mas não foram construídos nem estão nos marcos atuais.

**Pronto e testado no CI hoje**

- **Módulos:** Clientes e Casos, Pessoas, Profissionais e Grupos de trabalho, Lançamentos de horas com fechamento e revisões, Tabelas de honorários e valoração (marco 1), Regras de faturamento, Pré-faturas e sua revisão (marcos 2–4, em andamento), Minutas e Faturas com numeração, emitidas a partir da Minuta com os lançamentos marcados como faturados (marco 5, em andamento), Modelos de operação (ADR-0059). Despesas (marco 5b) estão especificadas, não construídas.
- **Serviços da plataforma:** Perfis e Permissões, o motor de configuração com as Configurações do Tenant, Feriados do escritório e dias úteis, Exportações, Pendências de cadastro, o Dashboard inicial.
- **Ferramentas de migração:** a Pré-carga a partir do SISJURI e do LegalDesk 12, com o Arquivo do sistema anterior e o Relatório de migração, testada contra um Oracle legado sintético.
- **Execução:** o ambiente local em Docker Compose (PostgreSQL, Keycloak com imagem tematizada, SeaweedFS, Mailpit, API, worker, web) e o CI nos dois bancos.
- **Painel opcional de desenvolvimento:** o [Tilt](https://tilt.dev) (Apache-2.0) comanda o mesmo Compose, com logs, reinício e botões de migrate, seed, lint e test (`make tilt`, `Tiltfile`). O mesmo Tiltfile deve apontar para um namespace Kubernetes de desenvolvimento quando os charts Helm existirem (ADR-0004, ADR-0018).

**Falta construir antes do primeiro cliente SaaS**

- [ ] Imagens de contêiner de produção para API, worker e web (hoje rodam a partir de imagens SDK no desenvolvimento)
- [ ] Módulos OpenTofu para rede, EKS, RDS, S3, KMS, IAM e backups na AWS
- [ ] Charts Helm e Argo CD (GitOps), com ambientes de preview por PR
- [ ] Ambientes de desenvolvimento, homologação e produção na AWS
- [ ] Monitoramento e alertas (dashboards Grafana, logs, traces)
- [ ] Verificações da cadeia de suprimentos: Kyverno, Checkov, Renovate, imagens assinadas (cosign), SBOM (Syft)
- [ ] Backups com recuperação point-in-time e teste mensal de restauração
- [ ] Console de Operações (ciclo de vida dos Tenants, Anéis de release, acesso de suporte)

**Falta construir para o on-premises**

- [ ] O pacote gerado dos charts Helm (Docker Compose e k3s), com backup e monitoramento do PostgreSQL embutido
- [ ] A ferramenta de atualização: releases assinadas, migrações, rollback automático
- [ ] Uma VM de teste instalada e atualizada todas as noites pelo CI

**Segurança e endurecimento (ADR-0058, aceito em 4 dez 2026).** Não há um produto de API gateway. A proteção vem em três camadas: AWS WAF e Shield na borda (Coraza com o OWASP Core Rule Set on-premises), a Kubernetes Gateway API com Envoy Gateway no cluster, e limites de requisições por Tenant e por Usuário na aplicação.

- **Fase A, na aplicação, a partir da semana de 7 dez 2026:** limites de requisições em gravações, exportações e rotas ligadas ao login; cabeçalhos de segurança (HSTS, CSP, bloqueio de enquadramento); no Keycloak, bloqueio contra força bruta, política de MFA e console de administração fora da internet; varredura de malware nos arquivos enviados, com ClamAV; tempo-limite de consultas e teto de conexões por Tenant no banco; fila justa de tarefas no worker.
- **Fase B, com a frente de infraestrutura a partir de 4 jan 2027 (dono: o dono do produto):** WAF e gateway; OpenTelemetry com Prometheus, Loki e Grafana, mais um fluxo de eventos de segurança; backups multi-AZ, recuperação a um ponto no tempo e teste mensal de restauração (as cópias vão para uma segunda conta AWS em `sa-east-1`, já que o Brasil tem uma única região); verificações da cadeia de suprimentos (Renovate, Trivy, cosign, SBOM); SPF, DKIM e DMARC; página pública de status; teste de invasão externo antes da virada do primeiro piloto.
- **Ainda a confirmar:** as metas de ponto e tempo de recuperação, a retenção dos backups, os limites iniciais de requisições e a duração dos tokens, e a licença das regras mantidas pela Semgrep (não OSI).

## Versões em uso

Lidas do repositório em 5 dez 2026 (`global.json`, `Directory.Packages.props`, `web/package.json`, `compose.yaml`). Atualize esta tabela quando uma versão mudar.

| Componente | Versão | Onde está fixada |
| --- | --- | --- |
| SDK do .NET | 10.0.404 | `global.json` |
| ASP.NET Core, EF Core | 10.0.15 | `Directory.Packages.props` |
| Provedor EF Core do Npgsql | 10.0.4 | `Directory.Packages.props` |
| Provedor EF Core da Oracle | 10.23.26400 | `Directory.Packages.props` |
| CEL (servidor) / `@bufbuild/cel` (navegador) | 0.3.3 / 0.6.2 | `Directory.Packages.props` / `web/package.json` |
| xUnit v3, Testcontainers | 4.0.3, 4.17.0 | `Directory.Packages.props` |
| AWS SDK para S3, MailKit | 4.0.104.12, 4.18.2 | `Directory.Packages.props` |
| React, React Router | 19.3.1, 8.5.3 | `web/package.json` |
| TypeScript, Vite, Tailwind CSS | 6.0.3, 8.4.0, 4.3.5 | `web/package.json` |
| TanStack Virtual, Recharts | 3.14.26, 3.10.1 | `web/package.json` |
| Playwright, ESLint | 1.65.1, 10.16.0 | `web/package.json` |
| Node.js | 26.13.1 | `compose.yaml`, CI |
| PostgreSQL | 18.7 | `compose.yaml` (18, para casar com o que o RDS oferece) |
| Oracle Database Free (CI e testes) | 23.26.4 | `compose.yaml`, Testcontainers |
| Keycloak | 26.8.2 | `compose.yaml`, `infra/keycloak/Dockerfile` |
| SeaweedFS, Mailpit | 4.55, 1.34.0 | `compose.yaml` |

## Licenças e custos

A stack é gratuita e open source, mais a licença do Telerik Reporting que a Legal Desk já tem. Os custos recorrentes são o uso da nuvem, as ferramentas de colaboração e as assinaturas de IA. A stack substitui as licenças de Oracle, Kendo UI, Hangfire Pro e Crystal Reports dos produtos atuais.

| Item | Licença ou plano | Custo |
| --- | --- | --- |
| .NET 10, ASP.NET Core, EF Core, Npgsql | MIT / licença PostgreSQL | Gratuito |
| PostgreSQL, Keycloak, SeaweedFS, React, Vite, shadcn/ui, Tailwind | Open source (OSI) | Gratuito |
| OpenTofu, Helm, Argo CD, Grafana | Open source (OSI); OpenTofu escolhido em vez da Business Source Licence do Terraform | Gratuito |
| Drivers Oracle (ODP.NET, `Oracle.EntityFrameworkCore`) | Não OSI, mas de uso gratuito; aprovados como exceção, pois não existe driver OSI para .NET | Gratuito |
| Telerik Reporting | Licença comercial existente | Já paga; um upgrade pode custar cerca de US$ 499–1.199 por desenvolvedor por ano |
| AWS `sa-east-1` | Uso | Cresce com os Tenants; o indicador é o custo de infraestrutura por Tenant |
| GitHub (plano Team com Actions), Linear | Por usuário + uso | Pago |
| Claude Code e a API do Claude | Por usuário; a IA dentro do produto é repassada | Pago |

**Regra:** qualquer dependência nova com licença não OSI precisa de aprovação antes (CLAUDE.md).

## Como este documento se mantém atualizado

Os ADRs em `docs/adr/` são a fonte da verdade; este documento é o resumo legível deles para o time. Ele é atualizado sempre que uma mudança o afeta:

- um ADR é aceito, alterado ou substituído;
- muda uma versão da stack (.NET, PostgreSQL, React, Keycloak);
- um item de Prontidão é construído;
- um novo destino de implantação é testado.

Ele vive no repositório: altere-o no mesmo PR do ADR, da troca de versão ou da mudança de Prontidão, nos dois idiomas. As páginas do banco e os índices de ADRs e Specs são gerados e verificados pelo CI, então não ficam desatualizados.

| Data | Mudança |
| --- | --- |
| 3 dez 2026 | Primeira versão, a partir dos ADRs 0001–0057, do plano e do repositório no main 719b51a1 |
| 5 dez 2026 | Trazido para o repositório (`docs/architecture/`) com os diagramas redesenhados em Mermaid. Corrigido a partir dos ADRs 0001–0059 e do código: limite do bundle inicial 170 kB (era 178), testes PostgreSQL em 3 grupos, andamento do marco 5, Modelos de operação (ADR-0059), schema definido por conexão também no Oracle. Incluídas a tabela de versões e o link para os diagramas do banco |
