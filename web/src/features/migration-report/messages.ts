import { defineMessages } from "@/i18n/locale";

/**
 * Migration Report (glossary; ADR-0028): pt-BR "Relatório de migração", en "Migration report", es "Informe de migración".
 * Terms from docs/terminology.md: Readiness Scan = Varredura de prontidão / Análisis de preparación, Pre-load = Pré-carga /
 * Precarga, Cutover = Virada / Paso a producción, Intentional Divergence = Divergência intencional / Divergencia intencional,
 * Legacy Archive = Arquivo do sistema anterior / Archivo del sistema anterior.
 * `divergence:<code>` and `divergence:<code>.help` explain each warning code the Pre-load reports; every code a step declares
 * must be here (IntentionalDivergenceCatalogueTests).
 */
export const migrationReportMessages = defineMessages({
  "pt-BR": {
    title: "Relatório de migração",
    intro:
      "O resultado de cada execução da migração do sistema anterior: a conferência de que cada registro foi trazido ou ficou para trás com o motivo, as pendências de cadastro e as divergências intencionais. Na virada, o escritório confere e aceita este relatório.",
    print: "Imprimir",
    loadFailed: "Não foi possível carregar o relatório agora. Tente novamente em instantes.",
    emptyTitle: "Nenhuma execução da migração ainda",
    emptyBody:
      "O relatório aparece aqui depois da primeira varredura de prontidão ou pré-carga, feita pela equipe de migração.",
    run: "Execução",
    startedAt: "Início",
    finishedAt: "Término",
    notFinished: "não terminou",
    viewingOlder: "Você está vendo uma execução anterior.",
    viewLatest: "Ver a mais recente",
    "kind:readiness-scan": "Varredura de prontidão",
    "kind:pre-load": "Pré-carga",
    "kind:delta": "Delta",
    "kind:archive": "Arquivo do sistema anterior (antes do relatório)",
    "kindHelp:readiness-scan":
      "Uma varredura lê e confere tudo, mas não grava nada: os números mostram o que a pré-carga faria.",
    "kindHelp:pre-load": "A pré-carga trouxe o histórico do sistema anterior. Ela pode ser repetida até a virada.",
    "kindHelp:delta": "O delta trouxe o que mudou desde a pré-carga, no fim de semana da virada.",
    "kindHelp:archive":
      "Execução registrada antes de existir este relatório: só tem as contagens do arquivo do sistema anterior.",
    "status:ready": "Pronto: nenhum registro ficou para trás",
    "status:blocked": "Há registros que ficaram para trás e bloqueiam a virada",
    "status:archive-only": "Só contagens do arquivo",
    status: "Situação",
    "decision:spec:clients-matters": "especificação de migração de Clientes e Casos",
    "decision:spec:professionals": "especificação de migração de Profissionais",
    "decision:spec:timesheet-productivity": "especificação de produtividade no timesheet (cronômetros e outros)",
    "decision:adr-0030": "decisão de arquitetura ADR-0030 (escopo do arquivo do sistema anterior)",
    "blocked:run-in-progress":
      "Uma execução mais recente começou e não terminou. Aguarde o fim dela ou peça à equipe de migração para executar a pré-carga de novo.",
    downloadProblems: "Baixar lista completa",
    downloadFailed: "Não foi possível baixar a lista agora. Tente novamente em instantes.",
    "status:unfinished": "A execução não terminou",
    reconciledYes: "A conferência fecha: cada registro lido foi trazido ou tem o motivo de ter ficado para trás.",
    reconciledNo: "A conferência não fecha. Fale com a equipe de migração antes de aceitar.",
    reconciliation: "Conferência de registros",
    reconciliationIntro: "Para cada cadastro: registros lidos = criados + atualizados + unificados + não migrados.",
    entity: "Cadastro",
    read: "Lidos",
    created: "Criados",
    updated: "Atualizados",
    merged: "Unificados",
    mergedHelp: "Cadastros que o escritório já unificou a outro: continuam contados, dentro do cadastro mantido.",
    notMigrated: "Não migrados",
    adds: "Confere",
    addsYes: "Confere",
    addsNo: "Não confere",
    total: "Total",
    "entity:person": "Pessoas",
    "entity:client": "Clientes",
    "entity:matter": "Casos",
    "entity:professional": "Profissionais",
    "entity:category": "Categorias",
    "entity:professional-period": "Períodos dos profissionais",
    "entity:activity-type": "Tipos de atividade",
    "entity:time-entry": "Lançamentos de horas",
    "entity:numbering-setting": "Numeração de clientes e casos",
    "entity:favorite-matter": "Casos favoritos",
    "entity:tenant-setting": "Configurações do escritório",
    "entity:firm-holiday": "Feriados do escritório",
    "entity:office": "Unidades do escritório",
    "entity:practice-area": "Áreas jurídicas",
    "entity:practice-subarea": "Subáreas jurídicas",
    "entity:practice-group": "Grupos jurídicos",
    "entity:client-group": "Grupos econômicos",
    "entity:client-professionals": "Profissionais dos clientes",
    "entity:matter-professionals": "Profissionais dos casos",
    "entity:matter-reviewers": "Outros revisores dos casos",
    "entity:matter-review-route": "Revisão por caso: quem revisa cada caso",
    "entity:billing-arrangement": "Regras de faturamento",
    "entity:billing-group": "Agrupamentos de casos do SISJURI",
    "entity:fixed-fee-setting": "Preferências de honorário fixo do SISJURI",
    "entity:invoice-series": "Séries de faturas (numeração do SISJURI)",
    "entity:payment-terms": "Condições de vencimento do SISJURI",
    "divergence:payment-terms-member-differs": "Casos da mesma regra com condições de vencimento diferentes",
    "divergence:payment-terms-member-differs.help":
      "A regra (ao lado) fatura casos que tinham condições de vencimento diferentes no SISJURI. Ela ficou com a do caso principal do agrupamento (ou, se ele não tinha, a do cliente); confira a condição de vencimento na regra.",
    "divergence:payment-terms-weekdays-ignored": "Dias da semana ignorados na condição de vencimento",
    "divergence:payment-terms-weekdays-ignored.help":
      "O cliente ou caso (ao lado) tinha dias do mês e dias da semana. O SISJURI só usava os dias do mês, e só eles foram trazidos.",
    "divergence:payment-terms-business-mixed": "Dias do mês com e sem dia útil",
    "divergence:payment-terms-business-mixed.help":
      "O cliente ou caso (ao lado) marcava a opção de dia útil em só alguns dias do mês. Aqui a opção vale para todos os dias da condição: ficou desmarcada. Confira a condição de vencimento.",
    "divergence:payment-terms-not-migrated": "Condição de vencimento não trazida",
    "divergence:payment-terms-not-migrated.help":
      "O cliente ou caso (ao lado) não foi trazido, ou o caso não é faturado por nenhuma regra neste mês. Vale a condição do cliente ou o vencimento padrão do escritório; preencha-a na regra se precisar.",
    "problem:billing-office-not-migrated":
      "Escritório a faturar de uma regra que não foi trazido: traga-o em Tabelas de apoio e rode de novo",
    "problem:invoice-office-not-migrated":
      "Escritório com faturas no SISJURI que não foi trazido: traga-o em Tabelas de apoio e rode de novo",
    "problem:payor-billing-office-differs":
      "Pagador faturado no SISJURI por outro escritório que aqui não pode ser representado (escritório não trazido, ou pagador próprio de um caso filho): veja as pendências dos casos do grupo",
    "problem:numbering-bands-invalid":
      "Escritório com as três numerações separadas ligadas, o que o SISJURI não permite: corrija as preferências",
    "problem:numbering-band-start-invalid":
      "Numeração separada sem número inicial válido: corrija as preferências do escritório",
    "divergence:legacy-number-in-reserved-range": "Faturas numeradas dentro de uma faixa reservada",
    "divergence:legacy-number-in-reserved-range.help":
      "O escritório (ao lado) tem faturas com números dentro de uma faixa reservada, feitas à mão no sistema anterior. Elas foram mantidas; a série pula a faixa inteira e continua depois do último número fora dela.",
    "divergence:foreign-expenses-band-not-mapped": "Numeração de faturas de despesas em moeda estrangeira",
    "divergence:foreign-expenses-band-not-mapped.help":
      "O escritório (ao lado) numerava à parte as faturas só de despesas em moeda estrangeira. Aqui essas faturas usam a série de moeda estrangeira, que para antes dos números que o sistema anterior reservava a elas; as faturas de despesas ainda não são emitidas pela plataforma.",
    "divergence:reserved-range-invalid": "Faixa reservada inválida no sistema anterior",
    "divergence:reserved-range-invalid.help":
      "O escritório tem uma faixa reservada (escritório/início/fim ao lado) que termina antes de começar ou começa abaixo de 1. Ela não foi trazida: se o escritório queria reservar esses números, crie a faixa certa em Administração › Séries de faturas.",
    "divergence:reserved-range-overlap": "Faixas reservadas que se sobrepõem",
    "divergence:reserved-range-overlap.help":
      "Esta faixa reservada (escritório/início/fim ao lado) se sobrepõe a outra da mesma série. Ela foi trazida; os números em comum são pulados uma vez só. Se quiser, remova a sobra em Administração › Séries de faturas.",
    "divergence:series-overlap": "Séries de faturas com faixas sobrepostas",
    "divergence:series-overlap.help":
      "Duas séries de faturas deste escritório (escritório/tipo/tipo ao lado) têm faixas de números que se sobrepõem, em geral uma faixa do sistema anterior e uma série criada aqui. Foram trazidas como estão. Antes de emitir faturas, informe, na série que começa antes, um último número permitido abaixo do primeiro número da outra, em Administração › Séries de faturas, onde aparecem marcadas como Faixa sobreposta.",
    "divergence:legacy-month-closing-dates": "Faturas datadas pelo fechamento do mês",
    "divergence:legacy-month-closing-dates.help":
      "O sistema anterior usa o fechamento do mês para datar as faturas (preferência UTILFECHAMENTOFAT ligada): ele as datava no último dia do mês de faturamento mais antigo ainda aberto. Aqui as faturas levam a data do dia em que são emitidas. Feche no sistema anterior os meses já faturados antes da virada, e combine com o escritório que as faturas levem a data do dia.",
    "divergence:legacy-invoice-future-dated": "Faturas com data de emissão futura",
    "divergence:legacy-invoice-future-dated.help":
      "Este escritório (código ao lado) tem faturas no sistema anterior com data de emissão depois do dia da migração. Elas foram trazidas como estão, mas não contam como a última data da série: as primeiras faturas emitidas aqui levam a data do dia. Confira a data dessas faturas no sistema anterior.",
    "entity:fixed-fee-instalment": "Parcelas de honorário fixo",
    "entity:legacy-prebill": "Pré-faturas do sistema anterior",
    "entity:work-group": "Grupos de trabalho",
    "total:status:Unbilled": "Lançamentos pendentes",
    "total:status:Billed": "Lançamentos faturados",
    "total:status:WrittenOff": "Lançamentos em write-off",
    "total:minutes": "Minutos lançados no novo sistema",
    "total:minutes:Unbilled": "Minutos pendentes",
    "total:minutes:Billed": "Minutos faturados",
    "total:minutes:WrittenOff": "Minutos em write-off",
    "total:legacyMinutes": "Minutos lidos do sistema anterior",
    "total:recordsForOthersUnscoped":
      "Usuários que lançam horas para outros, não veem as horas de todos e não lideram grupo de trabalho (verão só o que lançarem)",
    rebuiltHelp: "Refeitos a partir do histórico mensal do sistema anterior: não há um para cada linha lida.",
    "entity:archive": "Arquivo do sistema anterior",
    controlTotals: "Totais no novo sistema",
    "total:status:Open": "Em andamento",
    "total:status:Closed": "Encerrados",
    "total:confidential": "Confidenciais",
    "total:timeEntriesBlocked": "Bloqueados para horas",
    "total:cities:matched": "Cidades associadas a um município do IBGE",
    "total:cities:unmatched": "Cidades sem município do IBGE",
    "total:municipality:by-ibge-code": "Endereços associados pelo código IBGE",
    "total:municipality:by-legacy-code": "Endereços associados pelo código da cidade",
    "total:municipality:by-name": "Endereços associados pelo nome e UF",
    "total:municipality:unmatched": "Endereços sem município",
    "total:rules": "Regras de faturamento lidas",
    "total:rulesToCreate": "Regras de faturamento a trazer",
    "total:coverageConflicts": "Casos em duas regras (fica a mais recente)",
    "total:mattersWithoutRule": "Casos sem regra (regra própria)",
    "total:arrangementsWithoutBillingOffice": "Regras sem escritório faturador (não faturam até alguém escolher)",
    "total:open:P": "Pré-faturas abertas: pendentes",
    "total:open:R": "Pré-faturas abertas: revisadas",
    "total:open:D": "Pré-faturas abertas: em desbloqueio",
    "total:open:F": "Pré-faturas abertas: para faturar",
    "total:open:A": "Pré-faturas abertas: em análise",
    "total:closed:FT": "Pré-faturas faturadas",
    "total:closed:C": "Pré-faturas canceladas",
    legacyTables: "Tabelas do sistema anterior",
    legacyTablesIntro:
      "Cada linha das tabelas que o LegalDesk assume é guardada no arquivo do sistema anterior, com todas as colunas, mesmo as que ainda não são usadas.",
    showTables: "Mostrar tabelas ({count})",
    hideTables: "Ocultar tabelas",
    coverage: "{mapped} de {columns} colunas já são usadas pelo novo sistema; as demais ficam guardadas no arquivo.",
    table: "Tabela",
    rows: "Linhas",
    archived: "Guardadas",
    unchanged: "Sem alteração",
    deletedInSource: "Excluídas no sistema anterior",
    columns: "Colunas",
    columnsMapped: "{mapped} usadas · {archivedOnly} só no arquivo",
    mappedColumns: "Usadas pelo novo sistema",
    archivedOnlyColumns: "Só no arquivo",
    none: "nenhuma",
    notArchivedYet: "Varredura: nada foi guardado",
    problems: "Registros que ficaram para trás",
    problemsIntro:
      "Estes registros não puderam ser trazidos e bloqueiam a virada. Corrija-os no sistema anterior e a equipe de migração executa de novo.",
    code: "Motivo",
    count: "Quantidade",
    legacyIds: "Códigos no sistema anterior",
    andMore: "e mais {count}",
    "problem:backoffice-differs-by-licence": "Licenças com back-office diferente",
    "problem:currency-not-iso": "Moeda de faturamento sem código ISO (informe em Cotações e índices)",
    "problem:category-not-migrated": "Categoria do profissional não foi trazida",
    "problem:favorite-matter-not-migrated": "Caso favorito sem o caso ou o profissional trazido",
    "problem:timer-professional-not-migrated": "Cronômetro sem o profissional trazido",
    "divergence:timer-was-running": "Cronômetro em andamento trazido pausado",
    "divergence:timer-was-running.help":
      "O cronômetro estava rodando no LegalDesk 12. Ele foi trazido pausado, com o tempo contado até a migração, para não somar o tempo da troca de sistema; o usuário confere e retoma.",
    "divergence:timer-draft-unmapped": "Cronômetro sem o caso ou o tipo de atividade",
    "divergence:timer-draft-unmapped.help":
      "O caso ou o tipo de atividade preenchido no cronômetro não foi trazido. O cronômetro veio sem esse campo; o usuário o escolhe ao salvar o lançamento.",
    "problem:vacation-professional-not-migrated": "Férias aprovadas sem o profissional trazido",
    "problem:vacation-period-missing": "Férias aprovadas sem período",
    "problem:vacation-not-scheduled":
      "Férias aprovadas não agendadas: defina o caso e o tipo de atividade das férias em Configurações e rode de novo",
    "problem:matter-not-migrated": "Caso do lançamento não foi trazido",
    "problem:professional-not-migrated": "Profissional do lançamento não foi trazido",
    "problem:billed-as-professional-not-migrated": "Profissional revisado do lançamento não foi trazido",
    "problem:activity-type-not-migrated": "Tipo de atividade do lançamento não foi trazido",
    "problem:settings-changed-during-run": "Configurações alteradas durante a pré-carga: execute de novo",
    "problem:settings-invalid": "Configuração do sistema anterior não pôde ser trazida",
    "problem:holiday-invalid-date": "Feriado com data inexistente: corrija no sistema anterior",
    "problem:holiday-office-not-found":
      "Feriado de uma unidade que não foi trazida: rode de novo depois das tabelas de apoio",
    "problem:subarea-without-area": "Subárea sem área jurídica: corrija no sistema anterior",
    "problem:client-not-found": "Cliente de tempo complementar não encontrado",
    "problem:matter-not-found": "Caso de férias não encontrado",
    "problem:vacation-matter-not-of-client": "Caso de férias não é do cliente de tempo complementar",
    "problem:invalid-setting": "Valor de configuração inválido",
    "problem:unknown-setting": "Configuração desconhecida",
    "problem:out-of-range": "Valor de configuração fora do intervalo",
    "problem:missing-date": "Lançamento sem data",
    "problem:missing-start-date": "Sem data de entrada",
    "problem:temporary-code": "Código provisório (nunca sincronizado)",
    "problem:person-not-migrated": "Pessoa do cliente não foi trazida",
    "problem:client-not-migrated": "Cliente do caso não foi trazido",
    "problem:missing-open-date": "Sem data de abertura",
    "problem:missing-close-date": "Encerrado sem data de encerramento",
    "problem:unsupported-column-type": "Coluna de um tipo que o arquivo ainda não lê",
    "problem:archive-count-mismatch": "As linhas guardadas não conferem com as lidas",
    "problem:instalment-without-due-date": "Parcela sem data de vencimento: corrija no sistema anterior",
    "problem:instalment-matter-ambiguous": "Parcela de um caso do SISJURI que corresponde a mais de um caso",
    "problem:instalment-without-arrangement": "Parcela de um caso sem regra de faturamento de honorários",
    "problem:instalment-without-matter": "Parcela sem caso trazido (de uma regra ou de um caso do SISJURI)",
    "problem:instalment-rule-not-migrated": "Parcela de uma regra que não foi trazida",
    "problem:open-legacy-draft-invoice":
      "Minuta enviada ao cliente e ainda não faturada nem cancelada: fature ou cancele no sistema anterior",
    dataIssues: "Pendências de cadastro",
    dataIssuesIntro:
      "Registros trazidos com dados a revisar. O escritório decide, por tipo, se corrige antes ou depois da virada.",
    atRun: "Nesta execução",
    openNow: "Em aberto agora",
    viewIssues: "Ver pendências",
    noDataIssues: "Nenhuma pendência de cadastro nesta execução.",
    divergences: "Divergências intencionais",
    divergencesIntro:
      "Diferenças aprovadas entre o comportamento do sistema anterior e o do LegalDesk que afetam os dados deste escritório.",
    noDivergences: "Nenhuma divergência intencional nesta execução.",
    decidedIn: "Decisão: {reference}",
    notCatalogued: "Sem explicação cadastrada: fale com a equipe de migração.",
    "divergence:initials-taken": "Sigla do profissional já usada",
    "decision:spec:rates-and-valuation": "especificação de tabelas de honorários, exceções e valorização",
    "decision:adr-0041": "decisão de arquitetura ADR-0041 (valorização a partir dos dados, com memória de cálculo)",
    "decision:adr-0039": "decisão de arquitetura ADR-0039 (exceções de honorários por mês, herdadas)",
    "divergence:rates-source-missing": "Sem tabelas de honorários do SISJURI",
    "divergence:rates-source-missing.help":
      "O banco não tem as tabelas de honorários do SISJURI; as tabelas, honorários dos casos e exceções não foram trazidos nesta execução.",
    "divergence:rate-row-unknown-reference": "Linha de honorários sem cadastro correspondente",
    "divergence:rate-row-unknown-reference.help":
      "A categoria, o profissional, o caso ou a tabela da linha não existe aqui; a linha fica no arquivo do sistema anterior.",
    "divergence:rate-row-ambiguous-matter": "Caso de honorários ambíguo",
    "divergence:rate-row-ambiguous-matter.help":
      "Mais de um caso tem o mesmo código de cliente e pasta; a linha fica no arquivo do sistema anterior até o caso ser identificado.",
    "divergence:valuation-rounding-raw": "Valores das horas sem arredondar",
    "divergence:valuation-rounding-raw.help":
      "O SISJURI guardava o valor de cada lançamento sem arredondar; o escritório começa assim e pode mudar em Configurações.",
    "divergence:valuation-rounding": "Diferença só de arredondamento",
    "divergence:valuation-rounding.help":
      "O valor-hora é o mesmo; o valor do lançamento difere em menos de um centavo, pela regra única de arredondamento.",
    "divergence:valuation-legacy-zero": "Valor zero no sistema anterior",
    "divergence:valuation-legacy-zero.help":
      "O SISJURI deixava o lançamento com valor zero quando não achava o valor-hora; aqui ele é calculado.",
    "divergence:valuation-personal-rate-category": "Valor-hora próprio em outra categoria",
    "divergence:valuation-personal-rate-category.help":
      "A linha do profissional na tabela tinha outra categoria; aqui vale a categoria do período do profissional no mês.",
    "divergence:valuation-legacy-code-shared": "Código de lançamento repetido no sistema anterior",
    "divergence:valuation-legacy-code-shared.help":
      "Dois lançamentos do LegalDesk 12 têm o mesmo código, e o valor do SISJURI pode ser de qualquer um deles: o valor não é comparado nem usado; vale o calculado aqui.",
    "divergence:valuation-billed-kept": "Lançamento faturado mantém o valor",
    "divergence:valuation-billed-kept.help":
      "O lançamento já foi faturado: mantém o valor do sistema anterior; o valor calculado aqui é só informativo.",
    "entity:rate-table": "Tabelas de honorários",
    "entity:rate-table-version": "Vigências das tabelas",
    "entity:rate-rule": "Exceções de honorários",
    "entity:matter-rate-terms": "Honorários dos casos",
    "entity:valuation-parity": "Conferência de valores das horas",
    "entity:prebill-parity": "Conferência das pré-faturas",
    "decision:adr-0055": "decisão de arquitetura ADR-0055 (pré-faturas por uma única função de valores)",
    "divergence:prebill-payor-cent": "Centavo entre pagadores",
    "divergence:prebill-payor-cent.help":
      "O SISJURI arredondava a parte de cada pagador separadamente, e as faturas podiam somar um centavo a mais ou a menos que a pré-fatura. Aqui as partes sempre somam o total: o centavo que sobra vai para a maior parte.",
    "divergence:prebill-legacy-value-typed": "Honorários digitados na emissão",
    "divergence:prebill-legacy-value-typed.help":
      "Os honorários foram digitados na fila de impressão do sistema anterior. O valor calculado aqui é igual ao que o SISJURI tinha calculado antes da digitação.",
    "divergence:prebill-terms-changed": "Desconto padrão mudou depois",
    "divergence:prebill-terms-changed.help":
      "O desconto da pré-fatura corresponde a um percentual diferente do desconto padrão atual do caso: o desconto mudou depois, e o SISJURI não guardava o histórico. Confira o desconto do caso na regra de faturamento.",
    "divergence:prebill-valuation-explained": "Diferença só nos valores das horas",
    "divergence:prebill-valuation-explained.help":
      "Toda a diferença vem de lançamentos cujo valor já foi explicado na conferência de valores das horas (arredondamento, valor zero no sistema anterior, valor-hora próprio ou lançamento faturado). A conta da pré-fatura é a mesma.",
    "divergence:prebill-rate-typed-on-invoice": "Câmbio da fatura diferente da cotação migrada",
    "divergence:prebill-rate-typed-on-invoice.help":
      "A fatura ao lado foi emitida no SISJURI com um câmbio diferente da cotação migrada do dia anterior à pré-fatura (o SISJURI deixa alterar o câmbio na fila de impressão). A comparação usou o câmbio da fatura.",
    "divergence:prebill-correction-not-applied": "Parcela sem a correção que a regra calcula",
    "divergence:prebill-correction-not-applied.help":
      "O SISJURI faturou a parcela pelo valor base ou por um valor corrigido antigo, porque ninguém a corrigiu. O LegalDesk corrige sozinho pelas condições do fixo: confira os dois valores antes da virada.",
    "divergence:prebill-correction-missing-month": "Correção com mês sem índice",
    "divergence:prebill-correction-missing-month.help":
      "Falta o índice de um mês que a correção da parcela precisa. O SISJURI contava esse mês como 0%; o LegalDesk não gera a pré-fatura até o índice ser informado.",
    "divergence:prebill-cap-per-caso": "Limite dividido de outro jeito entre os casos",
    "divergence:prebill-cap-per-caso.help":
      "A pré-fatura (ao lado) tinha limite em mais de um caso. O SISJURI aplicava o limite aos honorários de cada caso; aqui o mesmo total cortado ou usado do saldo é dividido entre os casos pelos honorários de cada um. O total da pré-fatura é o mesmo.",
    "divergence:initials-taken.help":
      "A sigla do profissional já estava em uso no LegalDesk (por um profissional cadastrado antes da virada, ou por outra sigla que só difere em maiúsculas e minúsculas). Como a sigla é única, recebeu um sufixo, por exemplo ABC~2.",
    "divergence:daily-hour-limit-not-positive": "Limite de horas por dia zerado",
    "divergence:daily-hour-limit-not-positive.help":
      "A categoria tinha limite de horas por dia igual a zero (ou negativo), o que recusaria qualquer lançamento. Ela foi trazida sem limite; o administrador pode informar o limite correto em Categorias.",
    "divergence:daily-hour-limit-over-24h": "Limite de horas por dia acima de 24 horas",
    "divergence:daily-hour-limit-over-24h.help":
      "A categoria tinha limite de horas por dia acima de 24 horas. Como nenhum dia tem mais de 24 horas, o limite foi trazido como 24 horas, com o mesmo efeito.",
    "divergence:instalment-lead-days-not-mapped": "Antecedência das parcelas não trazida",
    "divergence:instalment-lead-days-not-mapped.help":
      "A preferência de dias de antecedência do vencimento não era um número inteiro de 0 a 365. Vale o padrão, 0 dias; o administrador pode ajustá-la em Configurações › Honorário fixo.",
    "divergence:client-lead-days-not-migrated": "Antecedência de um cliente não trazida",
    "divergence:client-lead-days-not-migrated.help":
      "O SISJURI tinha dias de antecedência próprios para um cliente que não foi trazido, ou com um valor fora de 0 a 365. Esse cliente usa a antecedência do escritório até alguém preenchê-la na ficha do cliente.",
    "divergence:client-code-ambiguous": "Código de cliente ambíguo",
    "divergence:client-code-ambiguous.help":
      "Um código de cliente do SISJURI (ao lado) corresponde a dois clientes do LegalDesk 12 com códigos diferentes (por exemplo 0102 e 102). Nenhum dos dois recebeu a antecedência própria: confira qual é o cliente certo e preencha-a na ficha dele.",
    "divergence:client-lead-days-conflict": "Antecedência de cliente em conflito",
    "divergence:client-lead-days-conflict.help":
      "Um cliente do LegalDesk corresponde a dois códigos de cliente do SISJURI (ao lado) com antecedências próprias diferentes. Nenhuma foi escolhida: o cliente usa a antecedência do escritório até alguém preenchê-la na ficha do cliente.",
    "entity:billing-cap": "Limites do SISJURI (consumido e saldo)",
    "divergence:correction-stale-legacy": "Valor corrigido do SISJURI diferente do calculado",
    "divergence:correction-stale-legacy.help":
      "O caso ao lado tinha um valor corrigido gravado no SISJURI diferente do que a correção do fixo dá na data que o SISJURI usava (o fim da última parcela pendente, ou o fim do período de referência): alguém não atualizou, ou digitou. O LegalDesk calcula a correção sozinho a cada pré-fatura; confira os índices e o contrato antes da virada.",
    "divergence:cap-consumed-rate-missing": "Fatura sem câmbio próprio fora do consumido",
    "divergence:cap-consumed-rate-missing.help":
      "Uma fatura em outra moeda que a do limite não tinha câmbio próprio (fatura e escritório ao lado). Ela ficou fora do valor já consumido do limite; confira o restante do limite na regra de faturamento.",
    "divergence:cap-shared-by-group": "Um limite para o grupo de casos",
    "divergence:cap-shared-by-group.help":
      "Mais de um caso do agrupamento tinha limite no SISJURI, que controlava cada caso à parte. Aqui o grupo tem um limite só, que soma o consumido de todos; confira o valor do limite na regra.",
    "divergence:invoice-cap-balance-orphaned": "Saldo de limite por fatura sem limite",
    "divergence:invoice-cap-balance-orphaned.help":
      "O caso (ao lado) tinha saldo de faturas anteriores no SISJURI, mas não tem mais limite por fatura, então o SISJURI já não o usava. O saldo não foi trazido.",
    "divergence:cap-threshold": "Limite com menos de 1,00 restante",
    "divergence:cap-threshold.help":
      "Restava ao limite geral da regra (ao lado) mais de 0,00 e até 1,00. O SISJURI tratava isso como limite esgotado; aqui a próxima pré-fatura ainda fatura esse resto.",
    "divergence:invoice-cap-per-caso": "Um limite por fatura para o grupo de casos",
    "divergence:invoice-cap-per-caso.help":
      "Mais de um caso da regra (ao lado) tinha limite por fatura no SISJURI, que o aplicava aos honorários de cada caso. Aqui o limite vale para a pré-fatura da regra inteira; confira o valor do limite na regra.",
    "divergence:invoice-cap-multipayer-draw": "Saldo de limite de grupo com vários pagadores",
    "divergence:invoice-cap-multipayer-draw.help":
      "O caso (ao lado) tem limite por fatura e faz parte de um grupo de limite com vários pagadores. O SISJURI só usava o saldo de faturas anteriores em faturas de um pagador; aqui ele é usado em toda pré-fatura e dividido entre os pagadores.",
    "decision:spec:billing-methods-m3": "especificação de misto, valor mínimo e limites",
    "decision:spec:prebill-emission": "especificação de emissão de pré-faturas",
    "decision:spec:invoices": "especificação de minutas e faturas",
    "decision:spec:billing-arrangements": "especificação de regras de faturamento",
    "divergence:billing-increment-not-mapped": "Unidade de tempo não trazida",
    "divergence:billing-increment-not-mapped.help":
      "A preferência de minutos da UT não era um número inteiro de 1 a 60. Vale a unidade padrão, 10 minutos; o administrador pode ajustá-la em Configurações.",
    "divergence:complementary-time-client-not-migrated": "Cliente de tempo complementar não encontrado",
    "divergence:complementary-time-client-not-migrated.help":
      "O cliente da preferência de tempo complementar não foi trazido. Nenhum caso aceita datas futuras até o administrador escolher o cliente em Configurações.",
    "divergence:vacation-matter-not-mapped": "Caso de férias não trazido",
    "divergence:vacation-matter-not-mapped.help":
      "O caso de férias não foi trazido ou não é um caso do cliente de tempo complementar. O administrador pode escolhê-lo em Configurações.",
    "divergence:holiday-same-day": "Feriado repetido no mesmo dia",
    "divergence:holiday-same-day.help":
      "Havia outro feriado no mesmo dia para a mesma abrangência (todo o escritório ou a mesma unidade). O LegalDesk guarda um feriado por dia em cada abrangência; este registro fica no arquivo do sistema anterior.",
    "divergence:holiday-office-of-month": "Feriados da unidade do mês",
    "divergence:holiday-office-of-month.help":
      "Os dias de um profissional contam com os feriados da unidade em que ele estava naquele mês, não da unidade atual, como fazia o corte do sistema anterior. Um profissional transferido mantém o calendário dos meses já trabalhados.",
    "divergence:holiday-no-office-tenant": "Profissional sem unidade",
    "divergence:holiday-no-office-tenant.help":
      "Um profissional sem unidade no mês usa os feriados de todo o escritório e os nacionais. O sistema anterior recusava o lançamento.",
    "divergence:holiday-yearly-counted": "Feriados anuais e de todo o escritório contam sempre",
    "divergence:holiday-yearly-counted.help":
      "Os feriados que se repetem todo ano e os de todo o escritório contam em todos os dias úteis, inclusive na meta de horas. Alguns relatórios do sistema anterior contavam só os feriados de uma data ou só os da unidade.",
    "divergence:holiday-type-mismatch": "Tipo do feriado diferente do ano",
    "divergence:holiday-type-mismatch.help":
      "O tipo (fixo ou variável) não combinava com o ano do feriado. Valeu o ano, como o sistema anterior o lia: sem ano, o feriado se repete todo ano.",
    "divergence:holiday-hours-invalid": "Horas do feriado inválidas",
    "divergence:holiday-hours-invalid.help":
      "A quantidade de horas não estava entre 0 e 24. O feriado ficou como dia inteiro.",
    "divergence:holiday-code-repeated": "Código de feriado repetido",
    "divergence:holiday-code-repeated.help": "Outro feriado já tinha este código de integração; este ficou sem código.",
    "divergence:holiday-dated-on-yearly-day": "Feriado de data única no dia de um feriado anual",
    "divergence:holiday-dated-on-yearly-day.help":
      "O sistema anterior tinha um feriado de data única no mesmo dia e mês de um feriado que se repete todo ano. Os dois foram mantidos como estavam; o de data única não muda nada e pode ser excluído em Feriados do escritório, se o dia não estiver num período fechado.",
    "decision:adr-0042": "decisão de arquitetura ADR-0042 (corte de timesheet e dias úteis)",
    "decision:adr-0054": "decisão de arquitetura ADR-0054 (feriados por abrangência e calendário de cada unidade)",
    "divergence:currency-is-index": "Índice cadastrado como moeda",
    "divergence:currency-is-index.help":
      "No sistema anterior este cadastro de moeda era um índice (tipo I) e nenhum índice de correção tem o mesmo código. Ele não vira moeda; as cotações que o usam ficam com o código dele.",
    "divergence:currency-iso-shared": "Moeda com código ISO repetido",
    "divergence:currency-iso-shared.help":
      "Outra moeda do sistema anterior já ficou com este código ISO. Esta foi criada com o código antigo e o mesmo ISO; desative a que não usar.",
    "divergence:exchange-rate-duplicate": "Cotação repetida em outra tabela",
    "divergence:exchange-rate-duplicate.help":
      "Duas tabelas de conversão do mesmo par tinham a mesma cotação no dia. Ela foi trazida uma vez.",
    "divergence:exchange-rate-unit-not-currency": "Cotação de unidade que não é moeda",
    "divergence:exchange-rate-unit-not-currency.help":
      "Uma tabela de conversão usa um código que não é moeda (por exemplo, um índice). As cotações foram trazidas com esse código, para a correção por tabela de conversão.",
    "divergence:exchange-rate-lookback": "Câmbio do dia útil anterior",
    "divergence:exchange-rate-lookback.help":
      "Sem cotação no dia anterior à data de referência (fim de semana, feriado), vale a mais recente dos dias úteis anteriores, até o limite da configuração. O sistema anterior exigia a cotação exata do dia anterior.",
    "divergence:index-value-same-month": "Dois valores do índice no mesmo mês",
    "divergence:index-value-same-month.help":
      "O índice tinha valores em dois dias do mesmo mês. Vale o do primeiro dia; o outro fica no arquivo do sistema anterior.",
    "decision:spec:billing-methods-m3b": "especificação de êxito, correção monetária e conversão de moeda",
    "divergence:correction-index-conflict": "Valores do índice no mesmo mês combinados",
    "divergence:correction-index-conflict.help":
      "O índice mensal tinha valores em mais de um dia do mesmo mês. O sistema anterior aplicava todos, um sobre o outro; o mês ficou com o valor equivalente, com uma pendência informativa que mostra os originais.",
    "divergence:correction-index-kept-first": "Dois níveis do índice no mesmo mês",
    "divergence:correction-index-kept-first.help":
      "O índice acumulado tinha valores diferentes em dois dias do mesmo mês. Vale o do primeiro dia, com uma pendência que mostra os dois.",
    "problem:currency-code-taken": "Duas moedas com o mesmo código",
    "problem:exchange-rate-same-currency": "Tabela de conversão de uma moeda para ela mesma",
    "problem:index-code-taken": "Dois índices com o mesmo código",
    "decision:adr-0036": "decisão de arquitetura ADR-0036 (perfis e permissões)",
    "decision:adr-0043": "decisão de arquitetura ADR-0043 (grupos de trabalho)",
    "decision:adr-0053": "decisão de arquitetura ADR-0053 (tempo trabalhado e tempo revisado)",
    "divergence:work-group-member-rights-purpose": "Direitos sobre a equipe só nos módulos do grupo",
    "divergence:work-group-member-rights-purpose.help":
      "No sistema anterior, os responsáveis deste grupo podiam lançar, alterar ou excluir as horas e despesas dos integrantes mesmo sem o grupo ser de timesheet ou despesas. No LegalDesk, os direitos valem só nos módulos marcados no grupo. Se o escritório quer manter esse acesso, marque Timesheet (horas) ou Despesas no grupo.",
    "divergence:work-group-member-rights-expenses-only": "Grupo de despesas não dá mais acesso às horas",
    "divergence:work-group-member-rights-expenses-only.help":
      "No sistema anterior, os responsáveis deste grupo de despesas também podiam lançar, alterar ou excluir as horas dos integrantes. No LegalDesk, um grupo só de despesas não dá acesso às horas. Se o escritório quer manter esse acesso, marque Timesheet (horas) no grupo.",
    "divergence:work-group-duplicate-member": "Profissional repetido no grupo",
    "divergence:work-group-duplicate-member.help":
      "O mesmo profissional aparecia mais de uma vez com a mesma função neste grupo no sistema anterior. Ele ficou uma vez só nessa função. Quem era responsável e integrante continua com as duas funções.",
    "divergence:work-group-mutual-approval": "Profissionais que revisam as horas um do outro",
    "divergence:work-group-mutual-approval.help":
      "Neste grupo, dois profissionais podem revisar as horas um do outro: os dois são responsáveis e integrantes, ou os responsáveis veem e alteram as horas uns dos outros. O sistema anterior permitia e isso foi mantido. Confira se é o que o escritório quer.",
    "divergence:work-group-leader-cannot-approve": "Responsáveis que não podem aprovar horas",
    "divergence:work-group-leader-cannot-approve.help":
      "Um responsável deste grupo de timesheet não tem perfil que permita aprovar ou recusar horas (por exemplo, só tem Advogado, ou ainda não tem usuário). Liderar o grupo diz de quem são as horas; o perfil diz o que ele pode fazer. Ele verá as horas da equipe, mas não as aprovará. Para que aprove, dê a ele um perfil como Coordenador em Administração › Perfis.",
    "divergence:work-group-leader-cannot-edit-team": "Responsáveis que não podem corrigir as horas da equipe",
    "divergence:work-group-leader-cannot-edit-team.help":
      "O grupo dá aos responsáveis direitos sobre as horas dos integrantes, mas um responsável não tem perfil com a permissão Lançar e alterar as horas da equipe. Ele verá as horas, mas não as lançará nem corrigirá. Dê a ele um perfil como Coordenador ou Secretariado, ou marque a permissão no perfil dele.",
    "divergence:work-group-leader-cannot-unlock": "Responsáveis que não podem desbloquear dias da equipe",
    "divergence:work-group-leader-cannot-unlock.help":
      "O grupo dá aos responsáveis o direito de alterar as horas dos integrantes, mas um responsável não tem perfil com a permissão Desbloquear períodos fechados dos integrantes da equipe. Ele não reabrirá dias fechados da equipe. Dê a ele um perfil como Coordenador, ou marque a permissão no perfil dele.",
    "divergence:work-group-leader-default-profile": "Responsáveis só com o perfil padrão",
    "divergence:work-group-leader-default-profile.help":
      "Um responsável deste grupo ainda não recebeu nenhum perfil e atua com o perfil padrão (Advogado, nos perfis que já vêm prontos), que não aprova nem corrige horas da equipe. Em Administração › Perfis › Usuários, dê a ele o perfil que corresponde ao que ele faz no escritório.",
    "divergence:billable-time-shown-to-timekeepers": "Tempo revisado visível para quem lança horas",
    "divergence:billable-time-shown-to-timekeepers.help":
      "No sistema anterior, todos que lançam horas viam o tempo revisado dos próprios lançamentos. Aqui isso é uma permissão de cada perfil: em Administração › Perfis, marque Ver o tempo revisado das próprias horas nos perfis que devem vê-lo.",
    "divergence:work-group-deleted-in-source": "Grupo excluído no sistema anterior",
    "divergence:work-group-deleted-in-source.help":
      "Este grupo veio numa carga anterior, mas não existe mais no sistema anterior. Ele foi inativado (não excluído) e deixa de dar direitos; o histórico dele continua guardado.",
    "divergence:work-group-no-purpose": "Grupo sem módulo",
    "divergence:work-group-no-purpose.help":
      "O grupo só tinha marcados indicadores que o sistema anterior não usava (oportunidades, assuntos jurídicos). Ele foi trazido sem módulo e não dá direito nenhum; marque os módulos para que ele serve ou inative-o.",
    "divergence:cutoff-not-mapped": "Corte de timesheet não trazido",
    "divergence:cutoff-not-mapped.help":
      "Uma preferência de período de corte tinha um valor fora do formato esperado (por exemplo, a tolerância diferente de dias/hh:mm, ou mais de 30 dias úteis). Esse tipo de corte ficou desligado; o administrador pode configurá-lo em Configurações.",
    "divergence:cutoff-incomplete-days-later": "Bloqueio por dias incompletos ainda não existe",
    "divergence:cutoff-incomplete-days-later.help":
      "O sistema anterior bloqueava os lançamentos enquanto houvesse dias úteis fechados com horas a menos. O LegalDesk ainda não tem esse bloqueio: vale só o corte por dias úteis. Acompanhe os timesheets atrasados enquanto isso.",
    "divergence:approval-not-cutoff": "Revisão fora do corte",
    "divergence:approval-not-cutoff.help":
      "Aprovar, recusar e desfazer a revisão de horas não dependem mais do corte de timesheet: o revisor pode revisar lançamentos de períodos fechados, porque a revisão não muda o que foi lançado.",
    "divergence:justified-rejection-pending": "Recusa justificada aguardando decisão",
    "divergence:justified-rejection-pending.help":
      "No sistema anterior, o profissional respondeu à recusa deste lançamento com uma justificativa, e o revisor ainda não tinha decidido. No LegalDesk, responder a uma recusa é reenviar o lançamento: ele chega pendente, com a justificativa como resposta, e o revisor o aprova ou recusa de novo em Revisão de horas (filtro Com resposta).",
    "divergence:entry-owned-by-platform": "Lançamento já numa pré-fatura do LegalDesk",
    "divergence:entry-owned-by-platform.help":
      "Este lançamento de horas está numa pré-fatura gerada no LegalDesk ou já foi faturado por uma fatura do LegalDesk, mas mudou no sistema anterior depois da carga. O LegalDesk mantém o lançamento como está, porque a pré-fatura ou a fatura já o usa. Se a mudança deve valer, faça-a no LegalDesk: na revisão da pré-fatura ou, se for preciso, use Cancelar e gerar de novo.",
    "divergence:approval-route-unknown": "Aprovado também como revisado por caso",
    "divergence:approval-route-unknown.help":
      "No sistema anterior, a revisão de horas e a revisão por caso gravavam a mesma situação, sem dizer qual tela aprovou. No LegalDesk são duas revisões independentes; os lançamentos aprovados foram trazidos aprovados e revisados por caso, tão travados quanto estavam.",
    "divergence:billable-time-explicit": "Tempo revisado fica definido",
    "divergence:billable-time-explicit.help":
      "No sistema anterior, o tempo revisado voltava a acompanhar o tempo trabalhado quando o revisor digitava o mesmo valor. No LegalDesk, o tempo revisado que o revisor define fica definido até ele escolher voltar a acompanhar o tempo trabalhado; lançamentos com tempos iguais foram trazidos acompanhando o tempo trabalhado.",
    "divergence:self-approval": "Revisão das próprias horas",
    "divergence:self-approval.help":
      "No sistema anterior, este lançamento foi recusado pelo próprio profissional. A recusa foi trazida como está, mas no LegalDesk ninguém revisa as próprias horas sem a permissão de aprovar as horas de qualquer profissional.",
    "divergence:cutoff-monthly-grace": "Prazo para corrigir recusados também no corte mensal",
    "divergence:cutoff-monthly-grace.help":
      "O sistema anterior não dava prazo para corrigir lançamentos recusados quando o corte era mensal. No LegalDesk, o prazo vale para todos os tipos de corte.",
    "divergence:rejected-grace-off": "Prazo para corrigir recusados",
    "divergence:rejected-grace-off.help":
      "O sistema anterior não tinha prazo para corrigir lançamentos recusados em período fechado. No LegalDesk, o prazo ficou em 0: o profissional corrige até o fim do dia da recusa. O administrador pode aumentá-lo em Configurações.",
    "decision:adr-0049": "decisão de arquitetura ADR-0049 (numeração de clientes e casos)",
    "divergence:matter-code-collision": "Numeração única com números repetidos",
    "divergence:matter-code-collision.help":
      "O sistema anterior numerava os casos para todo o escritório, mas casos de clientes diferentes têm o mesmo número. A numeração ficou por cliente; o administrador pode mudá-la em Configurações › Numeração.",
    "divergence:client-number-blocks": "Códigos de cliente em blocos por grupo",
    "divergence:client-number-blocks.help":
      "O SISJURI dava aos clientes códigos em blocos por grupo econômico. Os códigos migrados foram mantidos; os clientes novos recebem o próximo código da sequência.",
    "divergence:numbering-ceiling": "Numeração com limite no SISJURI",
    "divergence:numbering-ceiling.help":
      "O SISJURI gerava o próximo número abaixo de um limite, deixando números reservados acima dele. O LegalDesk não tem limite: a sequência continua depois do maior número migrado, e os números reservados podem ser digitados.",
    "divergence:numbering-custom-filter": "Filtro próprio na numeração do SISJURI",
    "divergence:numbering-custom-filter.help":
      "O SISJURI usava uma condição própria do escritório para calcular o próximo número de caso. O LegalDesk não a executa: a sequência continua depois do maior número migrado. Confira a numeração com o administrador.",
    "problem:sisjuri-preferences-unreadable": "Não foi possível ler as preferências do SISJURI (SSJR.CAD_PREFERENCIA)",
    "decision:adr-0044": "decisão de arquitetura ADR-0044 (configurações do lançamento de horas)",
    "divergence:branch-code": "Código do cliente com a loja",
    "divergence:branch-code.help":
      "No sistema anterior, o mesmo código de cliente podia ter mais de uma loja. No LegalDesk, o código do cliente é único, então esses clientes receberam o código seguido da loja (por exemplo, 100-01 e 100-02).",
    "divergence:tariffed-block-dropped": "Bloqueio de lançamentos tabelados",
    "divergence:tariffed-block-dropped.help":
      "O LegalDesk ainda não tem o bloqueio de lançamentos tabelados do caso. Estes casos foram trazidos sem esse bloqueio; a informação original fica guardada no arquivo do sistema anterior.",
    "divergence:table-not-in-this-database": "Tabela que esta instalação não tem",
    "divergence:table-not-in-this-database.help":
      "Uma tabela que o LegalDesk assume não existe no banco deste escritório (por exemplo, tabelas do SISJURI numa instalação só do LegalDesk). Não há dados a trazer dela.",
    acceptance: "Aceite do relatório",
    acceptanceIntro:
      "Ao aceitar, você declara que conferiu este relatório em nome do escritório. O aceite fica registrado com o seu usuário, a data e a hora, e não pode ser alterado.",
    acceptedBy: "Aceito por {name} em {date}",
    acceptedByRole: "Aceito por {name} ({role}) em {date}",
    acceptedUser: "Usuário: {user}",
    note: "Observação",
    signerName: "Seu nome completo",
    signerRole: "Cargo",
    confirmAcceptance: "Conferi este relatório e o aceito em nome do escritório.",
    accept: "Aceitar relatório",
    accepting: "Registrando…",
    acceptedMessage: "Relatório aceito. O aceite fica registrado nesta execução.",
    acceptFailed: "Não foi possível registrar o aceite: {message}",
    "blocked:already-accepted": "Este relatório já foi aceito.",
    "blocked:readiness-scan":
      "Uma varredura de prontidão não é aceita: o escritório aceita o relatório da pré-carga ou do delta.",
    "blocked:not-a-migration": "Esta execução não trouxe registros, então não há relatório a aceitar.",
    "blocked:unfinished": "Esta execução não terminou.",
    "blocked:not-ready":
      "Há registros que ficaram para trás. Corrija-os no sistema anterior; a equipe de migração executa de novo e o novo relatório pode ser aceito.",
    "blocked:newer-run": "Há uma execução mais recente: aceite o relatório dela.",
    signature: "Assinatura",
    signatureDate: "Data",
    history: "Execuções",
    historyIntro: "Todas as execuções ficam registradas.",
    view: "Ver",
    viewing: "Exibindo",
    accepted: "Aceito",
    notAccepted: "—",
  },
  en: {
    title: "Migration report",
    intro:
      "The result of each run of the migration from the legacy system: proof that every record was brought over or left behind with a reason, the data issues and the intentional divergences. At the cutover, the firm reviews and accepts this report.",
    print: "Print",
    loadFailed: "The report couldn't be loaded right now. Try again in a moment.",
    emptyTitle: "No migration runs yet",
    emptyBody: "The report shows up here after the first readiness scan or pre-load, run by the migration team.",
    run: "Run",
    startedAt: "Started",
    finishedAt: "Finished",
    notFinished: "didn't finish",
    viewingOlder: "You're viewing an earlier run.",
    viewLatest: "View the latest",
    "kind:readiness-scan": "Readiness scan",
    "kind:pre-load": "Pre-load",
    "kind:delta": "Delta",
    "kind:archive": "Legacy archive (before this report)",
    "kindHelp:readiness-scan":
      "A readiness scan reads and checks everything but saves nothing: the numbers show what the pre-load would do.",
    "kindHelp:pre-load": "The pre-load brought over the legacy system's history. It can be repeated until the cutover.",
    "kindHelp:delta": "The delta brought over what changed since the pre-load, on the cutover weekend.",
    "kindHelp:archive": "A run recorded before this report existed: it only has the legacy archive's counts.",
    "status:ready": "Ready: no record was left behind",
    "status:blocked": "Some records were left behind and block the cutover",
    "status:archive-only": "Archive counts only",
    status: "Status",
    "decision:spec:clients-matters": "Clients and Matters migration spec",
    "decision:spec:professionals": "Timekeepers migration spec",
    "decision:spec:timesheet-productivity": "timesheet productivity specification (timers and more)",
    "decision:adr-0030": "architecture decision ADR-0030 (legacy archive scope)",
    "blocked:run-in-progress":
      "A newer run started and didn't finish. Wait for it to finish, or ask the migration team to run the pre-load again.",
    downloadProblems: "Download the full list",
    downloadFailed: "The list couldn't be downloaded right now. Try again in a moment.",
    "status:unfinished": "The run didn't finish",
    reconciledYes:
      "The reconciliation balances: every record read was brought over or has a reason for being left behind.",
    reconciledNo: "The reconciliation doesn't balance. Talk to the migration team before accepting.",
    reconciliation: "Record reconciliation",
    reconciliationIntro: "For each record type: records read = created + updated + merged + not migrated.",
    entity: "Record type",
    read: "Read",
    created: "Created",
    updated: "Updated",
    merged: "Merged",
    mergedHelp: "Records the firm already merged into another: still counted, inside the record that was kept.",
    notMigrated: "Not migrated",
    adds: "Balances",
    addsYes: "Balances",
    addsNo: "Doesn't balance",
    total: "Total",
    "entity:person": "People",
    "entity:client": "Clients",
    "entity:matter": "Matters",
    "entity:professional": "Timekeepers",
    "entity:category": "Timekeeper classifications",
    "entity:professional-period": "Timekeeper history periods",
    "entity:activity-type": "Activity types",
    "entity:time-entry": "Time entries",
    "entity:numbering-setting": "Client and matter numbering",
    "entity:favorite-matter": "Favorite matters",
    "entity:tenant-setting": "Firm settings",
    "entity:firm-holiday": "Firm holidays",
    "entity:office": "Offices",
    "entity:practice-area": "Practice areas",
    "entity:practice-subarea": "Practice sub-areas",
    "entity:practice-group": "Practice groups",
    "entity:client-group": "Client groups",
    "entity:client-professionals": "Clients' attorneys",
    "entity:matter-professionals": "Matters' attorneys",
    "entity:matter-reviewers": "Matters' additional reviewers",
    "entity:matter-review-route": "Matter review: who reviews each matter",
    "entity:billing-arrangement": "Billing arrangements",
    "entity:billing-group": "SISJURI matter groups",
    "entity:fixed-fee-setting": "SISJURI flat fee preferences",
    "entity:invoice-series": "Invoice number series (SISJURI numbering)",
    "entity:payment-terms": "SISJURI payment terms",
    "divergence:payment-terms-member-differs": "Matters of one arrangement with different payment terms",
    "divergence:payment-terms-member-differs.help":
      "The arrangement (beside) bills matters that had different payment terms in SISJURI. It kept those of the group's lead matter (or the client's, when the lead matter had none); check the arrangement's payment terms.",
    "divergence:payment-terms-weekdays-ignored": "Weekdays ignored in payment terms",
    "divergence:payment-terms-weekdays-ignored.help":
      "The client or matter (beside) had days of the month and weekdays. SISJURI used only the days of the month, and only they were brought over.",
    "divergence:payment-terms-business-mixed": "Days of the month with and without business-day adjustment",
    "divergence:payment-terms-business-mixed.help":
      "The client or matter (beside) marked the business-day option on only some days of the month. Here the option covers every day of the terms: it was left unchecked. Check the payment terms.",
    "divergence:payment-terms-not-migrated": "Payment terms not brought over",
    "divergence:payment-terms-not-migrated.help":
      "The client or matter (beside) wasn't brought over, or no arrangement bills the matter this month. The client's terms or the firm's default due date apply; set them on the arrangement if needed.",
    "problem:billing-office-not-migrated":
      "An arrangement's office to be billed wasn't brought over: bring it over in Reference lists and run again",
    "problem:invoice-office-not-migrated":
      "An office with invoices in SISJURI wasn't brought over: bring it over in Reference lists and run again",
    "problem:payor-billing-office-differs":
      "A payor was billed in SISJURI from another office that can't be represented here (the office wasn't brought over, or the payor belonged to a child matter): see the data issues of the group's matters",
    "problem:numbering-bands-invalid":
      "An office has all three separate numberings on, which SISJURI doesn't allow: fix the preferences",
    "problem:numbering-band-start-invalid":
      "A separate numbering has no valid first number: fix the office's preferences",
    "divergence:legacy-number-in-reserved-range": "Invoices numbered inside a reserved range",
    "divergence:legacy-number-in-reserved-range.help":
      "The office (beside) has invoices numbered inside a reserved range, made by hand in the previous system. They were kept; the series skips the whole range and continues after the last number outside it.",
    "divergence:foreign-expenses-band-not-mapped": "Numbering of foreign currency expense invoices",
    "divergence:foreign-expenses-band-not-mapped.help":
      "The office (beside) numbered expense-only invoices in a foreign currency separately. Here those invoices use the foreign currency series, which stops below the numbers the previous system kept for them; expense invoices aren't issued by the platform yet.",
    "divergence:reserved-range-invalid": "Invalid reserved range in the previous system",
    "divergence:reserved-range-invalid.help":
      "The office has a reserved range (office/first/last beside) that ends before it starts or starts below 1. It wasn't brought over: if the office meant to reserve those numbers, create the right range under Administration › Invoice number series.",
    "divergence:reserved-range-overlap": "Overlapping reserved ranges",
    "divergence:reserved-range-overlap.help":
      "This reserved range (office/first/last beside) overlaps another one of the same series. It was brought over; the shared numbers are skipped only once. If you like, remove the extra one under Administration › Invoice number series.",
    "divergence:series-overlap": "Invoice number series with overlapping ranges",
    "divergence:series-overlap.help":
      "Two invoice number series of this office (office/kind/kind beside) have number ranges that overlap, usually a range from the previous system and a series created here. They were brought over as they are. Before issuing invoices, give the series that starts first a last number allowed below the other one's first number, under Administration › Invoice number series, where they are marked Overlapping range.",
    "divergence:legacy-month-closing-dates": "Invoices dated by the month-end close",
    "divergence:legacy-month-closing-dates.help":
      "The previous system uses its month-end close to date invoices (preference UTILFECHAMENTOFAT on): it dated them on the last day of the oldest billing month still open. Here invoices take the date of the day they are issued. Close the months already billed in the previous system before the cutover, and agree with the firm that invoices take the day's date.",
    "divergence:legacy-invoice-future-dated": "Invoices with a future issue date",
    "divergence:legacy-invoice-future-dated.help":
      "This office (code beside) has invoices in the previous system with an issue date after the day of the migration. They were brought over as they are, but they don't count as the series' latest date: the first invoices issued here take that day's date. Check those invoices' dates in the previous system.",
    "entity:fixed-fee-instalment": "Flat fee installments",
    "entity:legacy-prebill": "Previous system's prebills",
    "entity:work-group": "Work groups",
    "total:status:Unbilled": "Unbilled entries",
    "total:status:Billed": "Billed entries",
    "total:status:WrittenOff": "Written-off entries",
    "total:minutes": "Minutes recorded in the new system",
    "total:minutes:Unbilled": "Unbilled minutes",
    "total:minutes:Billed": "Billed minutes",
    "total:minutes:WrittenOff": "Written-off minutes",
    "total:legacyMinutes": "Minutes read from the previous system",
    "total:recordsForOthersUnscoped":
      "Users who record time for others, don't see everyone's time and lead no work group (they will see only what they record)",
    rebuiltHelp: "Rebuilt from the legacy system's monthly history: there isn't one per row read.",
    "entity:archive": "Legacy archive",
    controlTotals: "Totals in the new system",
    "total:status:Open": "Open",
    "total:status:Closed": "Closed",
    "total:confidential": "Confidential",
    "total:timeEntriesBlocked": "Blocked for time entries",
    "total:cities:matched": "Cities matched to an IBGE municipality",
    "total:cities:unmatched": "Cities without an IBGE municipality",
    "total:municipality:by-ibge-code": "Addresses matched by IBGE code",
    "total:municipality:by-legacy-code": "Addresses matched by city code",
    "total:municipality:by-name": "Addresses matched by name and state",
    "total:municipality:unmatched": "Addresses without a municipality",
    "total:rules": "Billing rules read",
    "total:rulesToCreate": "Billing rules to bring over",
    "total:coverageConflicts": "Matters in two rules (the newer one kept)",
    "total:mattersWithoutRule": "Matters in no rule (own arrangement)",
    "total:arrangementsWithoutBillingOffice":
      "Arrangements without a billing office (they don't bill until someone sets one)",
    "total:open:P": "Open prebills: pending",
    "total:open:R": "Open prebills: reviewed",
    "total:open:D": "Open prebills: being unlocked",
    "total:open:F": "Open prebills: ready to bill",
    "total:open:A": "Open prebills: under analysis",
    "total:closed:FT": "Billed prebills",
    "total:closed:C": "Canceled prebills",
    legacyTables: "Legacy system tables",
    legacyTablesIntro:
      "Every row of the tables LegalDesk takes over is kept in the legacy archive, with all its columns, including those not used yet.",
    showTables: "Show tables ({count})",
    hideTables: "Hide tables",
    coverage: "{mapped} of {columns} columns are already used by the new system; the rest are kept in the archive.",
    table: "Table",
    rows: "Rows",
    archived: "Kept",
    unchanged: "Unchanged",
    deletedInSource: "Deleted in the legacy system",
    columns: "Columns",
    columnsMapped: "{mapped} used · {archivedOnly} archive only",
    mappedColumns: "Used by the new system",
    archivedOnlyColumns: "Archive only",
    none: "none",
    notArchivedYet: "Scan: nothing was kept",
    problems: "Records left behind",
    problemsIntro:
      "These records couldn't be brought over and block the cutover. Fix them in the legacy system and the migration team runs it again.",
    code: "Reason",
    count: "Count",
    legacyIds: "IDs in the legacy system",
    andMore: "and {count} more",
    "problem:backoffice-differs-by-licence": "Licenses with different back-offices",
    "problem:currency-not-iso": "Billing currency with no ISO code (set it in Exchange rates and indexes)",
    "problem:category-not-migrated": "The timekeeper's classification wasn't brought over",
    "problem:favorite-matter-not-migrated": "Favorite matter whose matter or timekeeper wasn't brought over",
    "problem:timer-professional-not-migrated": "Timer whose timekeeper wasn't brought over",
    "divergence:timer-was-running": "Running timer brought over paused",
    "divergence:timer-was-running.help":
      "The timer was running in LegalDesk 12. It was brought over paused, with the time counted up to the migration, so the switchover isn't counted; the user checks it and resumes it.",
    "divergence:timer-draft-unmapped": "Timer without its matter or activity type",
    "divergence:timer-draft-unmapped.help":
      "The matter or activity type filled in on the timer wasn't brought over. The timer came without that field; the user picks it when saving the entry.",
    "problem:vacation-professional-not-migrated": "Approved vacation whose timekeeper wasn't brought over",
    "problem:vacation-period-missing": "Approved vacation without a period",
    "problem:vacation-not-scheduled":
      "Approved vacation not scheduled: set the vacation matter and activity type in Settings and run again",
    "problem:matter-not-migrated": "The time entry's matter wasn't brought over",
    "problem:professional-not-migrated": "The time entry's timekeeper wasn't brought over",
    "problem:billed-as-professional-not-migrated": "The time entry's billed-as timekeeper wasn't brought over",
    "problem:activity-type-not-migrated": "The time entry's activity type wasn't brought over",
    "problem:settings-changed-during-run": "Settings changed during the pre-load: run it again",
    "problem:settings-invalid": "A legacy setting couldn't be brought over",
    "problem:holiday-invalid-date": "Holiday with a date that doesn't exist: fix it in the legacy system",
    "problem:holiday-office-not-found":
      "Holiday of an office that wasn't brought over: run again after the reference lists",
    "problem:subarea-without-area": "Sub-area without a practice area: fix it in the legacy system",
    "problem:client-not-found": "Complementary time client not found",
    "problem:matter-not-found": "Vacation matter not found",
    "problem:vacation-matter-not-of-client": "Vacation matter isn't the complementary time client's",
    "problem:invalid-setting": "Invalid setting value",
    "problem:unknown-setting": "Unknown setting",
    "problem:out-of-range": "Setting value out of range",
    "problem:missing-date": "Time entry without a date",
    "problem:missing-start-date": "No start date",
    "problem:temporary-code": "Temporary code (never synced)",
    "problem:person-not-migrated": "The client's person wasn't brought over",
    "problem:client-not-migrated": "The matter's client wasn't brought over",
    "problem:missing-open-date": "No open date",
    "problem:missing-close-date": "Closed without a close date",
    "problem:unsupported-column-type": "A column type the archive can't read yet",
    "problem:archive-count-mismatch": "The rows kept don't match the rows read",
    "problem:instalment-without-due-date": "Installment with no due date: fix it in the previous system",
    "problem:instalment-matter-ambiguous": "Installment of a SISJURI matter that matches more than one matter",
    "problem:instalment-without-arrangement": "Installment of a matter with no billing arrangement for its fees",
    "problem:instalment-without-matter": "Installment with no matter brought over (of a rule or a SISJURI matter)",
    "problem:instalment-rule-not-migrated": "Installment of a rule that wasn't brought over",
    "problem:open-legacy-draft-invoice":
      "Draft invoice sent to the client and not yet billed or canceled: bill or cancel it in the previous system",
    dataIssues: "Data issues",
    dataIssuesIntro:
      "Records brought over with data to review. For each type, the firm decides whether to fix them before or after the cutover.",
    atRun: "In this run",
    openNow: "Open now",
    viewIssues: "View issues",
    noDataIssues: "No data issues in this run.",
    divergences: "Intentional divergences",
    divergencesIntro:
      "Approved differences between how the legacy system and LegalDesk behave that affect this firm's data.",
    noDivergences: "No intentional divergences in this run.",
    decidedIn: "Decided in: {reference}",
    notCatalogued: "No explanation on file: talk to the migration team.",
    "divergence:initials-taken": "Timekeeper initials already in use",
    "decision:spec:rates-and-valuation": "rate tables, exceptions and valuation spec",
    "decision:adr-0041": "architecture decision ADR-0041 (valuation from inputs, with a trace)",
    "decision:adr-0039": "architecture decision ADR-0039 (rate exceptions by month, inherited)",
    "divergence:rates-source-missing": "No SISJURI rate tables",
    "divergence:rates-source-missing.help":
      "The database has no SISJURI rate tables; tables, matter rates and exceptions weren't brought in this run.",
    "divergence:rate-row-unknown-reference": "Rate row without a matching record",
    "divergence:rate-row-unknown-reference.help":
      "The row's classification, timekeeper, matter or table doesn't exist here; the row stays in the previous system's archive.",
    "divergence:rate-row-ambiguous-matter": "Ambiguous matter in a rate row",
    "divergence:rate-row-ambiguous-matter.help":
      "More than one matter has the same client and matter number; the row stays in the archive until the matter is identified.",
    "divergence:valuation-rounding-raw": "Unrounded time values",
    "divergence:valuation-rounding-raw.help":
      "SISJURI stored each entry's value unrounded; the firm starts that way and may change it in Settings.",
    "divergence:valuation-rounding": "Rounding difference only",
    "divergence:valuation-rounding.help":
      "The rate is the same; the entry's value differs by less than a cent, by the one rounding rule.",
    "divergence:valuation-legacy-zero": "Zero value in the previous system",
    "divergence:valuation-legacy-zero.help":
      "SISJURI left an entry at zero when it found no rate; here it is computed.",
    "divergence:valuation-personal-rate-category": "Own rate under another classification",
    "divergence:valuation-personal-rate-category.help":
      "The timekeeper's row on the table had another classification; here the classification of the timekeeper's period that month applies.",
    "divergence:valuation-legacy-code-shared": "Time entry code shared in the previous system",
    "divergence:valuation-legacy-code-shared.help":
      "Two LegalDesk 12 time entries have the same code, and the SISJURI value could be either one's: it's neither compared nor used; the value computed here applies.",
    "divergence:valuation-billed-kept": "Billed entry keeps its value",
    "divergence:valuation-billed-kept.help":
      "The entry was already billed: it keeps the previous system's value; the value computed here is for information.",
    "entity:rate-table": "Rate tables",
    "entity:rate-table-version": "Rate table effective months",
    "entity:rate-rule": "Rate exceptions",
    "entity:matter-rate-terms": "Matter rates",
    "entity:valuation-parity": "Time value check",
    "entity:prebill-parity": "Prebill check",
    "decision:adr-0055": "architecture decision ADR-0055 (prebills by one money function)",
    "divergence:prebill-payor-cent": "A cent between payors",
    "divergence:prebill-payor-cent.help":
      "SISJURI rounded each payor's share on its own, so the invoices could add up to a cent more or less than the prebill. Here the shares always add up to the total: the leftover cent goes to the largest share.",
    "divergence:prebill-legacy-value-typed": "Fees typed at billing",
    "divergence:prebill-legacy-value-typed.help":
      "The fees were typed on the previous system's print queue. The amount computed here equals what SISJURI had computed before it was typed over.",
    "divergence:prebill-terms-changed": "Standard discount changed since",
    "divergence:prebill-terms-changed.help":
      "The prebill's discount matches a different percentage than the matter's current standard discount: the discount changed since, and SISJURI kept no history of it. Check the matter's discount on the billing arrangement.",
    "divergence:prebill-valuation-explained": "Differences only in time values",
    "divergence:prebill-valuation-explained.help":
      "The whole difference comes from time entries whose value the time value check already explained (rounding, a zero in the previous system, a personal rate, or a billed entry). The prebill's arithmetic is the same.",
    "divergence:prebill-rate-typed-on-invoice": "Invoice exchange rate differs from the migrated rate",
    "divergence:prebill-rate-typed-on-invoice.help":
      "The invoice shown was issued in SISJURI at an exchange rate other than the migrated rate of the day before the pre-bill (SISJURI lets the rate be changed on the print queue). The comparison used the invoice's rate.",
    "divergence:prebill-correction-not-applied": "Installment without the adjustment the arrangement computes",
    "divergence:prebill-correction-not-applied.help":
      "SISJURI billed the installment at its base amount or at an old adjusted amount, because nobody adjusted it. LegalDesk adjusts it on its own from the flat fee terms: check both amounts before go-live.",
    "divergence:prebill-correction-missing-month": "Adjustment with a month without an index",
    "divergence:prebill-correction-missing-month.help":
      "A month the installment's adjustment needs has no index value. SISJURI counted that month as 0%; LegalDesk doesn't generate the pre-bill until the index is entered.",
    "divergence:prebill-cap-per-caso": "Fee cap split differently among the matters",
    "divergence:prebill-cap-per-caso.help":
      "The prebill (shown) had a fee cap on more than one matter. SISJURI applied the cap to each matter's own fees; here the same total cut or drawn from the carried-over amount is split among the matters by their fees. The prebill's total is the same.",
    "divergence:initials-taken.help":
      "The timekeeper's initials were already in use in LegalDesk (by a timekeeper added before the cutover, or by other initials differing only in case). Initials are unique, so a suffix was added, for example ABC~2.",
    "divergence:daily-hour-limit-not-positive": "Zero daily hour limit",
    "divergence:daily-hour-limit-not-positive.help":
      "The classification had a daily hour limit of zero (or less), which would refuse every entry. It was brought over with no limit; an administrator can enter the right limit under Classifications.",
    "divergence:daily-hour-limit-over-24h": "Daily hour limit above 24 hours",
    "divergence:daily-hour-limit-over-24h.help":
      "The classification had a daily hour limit above 24 hours. No day has more than 24 hours, so it was brought over as 24 hours, with the same effect.",
    "divergence:instalment-lead-days-not-mapped": "Installment lead days not brought over",
    "divergence:instalment-lead-days-not-mapped.help":
      "The preference for days ahead of the due date wasn't a whole number from 0 to 365. The default, 0 days, applies; an administrator can change it in Settings › Flat fee.",
    "divergence:client-lead-days-not-migrated": "A client's lead days not brought over",
    "divergence:client-lead-days-not-migrated.help":
      "SISJURI had lead days of its own for a client that wasn't brought over, or with a value outside 0 to 365. That client uses the firm's lead days until someone fills them in on the client's page.",
    "divergence:client-code-ambiguous": "Ambiguous client code",
    "divergence:client-code-ambiguous.help":
      "A SISJURI client code (shown alongside) matches two LegalDesk 12 clients with different codes (for example 0102 and 102). Neither got its own lead time: check which client is the right one and enter it on that client.",
    "divergence:client-lead-days-conflict": "Conflicting client lead time",
    "divergence:client-lead-days-conflict.help":
      "A LegalDesk client matches two SISJURI client codes (shown) with different lead times of their own. Neither was chosen: the client uses the firm's lead time until someone fills it in on the client's page.",
    "entity:billing-cap": "SISJURI caps (consumed and balance)",
    "divergence:correction-stale-legacy": "SISJURI's adjusted amount differs from the computed one",
    "divergence:correction-stale-legacy.help":
      "The matter shown had an adjusted amount stored in SISJURI that differs from what the flat fee adjustment gives on the date SISJURI used (the end of the last pending instalment, or else the end of the reference period): it wasn't updated, or was typed in. LegalDesk computes the adjustment itself on each pre-bill; check the indexes and the contract before go-live.",
    "divergence:cap-consumed-rate-missing": "Invoice without its own rate left out of the consumed amount",
    "divergence:cap-consumed-rate-missing.help":
      "An invoice in a currency other than the cap's had no rate of its own (office and invoice shown). It was left out of the cap's consumed amount; check the remaining cap on the billing arrangement.",
    "divergence:cap-shared-by-group": "One cap for the matter group",
    "divergence:cap-shared-by-group.help":
      "More than one matter of the group had a cap in SISJURI, which tracked each matter on its own. Here the group has one cap, adding up what all of them consumed; check the cap amount on the arrangement.",
    "divergence:invoice-cap-balance-orphaned": "Per-invoice cap balance with no cap",
    "divergence:invoice-cap-balance-orphaned.help":
      "The matter (shown) had a balance from earlier invoices in SISJURI but no longer has a per-invoice cap, so SISJURI no longer used it. The balance wasn't brought over.",
    "divergence:cap-threshold": "Fee cap with under 1.00 left",
    "divergence:cap-threshold.help":
      "The arrangement's overall cap (shown) had more than 0.00 and up to 1.00 left. SISJURI treated that as a used-up cap; here the next prebill still bills what is left.",
    "divergence:invoice-cap-per-caso": "One per-invoice cap for the matter group",
    "divergence:invoice-cap-per-caso.help":
      "More than one matter of the arrangement (shown) had a per-invoice cap in SISJURI, which applied it to each matter's fees. Here the cap applies to the whole arrangement's prebill; check the cap on the arrangement.",
    "divergence:invoice-cap-multipayer-draw": "Cap balance of a multi-payor group",
    "divergence:invoice-cap-multipayer-draw.help":
      "The matter (shown) has a per-invoice cap and belongs to a multi-payor cap group. SISJURI used the balance from earlier invoices only on single-payor invoices; here it is used on every prebill and split among the payors.",
    "decision:spec:billing-methods-m3": "mixed, minimum fee and caps spec",
    "decision:spec:prebill-emission": "prebill generation spec",
    "decision:spec:invoices": "draft invoices and invoices spec",
    "decision:spec:billing-arrangements": "billing arrangements spec",
    "divergence:billing-increment-not-mapped": "Billing increment not brought over",
    "divergence:billing-increment-not-mapped.help":
      "The UT minutes preference wasn't a whole number from 1 to 60. The default increment, 10 minutes, applies; an administrator can change it under Settings.",
    "divergence:complementary-time-client-not-migrated": "Complementary time client not found",
    "divergence:complementary-time-client-not-migrated.help":
      "The client in the complementary time preference wasn't brought over. No matter accepts future dates until an administrator chooses the client under Settings.",
    "divergence:vacation-matter-not-mapped": "Vacation matter not brought over",
    "divergence:vacation-matter-not-mapped.help":
      "The vacation matter wasn't brought over, or isn't a matter of the complementary time client. An administrator can choose it under Settings.",
    "divergence:holiday-same-day": "Holiday repeated on the same day",
    "divergence:holiday-same-day.help":
      "Another holiday fell on the same day for the same scope (the whole firm or the same office). LegalDesk keeps one holiday per day in each scope; this row stays in the legacy archive.",
    "divergence:holiday-office-of-month": "Holidays of the month's office",
    "divergence:holiday-office-of-month.help":
      "A timekeeper's days count the holidays of the office they were in that month, not their current office, as the legacy cut-off did. A transferred timekeeper keeps the calendar of the months already worked.",
    "divergence:holiday-no-office-tenant": "Timekeeper without an office",
    "divergence:holiday-no-office-tenant.help":
      "A timekeeper with no office that month gets the whole-firm and national holidays. The legacy system refused the entry.",
    "divergence:holiday-yearly-counted": "Yearly and whole-firm holidays always count",
    "divergence:holiday-yearly-counted.help":
      "Holidays that repeat every year and whole-firm ones count in every business-day count, the hours target included. Some legacy reports counted only one-date holidays or only an office's own.",
    "divergence:holiday-type-mismatch": "Holiday type doesn't match its year",
    "divergence:holiday-type-mismatch.help":
      "The type (fixed or variable) didn't match the holiday's year. The year was kept, as the legacy system read it: without a year, the holiday repeats every year.",
    "divergence:holiday-hours-invalid": "Invalid holiday hours",
    "divergence:holiday-hours-invalid.help":
      "The number of hours wasn't between 0 and 24. The holiday was kept as a whole day.",
    "divergence:holiday-code-repeated": "Repeated holiday code",
    "divergence:holiday-code-repeated.help":
      "Another holiday already had this integration code; this one was left without a code.",
    "divergence:holiday-dated-on-yearly-day": "One-time holiday on a yearly holiday's day",
    "divergence:holiday-dated-on-yearly-day.help":
      "The previous system had a one-time holiday on the same day and month as a holiday that repeats every year. Both were kept as they were; the one-time holiday changes nothing and can be deleted in Firm holidays, unless its day is in a closed period.",
    "decision:adr-0042": "architecture decision ADR-0042 (timesheet cut-off and business days)",
    "decision:adr-0054": "architecture decision ADR-0054 (holidays by scope and each office's calendar)",
    "divergence:currency-is-index": "Index set up as a currency",
    "divergence:currency-is-index.help":
      "In the legacy system this currency record was an index (type I), and no adjustment index has its code. It doesn't become a currency; rates that use it keep its code.",
    "divergence:currency-iso-shared": "Currency with a repeated ISO code",
    "divergence:currency-iso-shared.help":
      "Another legacy currency already took this ISO code. This one was created with its old code and the same ISO code; deactivate the one you don't use.",
    "divergence:exchange-rate-duplicate": "Rate repeated in another table",
    "divergence:exchange-rate-duplicate.help":
      "Two conversion tables of the same pair had the same rate that day. It was brought over once.",
    "divergence:exchange-rate-unit-not-currency": "Rate of a unit that isn't a currency",
    "divergence:exchange-rate-unit-not-currency.help":
      "A conversion table uses a code that isn't a currency (an index, for example). Its rates were brought over under that code, for adjustments by conversion table.",
    "divergence:exchange-rate-lookback": "Rate from an earlier business day",
    "divergence:exchange-rate-lookback.help":
      "When the day before the reference date has no rate (a weekend or holiday), the latest rate of the business days before it applies, up to the setting's limit. The legacy system required the exact previous day's rate.",
    "divergence:index-value-same-month": "Two index values in one month",
    "divergence:index-value-same-month.help":
      "The index had values on two days of the same month. The first day's applies; the other stays in the legacy archive.",
    "decision:spec:billing-methods-m3b": "success fees, inflation adjustment and currency conversion spec",
    "divergence:correction-index-conflict": "Index values in one month combined",
    "divergence:correction-index-conflict.help":
      "The monthly index had values on more than one day of the same month. The legacy system applied all of them, one on top of the other; the month holds the equivalent value, with an informational data issue showing the originals.",
    "divergence:correction-index-kept-first": "Two index levels in one month",
    "divergence:correction-index-kept-first.help":
      "The accumulated index had different values on two days of the same month. The first day's applies, with a data issue showing both.",
    "problem:currency-code-taken": "Two currencies with the same code",
    "problem:exchange-rate-same-currency": "Conversion table from a currency to itself",
    "problem:index-code-taken": "Two indexes with the same code",
    "decision:adr-0036": "architecture decision ADR-0036 (roles and permissions)",
    "decision:adr-0043": "architecture decision ADR-0043 (work groups)",
    "decision:adr-0053": "architecture decision ADR-0053 (worked time and billable time)",
    "divergence:work-group-member-rights-purpose": "Leader rights apply only to what the group is used for",
    "divergence:work-group-member-rights-purpose.help":
      "In the previous system, this group's leaders could record, change or delete their members' time and expenses even though the group wasn't used for time entries or expenses. In LegalDesk, rights apply only to the areas checked on the group. If the firm wants to keep that access, check Time entries or Expenses on the group.",
    "divergence:work-group-member-rights-expenses-only": "Expenses group no longer gives access to time",
    "divergence:work-group-member-rights-expenses-only.help":
      "In the previous system, this expenses group's leaders could also record, change or delete their members' time. In LegalDesk, an expenses-only group gives no access to time. If the firm wants to keep that access, check Time entries on the group.",
    "divergence:work-group-duplicate-member": "Timekeeper twice in the group",
    "divergence:work-group-duplicate-member.help":
      "The same timekeeper was in this group more than once in the same role in the previous system. They're in it once in that role. Someone who was a leader and a member keeps both roles.",
    "divergence:work-group-mutual-approval": "Timekeepers who approve each other's time",
    "divergence:work-group-mutual-approval.help":
      "In this group, two timekeepers can approve each other's time: both are leaders and members, or leaders see and change each other's time. The previous system allowed it and it was kept. Check that this is what the firm wants.",
    "divergence:work-group-leader-cannot-approve": "Leaders who can't approve time",
    "divergence:work-group-leader-cannot-approve.help":
      "A leader of this timesheet group has no role that lets them approve or reject time (for example, only Advogado, or no user yet). Leading the group says whose time; the role says what they may do. They'll see the team's time but won't approve it. For them to approve, give them a role such as Coordenador in Administration › Roles.",
    "divergence:work-group-leader-cannot-edit-team": "Leaders who can't correct the team's time",
    "divergence:work-group-leader-cannot-edit-team.help":
      "The group gives leaders rights over the members' time, but a leader has no role with the permission Record and edit the team's time. They'll see the time but won't record or correct it. Give them a role such as Coordenador or Secretariado, or check the permission on their role.",
    "divergence:work-group-leader-cannot-unlock": "Leaders who can't unlock their team's days",
    "divergence:work-group-leader-cannot-unlock.help":
      "The group lets leaders change the members' time, but a leader has no role with the permission Unlock closed periods of team members. They won't reopen the team's closed days. Give them a role such as Coordenador, or check the permission on their role.",
    "divergence:work-group-leader-default-profile": "Leaders with only the default role",
    "divergence:work-group-leader-default-profile.help":
      "A leader of this group hasn't been given any role yet and acts with the default role (Advogado among the built-in roles), which neither approves nor corrects the team's time. In Administration › Roles › Users, give them the role that matches what they do at the firm.",
    "divergence:billable-time-shown-to-timekeepers": "Billable time shown to timekeepers",
    "divergence:billable-time-shown-to-timekeepers.help":
      "In the previous system, everyone who recorded time saw the billable time of their own entries. Here it is a permission of each role: in Administration › Roles, check See the billable time of their own time on the roles that should see it.",
    "divergence:work-group-deleted-in-source": "Group deleted in the previous system",
    "divergence:work-group-deleted-in-source.help":
      "This group came over in an earlier load, but the previous system no longer has it. It was deactivated (not deleted) and gives no rights; its history is kept.",
    "divergence:work-group-no-purpose": "Group not used for anything",
    "divergence:work-group-no-purpose.help":
      "The group only had flags the previous system didn't use (opportunities, legal matters). It came over with no area and gives no rights; check what it is used for, or deactivate it.",
    "divergence:cutoff-not-mapped": "Timesheet cut-off not brought over",
    "divergence:cutoff-not-mapped.help":
      "A cut-off preference held a value in an unexpected format (for example, a grace period other than days/hh:mm, or more than 30 business days). That kind of close stays off; an administrator can set it under Settings.",
    "divergence:cutoff-incomplete-days-later": "Blocking while days are incomplete not applied yet",
    "divergence:cutoff-incomplete-days-later.help":
      "The legacy system blocked time entries while any closed business day had fewer hours than expected. LegalDesk doesn't have that block yet: only the rolling close applies. Keep an eye on missing time meanwhile.",
    "divergence:approval-not-cutoff": "Approval outside the cut-off",
    "divergence:approval-not-cutoff.help":
      "Approving, rejecting and undoing time approval no longer depend on the timesheet cut-off: reviewers can review entries of closed periods, because approval doesn't change what was recorded.",
    "divergence:justified-rejection-pending": "Justified rejection awaiting a decision",
    "divergence:justified-rejection-pending.help":
      "In the legacy system, the timekeeper answered this entry's rejection with a justification and the reviewer hadn't decided yet. In LegalDesk, answering a rejection resubmits the entry: it arrives pending, with the justification as its response, and the reviewer approves or rejects it again in Time approval (With response filter).",
    "divergence:entry-owned-by-platform": "Time entry already on a LegalDesk pre-bill",
    "divergence:entry-owned-by-platform.help":
      "This time entry is on a pre-bill generated in LegalDesk, or a LegalDesk invoice already billed it, but it changed in the legacy system after the load. LegalDesk keeps the entry as it is, because the pre-bill or invoice already uses it. If the change should apply, make it in LegalDesk: in the pre-bill review or, if needed, with Cancel and generate again.",
    "divergence:approval-route-unknown": "Approved also counts as matter-reviewed",
    "divergence:approval-route-unknown.help":
      "In the legacy system, time approval and matter review wrote the same status, without saying which screen approved. In LegalDesk they are two independent reviews; approved entries were brought over approved and matter-reviewed, as frozen as they were.",
    "divergence:billable-time-explicit": "Billable time stays as set",
    "divergence:billable-time-explicit.help":
      "In the legacy system, billable time went back to following the worked time when a reviewer typed the same value. In LegalDesk, billable time a reviewer sets stays set until they choose to follow the worked time again; entries whose two times were equal were brought over following the worked time.",
    "divergence:self-approval": "Reviewing one's own time",
    "divergence:self-approval.help":
      "In the legacy system, this entry was rejected by its own timekeeper. The rejection was brought over as it is, but in LegalDesk nobody reviews their own time without the permission to approve anyone's time.",
    "divergence:cutoff-monthly-grace": "Days to fix rejected entries also with the monthly close",
    "divergence:cutoff-monthly-grace.help":
      "The legacy system gave no time to fix rejected entries when the close was monthly. In LegalDesk, the days to fix them apply to every kind of close.",
    "divergence:rejected-grace-off": "Days to fix rejected entries",
    "divergence:rejected-grace-off.help":
      "The legacy system had no time to fix rejected entries in a closed period. In LegalDesk it was set to 0: the timekeeper fixes them until the end of the rejection day. An administrator can raise it under Settings.",
    "decision:adr-0049": "architecture decision ADR-0049 (client and matter numbering)",
    "divergence:matter-code-collision": "One firm-wide sequence with repeated numbers",
    "divergence:matter-code-collision.help":
      "The previous system numbered matters for the whole firm, but matters of different clients share numbers. Numbering stays per client; the Tenant Admin can change it in Settings › Numbering.",
    "divergence:client-number-blocks": "Client numbers in blocks per group",
    "divergence:client-number-blocks.help":
      "SISJURI gave clients numbers in blocks per company group. Migrated numbers are kept; new clients take the next number in sequence.",
    "divergence:numbering-ceiling": "SISJURI numbering under a ceiling",
    "divergence:numbering-ceiling.help":
      "SISJURI took the next number below a ceiling, leaving reserved numbers above it. LegalDesk has no ceiling: the sequence continues after the highest migrated number, and reserved numbers can be typed.",
    "divergence:numbering-custom-filter": "Custom filter in SISJURI numbering",
    "divergence:numbering-custom-filter.help":
      "SISJURI used a firm-specific condition to work out the next matter number. LegalDesk doesn't run it: the sequence continues after the highest migrated number. Check the numbering with the Tenant Admin.",
    "problem:sisjuri-preferences-unreadable": "SISJURI's preferences (SSJR.CAD_PREFERENCIA) couldn't be read",
    "decision:adr-0044": "architecture decision ADR-0044 (time entry settings)",
    "divergence:branch-code": "Client code with its branch",
    "divergence:branch-code.help":
      "In the legacy system, one client code could have more than one branch (loja). In LegalDesk a client code is unique, so these clients got the code followed by the branch (for example, 100-01 and 100-02).",
    "divergence:tariffed-block-dropped": "Block on flat-fee entries",
    "divergence:tariffed-block-dropped.help":
      "LegalDesk doesn't have the matter's block on flat-fee (tabelado) entries yet. These matters were brought over without it; the original setting is kept in the legacy archive.",
    "divergence:table-not-in-this-database": "Table this installation doesn't have",
    "divergence:table-not-in-this-database.help":
      "A table LegalDesk takes over doesn't exist in this firm's database (for example, SISJURI tables in a LegalDesk-only installation). There's no data to bring over from it.",
    acceptance: "Report acceptance",
    acceptanceIntro:
      "By accepting, you confirm you reviewed this report on behalf of the firm. The acceptance is recorded with your user, the date and time, and can't be changed.",
    acceptedBy: "Accepted by {name} on {date}",
    acceptedByRole: "Accepted by {name} ({role}) on {date}",
    acceptedUser: "User: {user}",
    note: "Note",
    signerName: "Your full name",
    signerRole: "Title",
    confirmAcceptance: "I reviewed this report and accept it on behalf of the firm.",
    accept: "Accept report",
    accepting: "Recording…",
    acceptedMessage: "Report accepted. The acceptance is recorded on this run.",
    acceptFailed: "The acceptance couldn't be recorded: {message}",
    "blocked:already-accepted": "This report has already been accepted.",
    "blocked:readiness-scan":
      "A readiness scan isn't accepted: the firm accepts the report of the pre-load or the delta.",
    "blocked:not-a-migration": "This run didn't bring over any records, so there's no report to accept.",
    "blocked:unfinished": "This run didn't finish.",
    "blocked:not-ready":
      "Some records were left behind. Fix them in the legacy system; the migration team runs it again, and the new report can be accepted.",
    "blocked:newer-run": "There's a newer run: accept its report instead.",
    signature: "Signature",
    signatureDate: "Date",
    history: "Runs",
    historyIntro: "Every run is kept on record.",
    view: "View",
    viewing: "Showing",
    accepted: "Accepted",
    notAccepted: "—",
  },
  es: {
    title: "Informe de migración",
    intro:
      "El resultado de cada ejecución de la migración desde el sistema anterior: la prueba de que cada registro se trajo o quedó atrás con el motivo, los pendientes de registro y las divergencias intencionales. En el paso a producción, el estudio revisa y acepta este informe.",
    print: "Imprimir",
    loadFailed: "No se pudo cargar el informe ahora. Intenta de nuevo en un momento.",
    emptyTitle: "Todavía no hay ejecuciones de la migración",
    emptyBody:
      "El informe aparece aquí después del primer análisis de preparación o de la precarga, hechos por el equipo de migración.",
    run: "Ejecución",
    startedAt: "Inicio",
    finishedAt: "Fin",
    notFinished: "no terminó",
    viewingOlder: "Estás viendo una ejecución anterior.",
    viewLatest: "Ver la más reciente",
    "kind:readiness-scan": "Análisis de preparación",
    "kind:pre-load": "Precarga",
    "kind:delta": "Delta",
    "kind:archive": "Archivo del sistema anterior (antes del informe)",
    "kindHelp:readiness-scan":
      "Un análisis lee y revisa todo, pero no guarda nada: los números muestran lo que haría la precarga.",
    "kindHelp:pre-load":
      "La precarga trajo el historial del sistema anterior. Puede repetirse hasta el paso a producción.",
    "kindHelp:delta": "El delta trajo lo que cambió desde la precarga, el fin de semana del paso a producción.",
    "kindHelp:archive":
      "Ejecución registrada antes de que existiera este informe: solo tiene los conteos del archivo del sistema anterior.",
    "status:ready": "Listo: ningún registro quedó atrás",
    "status:blocked": "Hay registros que quedaron atrás y bloquean el paso a producción",
    "status:archive-only": "Solo conteos del archivo",
    status: "Estado",
    "decision:spec:clients-matters": "especificación de migración de Clientes y Asuntos",
    "decision:spec:professionals": "especificación de migración de Profesionales",
    "decision:spec:timesheet-productivity":
      "especificación de productividad en la hoja de tiempo (cronómetros y otros)",
    "decision:adr-0030": "decisión de arquitectura ADR-0030 (alcance del archivo del sistema anterior)",
    "blocked:run-in-progress":
      "Una ejecución más reciente comenzó y no terminó. Espera a que termine o pide al equipo de migración que ejecute la precarga de nuevo.",
    downloadProblems: "Descargar la lista completa",
    downloadFailed: "No se pudo descargar la lista ahora. Intenta de nuevo en un momento.",
    "status:unfinished": "La ejecución no terminó",
    reconciledYes: "La conciliación cuadra: cada registro leído se trajo o tiene el motivo por el que quedó atrás.",
    reconciledNo: "La conciliación no cuadra. Habla con el equipo de migración antes de aceptar.",
    reconciliation: "Conciliación de registros",
    reconciliationIntro: "Para cada tipo de registro: leídos = creados + actualizados + unificados + no migrados.",
    entity: "Tipo de registro",
    read: "Leídos",
    created: "Creados",
    updated: "Actualizados",
    merged: "Unificados",
    mergedHelp: "Registros que el estudio ya unificó con otro: siguen contados, dentro del registro que se mantuvo.",
    notMigrated: "No migrados",
    adds: "Cuadra",
    addsYes: "Cuadra",
    addsNo: "No cuadra",
    total: "Total",
    "entity:person": "Personas",
    "entity:client": "Clientes",
    "entity:matter": "Asuntos",
    "entity:professional": "Profesionales",
    "entity:category": "Categorías",
    "entity:professional-period": "Períodos de los profesionales",
    "entity:activity-type": "Tipos de actividad",
    "entity:time-entry": "Registros de horas",
    "entity:numbering-setting": "Numeración de clientes y asuntos",
    "entity:favorite-matter": "Asuntos favoritos",
    "entity:tenant-setting": "Configuración del estudio",
    "entity:firm-holiday": "Feriados del estudio",
    "entity:office": "Oficinas",
    "entity:practice-area": "Áreas de práctica",
    "entity:practice-subarea": "Subáreas de práctica",
    "entity:practice-group": "Grupos de práctica",
    "entity:client-group": "Grupos económicos",
    "entity:client-professionals": "Profesionales de los clientes",
    "entity:matter-professionals": "Profesionales de los asuntos",
    "entity:matter-reviewers": "Otros revisores de los asuntos",
    "entity:matter-review-route": "Revisión por asunto: quién revisa cada asunto",
    "entity:billing-arrangement": "Acuerdos de facturación",
    "entity:billing-group": "Agrupaciones de asuntos de SISJURI",
    "entity:fixed-fee-setting": "Preferencias de honorario fijo de SISJURI",
    "entity:invoice-series": "Series de facturas (numeración de SISJURI)",
    "entity:payment-terms": "Condiciones de pago de SISJURI",
    "divergence:payment-terms-member-differs": "Asuntos de un mismo acuerdo con condiciones de pago distintas",
    "divergence:payment-terms-member-differs.help":
      "El acuerdo (al lado) factura asuntos que tenían condiciones de pago distintas en SISJURI. Quedó con las del asunto principal del grupo (o las del cliente, si ese no tenía); revisa las condiciones de pago del acuerdo.",
    "divergence:payment-terms-weekdays-ignored": "Días de la semana ignorados en las condiciones de pago",
    "divergence:payment-terms-weekdays-ignored.help":
      "El cliente o asunto (al lado) tenía días del mes y días de la semana. SISJURI usaba solo los días del mes, y solo ellos se trajeron.",
    "divergence:payment-terms-business-mixed": "Días del mes con y sin ajuste a día hábil",
    "divergence:payment-terms-business-mixed.help":
      "El cliente o asunto (al lado) marcaba la opción de día hábil solo en algunos días del mes. Aquí la opción vale para todos los días de las condiciones: quedó desmarcada. Revisa las condiciones de pago.",
    "divergence:payment-terms-not-migrated": "Condiciones de pago no traídas",
    "divergence:payment-terms-not-migrated.help":
      "El cliente o asunto (al lado) no se trajo, o ningún acuerdo factura el asunto este mes. Valen las condiciones del cliente o el vencimiento estándar del estudio; defínelas en el acuerdo si hace falta.",
    "problem:billing-office-not-migrated":
      "La oficina a facturar de un acuerdo no fue traída: tráela en Listas de referencia y ejecuta de nuevo",
    "problem:invoice-office-not-migrated":
      "Una oficina con facturas en SISJURI no fue traída: tráela en Listas de referencia y ejecuta de nuevo",
    "problem:payor-billing-office-differs":
      "Un pagador se facturaba en SISJURI desde otra oficina que aquí no se puede representar (la oficina no se trajo, o el pagador era de un asunto hijo): revisa los pendientes de los asuntos del grupo",
    "problem:numbering-bands-invalid":
      "Una oficina tiene activas las tres numeraciones separadas, lo que SISJURI no permite: corrige las preferencias",
    "problem:numbering-band-start-invalid":
      "Una numeración separada no tiene un número inicial válido: corrige las preferencias de la oficina",
    "divergence:legacy-number-in-reserved-range": "Facturas numeradas dentro de un rango reservado",
    "divergence:legacy-number-in-reserved-range.help":
      "La oficina (al lado) tiene facturas con números dentro de un rango reservado, hechas a mano en el sistema anterior. Se mantuvieron; la serie salta el rango entero y sigue después del último número fuera de él.",
    "divergence:foreign-expenses-band-not-mapped": "Numeración de facturas de gastos en moneda extranjera",
    "divergence:foreign-expenses-band-not-mapped.help":
      "La oficina (al lado) numeraba aparte las facturas solo de gastos en moneda extranjera. Aquí esas facturas usan la serie de moneda extranjera, que se detiene antes de los números que el sistema anterior les reservaba; la plataforma todavía no emite facturas de gastos.",
    "divergence:reserved-range-invalid": "Rango reservado inválido en el sistema anterior",
    "divergence:reserved-range-invalid.help":
      "La oficina tiene un rango reservado (oficina/inicio/fin al lado) que termina antes de empezar o empieza por debajo de 1. No se trajo: si la oficina quería reservar esos números, crea el rango correcto en Administración › Series de facturas.",
    "divergence:reserved-range-overlap": "Rangos reservados que se superponen",
    "divergence:reserved-range-overlap.help":
      "Este rango reservado (oficina/inicio/fin al lado) se superpone con otro de la misma serie. Se trajo; los números en común se saltan una sola vez. Si quieres, quita el sobrante en Administración › Series de facturas.",
    "divergence:series-overlap": "Series de facturas con rangos superpuestos",
    "divergence:series-overlap.help":
      "Dos series de facturas de esta oficina (oficina/tipo/tipo al lado) tienen rangos de números que se superponen, por lo general un rango del sistema anterior y una serie creada aquí. Se trajeron tal como estaban. Antes de emitir facturas, indica en la serie que empieza antes un último número permitido menor que el primer número de la otra, en Administración › Series de facturas, donde aparecen marcadas como Rango superpuesto.",
    "divergence:legacy-month-closing-dates": "Facturas fechadas por el cierre del mes",
    "divergence:legacy-month-closing-dates.help":
      "El sistema anterior usa el cierre del mes para fechar las facturas (preferencia UTILFECHAMENTOFAT activada): las fechaba el último día del mes de facturación más antiguo aún abierto. Aquí las facturas llevan la fecha del día en que se emiten. Cierra en el sistema anterior los meses ya facturados antes de la migración, y acuerda con la oficina que las facturas lleven la fecha del día.",
    "divergence:legacy-invoice-future-dated": "Facturas con fecha de emisión futura",
    "divergence:legacy-invoice-future-dated.help":
      "Esta oficina (código al lado) tiene facturas en el sistema anterior con fecha de emisión posterior al día de la migración. Se trajeron tal como están, pero no cuentan como la última fecha de la serie: las primeras facturas emitidas aquí llevan la fecha del día. Revisa la fecha de esas facturas en el sistema anterior.",
    "entity:fixed-fee-instalment": "Cuotas de honorario fijo",
    "entity:legacy-prebill": "Prefacturas del sistema anterior",
    "entity:work-group": "Grupos de trabajo",
    "total:status:Unbilled": "Registros pendientes",
    "total:status:Billed": "Registros facturados",
    "total:status:WrittenOff": "Registros castigados",
    "total:minutes": "Minutos registrados en el nuevo sistema",
    "total:minutes:Unbilled": "Minutos pendientes",
    "total:minutes:Billed": "Minutos facturados",
    "total:minutes:WrittenOff": "Minutos castigados",
    "total:legacyMinutes": "Minutos leídos del sistema anterior",
    "total:recordsForOthersUnscoped":
      "Usuarios que registran horas para otros, no ven las horas de todos y no lideran grupo de trabajo (verán solo lo que registren)",
    rebuiltHelp: "Rehechos a partir del historial mensual del sistema anterior: no hay uno por cada fila leída.",
    "entity:archive": "Archivo del sistema anterior",
    controlTotals: "Totales en el nuevo sistema",
    "total:status:Open": "En curso",
    "total:status:Closed": "Cerrados",
    "total:confidential": "Confidenciales",
    "total:timeEntriesBlocked": "Bloqueados para horas",
    "total:cities:matched": "Ciudades asociadas a un municipio del IBGE",
    "total:cities:unmatched": "Ciudades sin municipio del IBGE",
    "total:municipality:by-ibge-code": "Direcciones asociadas por código IBGE",
    "total:municipality:by-legacy-code": "Direcciones asociadas por código de ciudad",
    "total:municipality:by-name": "Direcciones asociadas por nombre y estado",
    "total:municipality:unmatched": "Direcciones sin municipio",
    "total:rules": "Reglas de facturación leídas",
    "total:rulesToCreate": "Reglas de facturación a traer",
    "total:coverageConflicts": "Asuntos en dos reglas (queda la más reciente)",
    "total:mattersWithoutRule": "Asuntos sin regla (acuerdo propio)",
    "total:arrangementsWithoutBillingOffice":
      "Acuerdos sin oficina de facturación (no facturan hasta que alguien la elija)",
    "total:open:P": "Prefacturas abiertas: pendientes",
    "total:open:R": "Prefacturas abiertas: revisadas",
    "total:open:D": "Prefacturas abiertas: en desbloqueo",
    "total:open:F": "Prefacturas abiertas: para facturar",
    "total:open:A": "Prefacturas abiertas: en análisis",
    "total:closed:FT": "Prefacturas facturadas",
    "total:closed:C": "Prefacturas canceladas",
    legacyTables: "Tablas del sistema anterior",
    legacyTablesIntro:
      "Cada fila de las tablas que LegalDesk asume se guarda en el archivo del sistema anterior, con todas sus columnas, incluso las que aún no se usan.",
    showTables: "Mostrar tablas ({count})",
    hideTables: "Ocultar tablas",
    coverage: "{mapped} de {columns} columnas ya las usa el nuevo sistema; las demás quedan guardadas en el archivo.",
    table: "Tabla",
    rows: "Filas",
    archived: "Guardadas",
    unchanged: "Sin cambios",
    deletedInSource: "Eliminadas en el sistema anterior",
    columns: "Columnas",
    columnsMapped: "{mapped} usadas · {archivedOnly} solo en el archivo",
    mappedColumns: "Usadas por el nuevo sistema",
    archivedOnlyColumns: "Solo en el archivo",
    none: "ninguna",
    notArchivedYet: "Análisis: no se guardó nada",
    problems: "Registros que quedaron atrás",
    problemsIntro:
      "Estos registros no se pudieron traer y bloquean el paso a producción. Corrígelos en el sistema anterior y el equipo de migración ejecuta de nuevo.",
    code: "Motivo",
    count: "Cantidad",
    legacyIds: "Códigos en el sistema anterior",
    andMore: "y {count} más",
    "problem:backoffice-differs-by-licence": "Licencias con back-office distinto",
    "problem:currency-not-iso": "Moneda de facturación sin código ISO (infórmalo en Tipos de cambio e índices)",
    "problem:category-not-migrated": "No se trajo la categoría del profesional",
    "problem:favorite-matter-not-migrated": "Asunto favorito sin el asunto o el profesional traído",
    "problem:timer-professional-not-migrated": "Cronómetro sin el profesional traído",
    "divergence:timer-was-running": "Cronómetro en marcha traído en pausa",
    "divergence:timer-was-running.help":
      "El cronómetro estaba en marcha en LegalDesk 12. Se trajo en pausa, con el tiempo contado hasta la migración, para no sumar el tiempo del cambio de sistema; el usuario lo revisa y lo reanuda.",
    "divergence:timer-draft-unmapped": "Cronómetro sin el asunto o el tipo de actividad",
    "divergence:timer-draft-unmapped.help":
      "El asunto o el tipo de actividad del cronómetro no se trajo. El cronómetro vino sin ese campo; el usuario lo elige al guardar el registro.",
    "problem:vacation-professional-not-migrated": "Vacaciones aprobadas sin el profesional traído",
    "problem:vacation-period-missing": "Vacaciones aprobadas sin período",
    "problem:vacation-not-scheduled":
      "Vacaciones aprobadas no programadas: define el asunto y el tipo de actividad de vacaciones en Configuración y vuelve a ejecutar",
    "problem:matter-not-migrated": "No se trajo el asunto del registro de horas",
    "problem:professional-not-migrated": "No se trajo el profesional del registro de horas",
    "problem:billed-as-professional-not-migrated": "No se trajo el profesional facturado del registro de horas",
    "problem:activity-type-not-migrated": "No se trajo el tipo de actividad del registro de horas",
    "problem:settings-changed-during-run": "La configuración cambió durante la precarga: ejecútala de nuevo",
    "problem:settings-invalid": "Una configuración del sistema anterior no se pudo traer",
    "problem:holiday-invalid-date": "Feriado con una fecha inexistente: corrígelo en el sistema anterior",
    "problem:holiday-office-not-found":
      "Feriado de una oficina que no se trajo: vuelve a ejecutar después de las listas de referencia",
    "problem:subarea-without-area": "Subárea sin área de práctica: corrígela en el sistema anterior",
    "problem:client-not-found": "Cliente de tiempo complementario no encontrado",
    "problem:matter-not-found": "Asunto de vacaciones no encontrado",
    "problem:vacation-matter-not-of-client": "El asunto de vacaciones no es del cliente de tiempo complementario",
    "problem:invalid-setting": "Valor de configuración no válido",
    "problem:unknown-setting": "Configuración desconocida",
    "problem:out-of-range": "Valor de configuración fuera de rango",
    "problem:missing-date": "Registro de horas sin fecha",
    "problem:missing-start-date": "Sin fecha de ingreso",
    "problem:temporary-code": "Código provisorio (nunca sincronizado)",
    "problem:person-not-migrated": "No se trajo la persona del cliente",
    "problem:client-not-migrated": "No se trajo el cliente del asunto",
    "problem:missing-open-date": "Sin fecha de apertura",
    "problem:missing-close-date": "Cerrado sin fecha de cierre",
    "problem:unsupported-column-type": "Columna de un tipo que el archivo aún no lee",
    "problem:archive-count-mismatch": "Las filas guardadas no coinciden con las leídas",
    "problem:instalment-without-due-date": "Cuota sin fecha de vencimiento: corrígela en el sistema anterior",
    "problem:instalment-matter-ambiguous": "Cuota de un asunto de SISJURI que corresponde a más de un asunto",
    "problem:instalment-without-arrangement": "Cuota de un asunto sin acuerdo de facturación para sus honorarios",
    "problem:instalment-without-matter": "Cuota sin asunto traído (de una regla o de un asunto de SISJURI)",
    "problem:instalment-rule-not-migrated": "Cuota de una regla que no se trajo",
    "problem:open-legacy-draft-invoice":
      "Borrador enviado al cliente y aún no facturado ni cancelado: factúralo o cancélalo en el sistema anterior",
    dataIssues: "Pendientes de registro",
    dataIssuesIntro:
      "Registros traídos con datos para revisar. Para cada tipo, el estudio decide si los corrige antes o después del paso a producción.",
    atRun: "En esta ejecución",
    openNow: "Abiertos ahora",
    viewIssues: "Ver pendientes",
    noDataIssues: "No hay pendientes de registro en esta ejecución.",
    divergences: "Divergencias intencionales",
    divergencesIntro:
      "Diferencias aprobadas entre el comportamiento del sistema anterior y el de LegalDesk que afectan los datos de este estudio.",
    noDivergences: "No hay divergencias intencionales en esta ejecución.",
    decidedIn: "Decisión: {reference}",
    notCatalogued: "Sin explicación registrada: habla con el equipo de migración.",
    "divergence:initials-taken": "Sigla del profesional ya usada",
    "decision:spec:rates-and-valuation": "especificación de tarifarios, excepciones y valorización",
    "decision:adr-0041":
      "decisión de arquitectura ADR-0041 (valorización a partir de los datos, con detalle del cálculo)",
    "decision:adr-0039": "decisión de arquitectura ADR-0039 (excepciones de tarifa por mes, heredadas)",
    "divergence:rates-source-missing": "Sin tarifarios de SISJURI",
    "divergence:rates-source-missing.help":
      "La base no tiene los tarifarios de SISJURI; los tarifarios, tarifas de los asuntos y excepciones no se trajeron en esta ejecución.",
    "divergence:rate-row-unknown-reference": "Fila de tarifas sin registro correspondiente",
    "divergence:rate-row-unknown-reference.help":
      "La categoría, el profesional, el asunto o el tarifario de la fila no existe aquí; la fila queda en el archivo del sistema anterior.",
    "divergence:rate-row-ambiguous-matter": "Asunto ambiguo en una fila de tarifas",
    "divergence:rate-row-ambiguous-matter.help":
      "Más de un asunto tiene el mismo código de cliente y de asunto; la fila queda en el archivo hasta identificar el asunto.",
    "divergence:valuation-rounding-raw": "Valores de las horas sin redondear",
    "divergence:valuation-rounding-raw.help":
      "SISJURI guardaba el valor de cada registro sin redondear; el estudio empieza así y puede cambiarlo en Configuración.",
    "divergence:valuation-rounding": "Diferencia solo de redondeo",
    "divergence:valuation-rounding.help":
      "La tarifa es la misma; el valor del registro difiere en menos de un centavo, por la regla única de redondeo.",
    "divergence:valuation-legacy-zero": "Valor cero en el sistema anterior",
    "divergence:valuation-legacy-zero.help":
      "SISJURI dejaba el registro en cero cuando no encontraba la tarifa; aquí se calcula.",
    "divergence:valuation-personal-rate-category": "Tarifa propia en otra categoría",
    "divergence:valuation-personal-rate-category.help":
      "La fila del profesional en el tarifario tenía otra categoría; aquí vale la categoría del período del profesional en el mes.",
    "divergence:valuation-legacy-code-shared": "Código de registro repetido en el sistema anterior",
    "divergence:valuation-legacy-code-shared.help":
      "Dos registros de LegalDesk 12 tienen el mismo código, y el valor de SISJURI puede ser de cualquiera de ellos: no se compara ni se usa; vale el calculado aquí.",
    "divergence:valuation-billed-kept": "Registro facturado mantiene su valor",
    "divergence:valuation-billed-kept.help":
      "El registro ya fue facturado: mantiene el valor del sistema anterior; el valor calculado aquí es informativo.",
    "entity:rate-table": "Tarifarios",
    "entity:rate-table-version": "Vigencias de los tarifarios",
    "entity:rate-rule": "Excepciones de tarifa",
    "entity:matter-rate-terms": "Tarifas de los asuntos",
    "entity:valuation-parity": "Control del valor de las horas",
    "entity:prebill-parity": "Control de las prefacturas",
    "decision:adr-0055": "decisión de arquitectura ADR-0055 (prefacturas con una única función de montos)",
    "divergence:prebill-payor-cent": "Un centavo entre pagadores",
    "divergence:prebill-payor-cent.help":
      "SISJURI redondeaba la parte de cada pagador por separado, y las facturas podían sumar un centavo más o menos que la prefactura. Aquí las partes siempre suman el total: el centavo sobrante va a la parte mayor.",
    "divergence:prebill-legacy-value-typed": "Honorarios digitados al facturar",
    "divergence:prebill-legacy-value-typed.help":
      "Los honorarios se digitaron en la cola de impresión del sistema anterior. El monto calculado aquí es igual al que SISJURI había calculado antes de digitarlo.",
    "divergence:prebill-terms-changed": "El descuento estándar cambió después",
    "divergence:prebill-terms-changed.help":
      "El descuento de la prefactura corresponde a un porcentaje distinto del descuento estándar actual del asunto: el descuento cambió después y SISJURI no guardaba su historial. Revisa el descuento del asunto en el acuerdo de facturación.",
    "divergence:prebill-valuation-explained": "Diferencias solo en el valor de las horas",
    "divergence:prebill-valuation-explained.help":
      "Toda la diferencia viene de registros de tiempo cuyo valor ya explicó el control del valor de las horas (redondeo, un cero en el sistema anterior, una tarifa propia o un registro facturado). La cuenta de la prefactura es la misma.",
    "divergence:prebill-rate-typed-on-invoice": "Tipo de cambio de la factura distinto del migrado",
    "divergence:prebill-rate-typed-on-invoice.help":
      "La factura indicada se emitió en SISJURI con un tipo de cambio distinto del migrado del día anterior a la prefactura (SISJURI permite cambiarlo en la cola de impresión). La comparación usó el tipo de la factura.",
    "divergence:prebill-correction-not-applied": "Cuota sin la actualización que calcula el acuerdo",
    "divergence:prebill-correction-not-applied.help":
      "SISJURI facturó la cuota por su importe base o por un importe actualizado antiguo, porque nadie la actualizó. LegalDesk la actualiza solo según las condiciones del fijo: revisa ambos importes antes de la migración final.",
    "divergence:prebill-correction-missing-month": "Actualización con un mes sin índice",
    "divergence:prebill-correction-missing-month.help":
      "Falta el índice de un mes que la actualización de la cuota necesita. SISJURI contaba ese mes como 0%; LegalDesk no genera la prefactura hasta que se ingrese el índice.",
    "divergence:prebill-cap-per-caso": "Tope repartido de otra forma entre los asuntos",
    "divergence:prebill-cap-per-caso.help":
      "La prefactura (al lado) tenía tope en más de un asunto. SISJURI aplicaba el tope a los honorarios de cada asunto; aquí el mismo total cortado o usado del saldo se reparte entre los asuntos por los honorarios de cada uno. El total de la prefactura es el mismo.",
    "divergence:initials-taken.help":
      "La sigla del profesional ya estaba en uso en LegalDesk (por un profesional registrado antes del paso a producción, o por otra sigla que solo difiere en mayúsculas y minúsculas). Como la sigla es única, recibió un sufijo, por ejemplo ABC~2.",
    "divergence:daily-hour-limit-not-positive": "Límite de horas por día en cero",
    "divergence:daily-hour-limit-not-positive.help":
      "La categoría tenía un límite de horas por día igual a cero (o negativo), que rechazaría cualquier registro. Se trajo sin límite; el administrador puede ingresar el límite correcto en Categorías.",
    "divergence:daily-hour-limit-over-24h": "Límite de horas por día mayor que 24 horas",
    "divergence:daily-hour-limit-over-24h.help":
      "La categoría tenía un límite de horas por día mayor que 24 horas. Ningún día tiene más de 24 horas, así que se trajo como 24 horas, con el mismo efecto.",
    "divergence:instalment-lead-days-not-mapped": "Anticipación de las cuotas no traída",
    "divergence:instalment-lead-days-not-mapped.help":
      "La preferencia de días de anticipación al vencimiento no era un número entero de 0 a 365. Rige el valor por defecto, 0 días; el administrador puede cambiarla en Configuración › Honorario fijo.",
    "divergence:client-lead-days-not-migrated": "Anticipación de un cliente no traída",
    "divergence:client-lead-days-not-migrated.help":
      "SISJURI tenía días de anticipación propios para un cliente que no se trajo, o con un valor fuera de 0 a 365. Ese cliente usa la anticipación del estudio hasta que alguien la complete en la ficha del cliente.",
    "divergence:client-code-ambiguous": "Código de cliente ambiguo",
    "divergence:client-code-ambiguous.help":
      "Un código de cliente de SISJURI (al lado) corresponde a dos clientes de LegalDesk 12 con códigos distintos (por ejemplo 0102 y 102). Ninguno recibió su anticipación propia: revisa cuál es el cliente correcto y complétala en su ficha.",
    "divergence:client-lead-days-conflict": "Anticipación de cliente en conflicto",
    "divergence:client-lead-days-conflict.help":
      "Un cliente de LegalDesk corresponde a dos códigos de cliente de SISJURI (al lado) con anticipaciones propias distintas. No se eligió ninguna: el cliente usa la anticipación del estudio hasta que alguien la complete en la ficha del cliente.",
    "entity:billing-cap": "Topes de SISJURI (consumido y saldo)",
    "divergence:correction-stale-legacy": "Importe actualizado de SISJURI distinto del calculado",
    "divergence:correction-stale-legacy.help":
      "El asunto indicado tenía un importe actualizado guardado en SISJURI distinto del que da la actualización del fijo en la fecha que usaba SISJURI (el fin de la última cuota pendiente o, si no, el fin del período de referencia): no se actualizó, o se digitó. LegalDesk calcula la actualización solo en cada prefactura; revisa los índices y el contrato antes de la migración final.",
    "divergence:cap-consumed-rate-missing": "Factura sin tipo de cambio propio fuera del consumido",
    "divergence:cap-consumed-rate-missing.help":
      "Una factura en otra moneda que la del tope no tenía tipo de cambio propio (oficina y factura al lado). Quedó fuera del monto consumido del tope; revisa el saldo del tope en el acuerdo de facturación.",
    "divergence:cap-shared-by-group": "Un tope para el grupo de asuntos",
    "divergence:cap-shared-by-group.help":
      "Más de un asunto del grupo tenía tope en SISJURI, que controlaba cada asunto por separado. Aquí el grupo tiene un solo tope, que suma lo consumido por todos; revisa el monto del tope en el acuerdo.",
    "divergence:invoice-cap-balance-orphaned": "Saldo de tope por factura sin tope",
    "divergence:invoice-cap-balance-orphaned.help":
      "El asunto (al lado) tenía saldo de facturas anteriores en SISJURI, pero ya no tiene tope por factura, así que SISJURI ya no lo usaba. El saldo no se trajo.",
    "divergence:cap-threshold": "Tope con menos de 1,00 restante",
    "divergence:cap-threshold.help":
      "Al tope general del acuerdo (al lado) le quedaba más de 0,00 y hasta 1,00. SISJURI lo trataba como tope agotado; aquí la próxima prefactura todavía factura ese resto.",
    "divergence:invoice-cap-per-caso": "Un tope por factura para el grupo de asuntos",
    "divergence:invoice-cap-per-caso.help":
      "Más de un asunto del acuerdo (al lado) tenía tope por factura en SISJURI, que lo aplicaba a los honorarios de cada asunto. Aquí el tope vale para la prefactura del acuerdo entero; revisa el tope en el acuerdo.",
    "divergence:invoice-cap-multipayer-draw": "Saldo de tope de un grupo con varios pagadores",
    "divergence:invoice-cap-multipayer-draw.help":
      "El asunto (al lado) tiene tope por factura y es parte de un grupo de tope con varios pagadores. SISJURI usaba el saldo de facturas anteriores solo en facturas de un pagador; aquí se usa en cada prefactura y se divide entre los pagadores.",
    "decision:spec:billing-methods-m3": "especificación de mixto, valor mínimo y topes",
    "decision:spec:prebill-emission": "especificación de emisión de prefacturas",
    "decision:spec:invoices": "especificación de borradores y facturas",
    "decision:spec:billing-arrangements": "especificación de acuerdos de facturación",
    "divergence:billing-increment-not-mapped": "Unidad de tiempo no traída",
    "divergence:billing-increment-not-mapped.help":
      "La preferencia de minutos de la UT no era un número entero de 1 a 60. Vale la unidad predeterminada, 10 minutos; el administrador puede cambiarla en Configuración.",
    "divergence:complementary-time-client-not-migrated": "Cliente de tiempo complementario no encontrado",
    "divergence:complementary-time-client-not-migrated.help":
      "El cliente de la preferencia de tiempo complementario no se trajo. Ningún asunto acepta fechas futuras hasta que el administrador elija el cliente en Configuración.",
    "divergence:vacation-matter-not-mapped": "Asunto de vacaciones no traído",
    "divergence:vacation-matter-not-mapped.help":
      "El asunto de vacaciones no se trajo o no es un asunto del cliente de tiempo complementario. El administrador puede elegirlo en Configuración.",
    "divergence:holiday-same-day": "Feriado repetido el mismo día",
    "divergence:holiday-same-day.help":
      "Había otro feriado el mismo día para el mismo alcance (todo el estudio o la misma oficina). LegalDesk guarda un feriado por día en cada alcance; este registro queda en el archivo del sistema anterior.",
    "divergence:holiday-office-of-month": "Feriados de la oficina del mes",
    "divergence:holiday-office-of-month.help":
      "Los días de un profesional cuentan los feriados de la oficina en la que estaba ese mes, no los de su oficina actual, como hacía el cierre del sistema anterior. Un profesional trasladado mantiene el calendario de los meses ya trabajados.",
    "divergence:holiday-no-office-tenant": "Profesional sin oficina",
    "divergence:holiday-no-office-tenant.help":
      "Un profesional sin oficina ese mes usa los feriados de todo el estudio y los nacionales. El sistema anterior rechazaba el registro.",
    "divergence:holiday-yearly-counted": "Los feriados anuales y de todo el estudio cuentan siempre",
    "divergence:holiday-yearly-counted.help":
      "Los feriados que se repiten cada año y los de todo el estudio cuentan en todos los días hábiles, incluida la meta de horas. Algunos informes del sistema anterior contaban solo los feriados de una fecha o solo los de la oficina.",
    "divergence:holiday-type-mismatch": "Tipo del feriado distinto del año",
    "divergence:holiday-type-mismatch.help":
      "El tipo (fijo o variable) no coincidía con el año del feriado. Se mantuvo el año, como lo leía el sistema anterior: sin año, el feriado se repite cada año.",
    "divergence:holiday-hours-invalid": "Horas del feriado inválidas",
    "divergence:holiday-hours-invalid.help":
      "La cantidad de horas no estaba entre 0 y 24. El feriado quedó como día completo.",
    "divergence:holiday-code-repeated": "Código de feriado repetido",
    "divergence:holiday-code-repeated.help": "Otro feriado ya tenía este código de integración; este quedó sin código.",
    "divergence:holiday-dated-on-yearly-day": "Feriado de una sola fecha en el día de un feriado anual",
    "divergence:holiday-dated-on-yearly-day.help":
      "El sistema anterior tenía un feriado de una sola fecha en el mismo día y mes que un feriado que se repite cada año. Se mantuvieron ambos como estaban; el de una sola fecha no cambia nada y puede eliminarse en Feriados del estudio, si el día no está en un período cerrado.",
    "decision:adr-0042": "decisión de arquitectura ADR-0042 (cierre de horas y días hábiles)",
    "decision:adr-0054": "decisión de arquitectura ADR-0054 (feriados por alcance y calendario de cada oficina)",
    "divergence:currency-is-index": "Índice registrado como moneda",
    "divergence:currency-is-index.help":
      "En el sistema anterior este registro de moneda era un índice (tipo I) y ningún índice de reajuste tiene su código. No se convierte en moneda; los tipos de cambio que lo usan conservan su código.",
    "divergence:currency-iso-shared": "Moneda con código ISO repetido",
    "divergence:currency-iso-shared.help":
      "Otra moneda del sistema anterior ya quedó con este código ISO. Esta se creó con su código anterior y el mismo ISO; desactiva la que no uses.",
    "divergence:exchange-rate-duplicate": "Tipo de cambio repetido en otra tabla",
    "divergence:exchange-rate-duplicate.help":
      "Dos tablas de conversión del mismo par tenían el mismo tipo de cambio ese día. Se trajo una vez.",
    "divergence:exchange-rate-unit-not-currency": "Tipo de cambio de una unidad que no es moneda",
    "divergence:exchange-rate-unit-not-currency.help":
      "Una tabla de conversión usa un código que no es moneda (por ejemplo, un índice). Sus tipos de cambio se trajeron con ese código, para el reajuste por tabla de conversión.",
    "divergence:exchange-rate-lookback": "Tipo de cambio del día hábil anterior",
    "divergence:exchange-rate-lookback.help":
      "Si el día anterior a la fecha de referencia no tiene tipo de cambio (fin de semana, feriado), vale el más reciente de los días hábiles anteriores, hasta el límite de la configuración. El sistema anterior exigía el del día anterior exacto.",
    "divergence:index-value-same-month": "Dos valores del índice en el mismo mes",
    "divergence:index-value-same-month.help":
      "El índice tenía valores en dos días del mismo mes. Vale el del primer día; el otro queda en el archivo del sistema anterior.",
    "decision:spec:billing-methods-m3b":
      "especificación de honorarios de éxito, reajuste por inflación y conversión de moneda",
    "divergence:correction-index-conflict": "Valores del índice en el mismo mes combinados",
    "divergence:correction-index-conflict.help":
      "El índice mensual tenía valores en más de un día del mismo mes. El sistema anterior los aplicaba todos, uno sobre otro; el mes quedó con el valor equivalente, con un pendiente informativo que muestra los originales.",
    "divergence:correction-index-kept-first": "Dos niveles del índice en el mismo mes",
    "divergence:correction-index-kept-first.help":
      "El índice acumulado tenía valores distintos en dos días del mismo mes. Vale el del primer día, con un pendiente que muestra ambos.",
    "problem:currency-code-taken": "Dos monedas con el mismo código",
    "problem:exchange-rate-same-currency": "Tabla de conversión de una moneda a sí misma",
    "problem:index-code-taken": "Dos índices con el mismo código",
    "decision:adr-0036": "decisión de arquitectura ADR-0036 (perfiles y permisos)",
    "decision:adr-0043": "decisión de arquitectura ADR-0043 (grupos de trabajo)",
    "decision:adr-0053": "decisión de arquitectura ADR-0053 (tiempo trabajado y tiempo facturable)",
    "divergence:work-group-member-rights-purpose": "Derechos sobre los integrantes solo en los usos del grupo",
    "divergence:work-group-member-rights-purpose.help":
      "En el sistema anterior, los responsables de este grupo podían registrar, modificar o eliminar las horas y gastos de los integrantes aunque el grupo no se usara para horas ni gastos. En LegalDesk, los derechos valen solo en las áreas marcadas en el grupo. Si el estudio quiere mantener ese acceso, marca Registro de horas o Gastos en el grupo.",
    "divergence:work-group-member-rights-expenses-only": "El grupo de gastos ya no da acceso a las horas",
    "divergence:work-group-member-rights-expenses-only.help":
      "En el sistema anterior, los responsables de este grupo de gastos también podían registrar, modificar o eliminar las horas de los integrantes. En LegalDesk, un grupo solo de gastos no da acceso a las horas. Si el estudio quiere mantener ese acceso, marca Registro de horas en el grupo.",
    "divergence:work-group-duplicate-member": "Profesional repetido en el grupo",
    "divergence:work-group-duplicate-member.help":
      "El mismo profesional aparecía más de una vez con la misma función en este grupo en el sistema anterior. Quedó una sola vez en esa función. Quien era responsable e integrante mantiene las dos funciones.",
    "divergence:work-group-mutual-approval": "Profesionales que aprueban las horas del otro",
    "divergence:work-group-mutual-approval.help":
      "En este grupo, dos profesionales pueden aprobar las horas del otro: ambos son responsables e integrantes, o los responsables ven y modifican las horas entre sí. El sistema anterior lo permitía y se mantuvo. Revisa que sea lo que el estudio quiere.",
    "divergence:work-group-leader-cannot-approve": "Responsables que no pueden aprobar horas",
    "divergence:work-group-leader-cannot-approve.help":
      "Un responsable de este grupo de horas no tiene un perfil que le permita aprobar o rechazar horas (por ejemplo, solo tiene Advogado o aún no tiene usuario). Liderar el grupo dice de quién son las horas; el perfil dice qué puede hacer. Verá las horas del equipo, pero no las aprobará. Para que apruebe, dale un perfil como Coordenador en Administración › Perfiles.",
    "divergence:work-group-leader-cannot-edit-team": "Responsables que no pueden corregir las horas del equipo",
    "divergence:work-group-leader-cannot-edit-team.help":
      "El grupo da a los responsables derechos sobre las horas de los integrantes, pero un responsable no tiene un perfil con el permiso Registrar y modificar las horas del equipo. Verá las horas, pero no las registrará ni corregirá. Dale un perfil como Coordenador o Secretariado, o marca el permiso en su perfil.",
    "divergence:work-group-leader-cannot-unlock": "Responsables que no pueden desbloquear días del equipo",
    "divergence:work-group-leader-cannot-unlock.help":
      "El grupo da a los responsables el derecho de modificar las horas de los integrantes, pero un responsable no tiene un perfil con el permiso Desbloquear períodos cerrados de los integrantes del equipo. No reabrirá días cerrados del equipo. Dale un perfil como Coordenador, o marca el permiso en su perfil.",
    "divergence:work-group-leader-default-profile": "Responsables solo con el perfil predeterminado",
    "divergence:work-group-leader-default-profile.help":
      "Un responsable de este grupo aún no recibió ningún perfil y actúa con el perfil predeterminado (Advogado, entre los perfiles que vienen listos), que no aprueba ni corrige horas del equipo. En Administración › Perfiles › Usuarios, dale el perfil que corresponde a lo que hace en el estudio.",
    "divergence:billable-time-shown-to-timekeepers": "Tiempo facturable visible para quien registra horas",
    "divergence:billable-time-shown-to-timekeepers.help":
      "En el sistema anterior, todos los que registraban horas veían el tiempo facturable de sus propios registros. Aquí es un permiso de cada perfil: en Administración › Perfiles, marca Ver el tiempo facturable de tus propias horas en los perfiles que deban verlo.",
    "divergence:work-group-deleted-in-source": "Grupo eliminado en el sistema anterior",
    "divergence:work-group-deleted-in-source.help":
      "Este grupo vino en una carga anterior, pero el sistema anterior ya no lo tiene. Se inactivó (no se eliminó) y deja de dar derechos; su historial se conserva.",
    "divergence:work-group-no-purpose": "Grupo sin uso",
    "divergence:work-group-no-purpose.help":
      "El grupo solo tenía indicadores que el sistema anterior no usaba (oportunidades, asuntos jurídicos). Se trajo sin uso y no da ningún derecho; marca para qué sirve o inactívalo.",
    "divergence:cutoff-not-mapped": "Cierre de horas no traído",
    "divergence:cutoff-not-mapped.help":
      "Una preferencia de período de cierre tenía un valor con un formato inesperado (por ejemplo, una tolerancia distinta de días/hh:mm, o más de 30 días hábiles). Ese tipo de cierre quedó desactivado; un administrador puede configurarlo en Configuración.",
    "divergence:cutoff-incomplete-days-later": "Bloqueo por días incompletos aún no aplicado",
    "divergence:cutoff-incomplete-days-later.help":
      "El sistema anterior bloqueaba los registros mientras hubiera días hábiles cerrados con menos horas de las esperadas. LegalDesk todavía no tiene ese bloqueo: vale solo el cierre móvil. Mientras tanto, sigue las horas faltantes.",
    "divergence:approval-not-cutoff": "Aprobación fuera del cierre",
    "divergence:approval-not-cutoff.help":
      "Aprobar, rechazar y deshacer la aprobación de horas ya no dependen del cierre de horas: el revisor puede revisar registros de períodos cerrados, porque la aprobación no cambia lo registrado.",
    "divergence:justified-rejection-pending": "Rechazo justificado pendiente de decisión",
    "divergence:justified-rejection-pending.help":
      "En el sistema anterior, el profesional respondió al rechazo de este registro con una justificación y el revisor aún no había decidido. En LegalDesk, responder a un rechazo es reenviar el registro: llega pendiente, con la justificación como respuesta, y el revisor lo aprueba o lo rechaza de nuevo en Aprobación de horas (filtro Con respuesta).",
    "divergence:entry-owned-by-platform": "Registro ya en una prefactura de LegalDesk",
    "divergence:entry-owned-by-platform.help":
      "Este registro de horas está en una prefactura generada en LegalDesk, o una factura de LegalDesk ya lo facturó, pero cambió en el sistema anterior después de la carga. LegalDesk mantiene el registro como está, porque la prefactura o la factura ya lo usa. Si el cambio debe valer, hazlo en LegalDesk: en la revisión de la prefactura o, si hace falta, con Cancelar y generar de nuevo.",
    "divergence:approval-route-unknown": "Aprobado también como revisado por asunto",
    "divergence:approval-route-unknown.help":
      "En el sistema anterior, la aprobación de horas y la revisión por asunto grababan el mismo estado, sin decir qué pantalla aprobó. En LegalDesk son dos revisiones independientes; los registros aprobados se trajeron aprobados y revisados por asunto, tan bloqueados como estaban.",
    "divergence:billable-time-explicit": "El tiempo facturable queda definido",
    "divergence:billable-time-explicit.help":
      "En el sistema anterior, el tiempo facturable volvía a seguir el tiempo trabajado cuando el revisor escribía el mismo valor. En LegalDesk, el tiempo facturable que define un revisor queda definido hasta que elige volver a seguir el tiempo trabajado; los registros con ambos tiempos iguales se trajeron siguiendo el tiempo trabajado.",
    "divergence:self-approval": "Revisión de las propias horas",
    "divergence:self-approval.help":
      "En el sistema anterior, este registro fue rechazado por su propio profesional. El rechazo se trajo tal cual, pero en LegalDesk nadie revisa sus propias horas sin el permiso para aprobar las horas de cualquier profesional.",
    "divergence:cutoff-monthly-grace": "Días para corregir rechazados también con el cierre mensual",
    "divergence:cutoff-monthly-grace.help":
      "El sistema anterior no daba plazo para corregir registros rechazados cuando el cierre era mensual. En LegalDesk, el plazo vale para todos los tipos de cierre.",
    "divergence:rejected-grace-off": "Días para corregir rechazados",
    "divergence:rejected-grace-off.help":
      "El sistema anterior no tenía plazo para corregir registros rechazados en un período cerrado. En LegalDesk quedó en 0: el profesional los corrige hasta el fin del día del rechazo. Un administrador puede aumentarlo en Configuración.",
    "decision:adr-0049": "decisión de arquitectura ADR-0049 (numeración de clientes y asuntos)",
    "divergence:matter-code-collision": "Numeración única con números repetidos",
    "divergence:matter-code-collision.help":
      "El sistema anterior numeraba los asuntos para todo el estudio, pero asuntos de clientes distintos tienen el mismo número. La numeración quedó por cliente; el administrador puede cambiarla en Configuración › Numeración.",
    "divergence:client-number-blocks": "Códigos de cliente en bloques por grupo",
    "divergence:client-number-blocks.help":
      "SISJURI daba a los clientes códigos en bloques por grupo económico. Los códigos migrados se mantienen; los clientes nuevos reciben el siguiente código de la secuencia.",
    "divergence:numbering-ceiling": "Numeración con límite en SISJURI",
    "divergence:numbering-ceiling.help":
      "SISJURI generaba el siguiente número por debajo de un límite, dejando números reservados por encima. LegalDesk no tiene límite: la secuencia sigue después del mayor número migrado, y los números reservados se pueden escribir.",
    "divergence:numbering-custom-filter": "Filtro propio en la numeración de SISJURI",
    "divergence:numbering-custom-filter.help":
      "SISJURI usaba una condición propia del estudio para calcular el siguiente número de asunto. LegalDesk no la ejecuta: la secuencia sigue después del mayor número migrado. Revisa la numeración con el administrador.",
    "problem:sisjuri-preferences-unreadable": "No se pudieron leer las preferencias de SISJURI (SSJR.CAD_PREFERENCIA)",
    "decision:adr-0044": "decisión de arquitectura ADR-0044 (configuración del registro de horas)",
    "divergence:branch-code": "Código del cliente con la sucursal",
    "divergence:branch-code.help":
      "En el sistema anterior, un mismo código de cliente podía tener más de una sucursal (loja). En LegalDesk el código del cliente es único, así que estos clientes recibieron el código seguido de la sucursal (por ejemplo, 100-01 y 100-02).",
    "divergence:tariffed-block-dropped": "Bloqueo de cargos tabulados",
    "divergence:tariffed-block-dropped.help":
      "LegalDesk aún no tiene el bloqueo de cargos tabulados (tabelado) del asunto. Estos asuntos se trajeron sin ese bloqueo; el dato original queda guardado en el archivo del sistema anterior.",
    "divergence:table-not-in-this-database": "Tabla que esta instalación no tiene",
    "divergence:table-not-in-this-database.help":
      "Una tabla que LegalDesk asume no existe en la base de datos de este estudio (por ejemplo, tablas de SISJURI en una instalación solo de LegalDesk). No hay datos que traer de ella.",
    acceptance: "Aceptación del informe",
    acceptanceIntro:
      "Al aceptar, declaras que revisaste este informe en nombre del estudio. La aceptación queda registrada con tu usuario, la fecha y la hora, y no se puede cambiar.",
    acceptedBy: "Aceptado por {name} el {date}",
    acceptedByRole: "Aceptado por {name} ({role}) el {date}",
    acceptedUser: "Usuario: {user}",
    note: "Observación",
    signerName: "Tu nombre completo",
    signerRole: "Cargo",
    confirmAcceptance: "Revisé este informe y lo acepto en nombre del estudio.",
    accept: "Aceptar informe",
    accepting: "Registrando…",
    acceptedMessage: "Informe aceptado. La aceptación queda registrada en esta ejecución.",
    acceptFailed: "No se pudo registrar la aceptación: {message}",
    "blocked:already-accepted": "Este informe ya fue aceptado.",
    "blocked:readiness-scan":
      "Un análisis de preparación no se acepta: el estudio acepta el informe de la precarga o del delta.",
    "blocked:not-a-migration": "Esta ejecución no trajo registros, así que no hay informe que aceptar.",
    "blocked:unfinished": "Esta ejecución no terminó.",
    "blocked:not-ready":
      "Hay registros que quedaron atrás. Corrígelos en el sistema anterior; el equipo de migración ejecuta de nuevo y el nuevo informe se puede aceptar.",
    "blocked:newer-run": "Hay una ejecución más reciente: acepta ese informe.",
    signature: "Firma",
    signatureDate: "Fecha",
    history: "Ejecuciones",
    historyIntro: "Todas las ejecuciones quedan registradas.",
    view: "Ver",
    viewing: "Mostrando",
    accepted: "Aceptado",
    notAccepted: "—",
  },
});

export type MigrationReportMessages = (typeof migrationReportMessages)["pt-BR"];

/** A message by computed key (e.g. `kind:pre-load`), or the fallback when this screen doesn't know the key yet. */
export function lookup(m: MigrationReportMessages, key: string, fallback = key): string {
  return (m as Record<string, string>)[key] ?? fallback;
}
