import { defineMessages } from "@/i18n/locale";

/**
 * Data Issues (glossary; ADR-0028): pt-BR "Pendências de cadastro", en "Data issues", es "Pendientes de registro".
 * Each code has a short label and what the User should do; the codes come from docs/specs/migration-clients-matters.md.
 */
export const dataIssueMessages = defineMessages({
  "pt-BR": {
    mergeRecords: "Unificar cadastros",
    title: "Pendências de cadastro",
    intro:
      "Registros trazidos do sistema anterior com dados a revisar. Corrija o registro — a pendência se resolve ao salvar — ou aceite-o como está, informando o motivo.",
    export: "Exportar",
    exportFailed: "Não foi possível exportar agora. Tente novamente em instantes.",
    byType: "Por tipo",
    entity: "Cadastro",
    code: "Pendência",
    record: "Registro",
    legacyId: "ID no sistema anterior",
    legacyValue: "Valor no sistema anterior",
    since: "Desde",
    status: "Situação",
    open: "Em aberto",
    resolved: "Resolvida",
    accepted: "Aceita",
    openRecord: "Abrir registro",
    accept: "Aceitar como está",
    acceptOnlyOpen: "Somente pendências em aberto podem ser aceitas.",
    noLink: "Este registro não tem tela própria.",
    reason: "motivo",
    confirm: "Confirmar",
    cancel: "Cancelar",
    acceptedMessage: "Pendência aceita. Ela continua no histórico, com o motivo.",
    acceptFailed: "Não foi possível aceitar a pendência: {message}",
    emptyTitle: "Nenhuma pendência de cadastro",
    emptyBody: "Quando houver dados migrados a revisar, eles aparecem aqui.",
    noticeTitle: "{count} pendência(s) de cadastro",
    noticeIntro:
      "Este registro veio do sistema anterior com dados a revisar. Ao corrigir e salvar, as pendências se resolvem.",
    issuesCount: "{count} pendência(s)",
    withIssues: "Com pendências",
    issuesFilter: "Pendências",
    person: "Pessoa",
    client: "Cliente",
    matter: "Caso",
    office: "Unidade do escritório",
    "office-municipality-not-found": "Unidade sem município",
    "office-municipality-not-found.help":
      "A cidade da unidade no sistema anterior não corresponde a nenhum município do IBGE, então a unidade ficou sem município. Em Tabelas de apoio, edite a unidade, escolha o município e salve.",
    "office-country-unknown": "País da unidade não reconhecido",
    "office-country-unknown.help":
      "O país da unidade no sistema anterior não é um país conhecido, então ela ficou no Brasil. Em Tabelas de apoio, confira o país da unidade e salve.",
    "invalid-tax-id": "CPF/CNPJ inválido",
    "invalid-tax-id.help": "O CPF/CNPJ do sistema anterior não é válido e ficou em branco. Informe o correto e salve.",
    "missing-tax-id": "Sem CPF/CNPJ",
    "missing-tax-id.help": "O sistema anterior não tinha CPF/CNPJ para esta pessoa. Informe-o e salve.",
    "missing-name": "Sem nome",
    "missing-name.help": "O nome ficou como “(sem nome)”. Informe o nome e salve.",
    truncated: "Texto cortado",
    "truncated.help": "Um texto era maior que o permitido e foi cortado. Confira o valor original e salve.",
    "invalid-email": "E-mail inválido",
    "invalid-email.help": "O e-mail do sistema anterior não é válido e ficou em branco. Informe o correto e salve.",
    "unknown-country": "País não reconhecido",
    "unknown-country.help": "O país de um endereço não foi reconhecido e ficou como Brasil. Confira e salve.",
    "unknown-municipality": "Município não reconhecido",
    "unknown-municipality.help":
      "A cidade de um endereço brasileiro não corresponde a nenhum município do IBGE e ficou como texto. Escolha o município na lista e salve.",
    "address-without-street": "Endereço sem logradouro",
    "address-without-street.help":
      "Um endereço sem logradouro não foi trazido. Cadastre-o de novo, se ainda for usado, e salve.",
    "main-address-not-found": "Endereço principal não encontrado",
    "main-address-not-found.help":
      "O endereço principal indicado no sistema anterior não foi encontrado; o primeiro endereço ficou como principal. Confira e salve.",
    "possible-duplicate": "Possível duplicidade",
    "possible-duplicate.help":
      "Outra pessoa tem o mesmo CPF/CNPJ. Se for a mesma, una os cadastros; se não for, corrija o CPF/CNPJ e salve.",
    "close-date-inferred": "Data de encerramento estimada",
    "close-date-inferred.help":
      "O sistema anterior não tinha a data de encerramento; ela foi estimada (pelo último caso encerrado ou pela última alteração, nunca antes da abertura). Para corrigir, reabra e encerre com a data certa.",
    "client-group-not-found": "Grupo econômico não encontrado",
    "client-group-not-found.help":
      "O grupo do sistema anterior não foi migrado; o campo ficou vazio. Escolha o grupo econômico e salve.",
    legacyCurrent: "atual",
    "office-missing": "Profissional sem unidade",
    "office-missing.help":
      "No sistema anterior este profissional não tinha unidade do escritório no cadastro atual ou em alguns meses do histórico (listados no valor anterior). Todo período precisa de uma: até lá, os dias desses meses contam só os feriados de todo o escritório e os nacionais. Edite o profissional, escolha a unidade e salve; para os meses passados, use Corrigir período no histórico de períodos. A pendência se resolve quando nenhum período fica sem unidade.",
    "practice-group-missing": "Profissional sem grupo jurídico",
    "practice-group-missing.help":
      "No sistema anterior este profissional não tinha grupo jurídico no cadastro atual ou em alguns meses do histórico (listados no valor anterior). Todo período precisa de um. Edite o profissional, escolha o grupo jurídico e salve; para os meses passados, use Corrigir período no histórico de períodos. A pendência se resolve quando nenhum período fica sem grupo.",
    "practice-group-not-found": "Grupo jurídico não encontrado",
    "practice-group-not-found.help":
      "O grupo jurídico do sistema anterior não foi migrado; o período ficou sem ele. Escolha o grupo jurídico e salve.",
    "firm-holiday": "Feriado do escritório",
    "holiday-hours-invalid": "Horas do feriado inválidas",
    "holiday-hours-invalid.help":
      "A quantidade de horas do feriado no sistema anterior não estava entre 0 e 24, então ele ficou como dia inteiro. Em Feriados do escritório, confira as horas sem expediente e salve.",
    "holiday-code-too-long": "Código do feriado longo demais",
    "holiday-code-too-long.help":
      "O código de integração do feriado no sistema anterior tinha mais de 50 caracteres e não foi trazido. Em Feriados do escritório, informe um código mais curto, se precisar, e salve.",
    currency: "Moeda",
    "exchange-rate": "Cotação",
    "correction-index": "Índice de correção",
    "currency-iso-unknown": "Moeda sem código ISO",
    "currency-iso-unknown.help":
      "A moeda do sistema anterior não tinha um código ISO reconhecível (como BRL ou USD). Ela foi criada com o código antigo e a cotação PTAX não é importada para ela. Informe o código ISO da moeda e salve; se ela não tiver um, aceite a pendência.",
    "exchange-rate-not-positive": "Cotação zero ou negativa",
    "exchange-rate-not-positive.help":
      "O sistema anterior tinha cotações zero ou negativas desta moeda (listadas no valor anterior). Elas não foram trazidas: nesses dias vale a cotação do dia útil anterior, ou a pré-fatura aponta a falta. Cadastre a cotação certa, se precisar, e aceite a pendência.",
    "exchange-rate-conflict": "Duas cotações no mesmo dia",
    "exchange-rate-conflict.help":
      "Duas tabelas de conversão do mesmo par tinham cotações diferentes neste dia. Ficou a da primeira tabela; a outra está no valor anterior. Se a outra era a certa, cadastre-a como cotação do escritório e aceite a pendência.",
    "exchange-rate-rounded": "Cotação arredondada",
    "exchange-rate-rounded.help":
      "A cotação tinha mais de 10 casas decimais e foi arredondada; a original está no valor anterior. Aceite a pendência se o arredondamento estiver certo.",
    "index-value-missing": "Mês sem valor do índice",
    "index-value-missing.help":
      "Estes meses não tinham valor no sistema anterior, que os lia como 0%. Aqui eles ficam em branco e a correção que precisa deles aponta a falta. Informe os valores dos meses e aceite a pendência.",
    "index-value-differs": "Valor diferente do Banco Central",
    "index-value-differs.help":
      "Nestes meses o valor do sistema anterior é diferente do publicado pelo Banco Central. Ficou o valor anterior, para que os valores já faturados continuem explicáveis. Confira e aceite a pendência, ou corrija o valor do mês.",
    "index-value-rounded": "Valor do índice arredondado",
    "index-value-out-of-range": "Valor do índice grande demais",
    "index-value-out-of-range.help":
      "O valor do sistema anterior tem mais de 18 dígitos antes da vírgula e não foi trazido; ele continua no arquivo do sistema anterior. Informe o valor certo do mês e aceite a pendência.",
    "correction-index-conflict": "Valores do mês combinados",
    "correction-index-conflict.help":
      "O sistema anterior tinha mais de um valor deste índice em dias do mesmo mês e aplicava todos, um sobre o outro. O mês ficou com o valor equivalente, para que a correção dê o mesmo resultado; os valores originais e o resultado estão no valor anterior. É só um aviso: confira e aceite a pendência.",
    "correction-index-kept-first": "Dois níveis do índice no mesmo mês",
    "correction-index-kept-first.help":
      "O sistema anterior tinha dois valores diferentes deste índice acumulado em dias do mesmo mês (os dois estão no valor anterior). Ficou o do primeiro dia. Confira qual vale e corrija o valor do mês, ou aceite a pendência.",
    "exchange-rate-out-of-range": "Cotação grande demais",
    "exchange-rate-out-of-range.help":
      "A cotação do sistema anterior tem mais de 18 dígitos antes da vírgula e não foi trazida; ela continua no arquivo do sistema anterior. Cadastre a cotação certa, se precisar, e aceite a pendência.",
    "index-value-rounded.help":
      "Estes valores tinham mais de 10 casas decimais e foram arredondados; os originais estão no valor anterior. Aceite a pendência se o arredondamento estiver certo.",
    "office-not-found": "Unidade não encontrada",
    "office-not-found.help":
      "A unidade do sistema anterior não foi migrada; o campo ficou vazio. Escolha a unidade e salve.",
    "practice-area-not-found": "Área jurídica não encontrada",
    "practice-area-not-found.help":
      "A área do sistema anterior não foi migrada; o campo ficou vazio. Escolha a área e salve.",
    "practice-subarea-not-found": "Subárea não encontrada",
    "practice-subarea-not-found.help":
      "A subárea do sistema anterior não foi migrada; o campo ficou vazio. Escolha a subárea e salve.",
    "responsible-partner-not-found": "Sócio responsável não encontrado",
    "responsible-partner-not-found.help":
      "O profissional do sistema anterior não foi migrado; o campo ficou vazio. Escolha o sócio responsável e salve.",
    "requesting-professional-not-found": "Solicitante não encontrado",
    "requesting-professional-not-found.help":
      "O profissional do sistema anterior não foi migrado; o campo ficou vazio. Escolha o solicitante e salve.",
    "originating-professional-not-found": "Originador não encontrado",
    "originating-professional-not-found.help":
      "O profissional do sistema anterior não foi migrado; o campo ficou vazio. Escolha o originador e salve.",
    "reviewer-not-found": "Revisor do caso não encontrado",
    "reviewer-not-found.help":
      "O profissional do sistema anterior não foi migrado; o campo ficou vazio. Escolha o revisor e salve.",
    "reviewer-not-migrated": "Outro revisor não encontrado",
    "reviewer-not-migrated.help":
      "Um dos outros revisores do caso no sistema anterior não foi migrado e ficou de fora. Se ele ainda revisa o caso, inclua-o em Outros revisores e salve.",
    "too-many-reviewers": "Mais de 20 outros revisores",
    "too-many-reviewers.help":
      "O caso tinha mais outros revisores do que o limite de 20; vieram os 20 primeiros. Confira a lista em Outros revisores e salve.",
    "open-date-inferred": "Data de abertura estimada",
    "open-date-inferred.help":
      "O sistema anterior não tinha a data de abertura; ela foi estimada. Informe a data certa e salve.",
    "matter-code-collision": "Código do caso repetido",
    "matter-code-collision.help":
      "O código que o formato do escritório dá a este caso já é de outro caso, então ele ficou com outro código. Ajuste a numeração em Configurações › Numeração ou fale com o administrador.",
    "duplicate-title": "Título repetido",
    "duplicate-title.help":
      "Outro caso do cliente tinha o mesmo título; o número do caso foi acrescentado. Ajuste o título e salve.",
    "invalid-parent": "Caso principal não vinculado",
    "invalid-parent.help":
      "O caso principal do sistema anterior não pôde ser vinculado. Escolha-o, se houver, e salve.",
    "payor-duplicate": "Mesma pessoa duas vezes como pagadora",
    "payor-duplicate.help":
      "O sistema anterior tinha esta pessoa duas vezes como pagadora do caso; as duas linhas foram mantidas na regra de faturamento do caso. Deixe uma só e salve a regra.",
    "payor-fallback-to-client": "Pagador substituído pelo cliente",
    "currency-not-iso": "Moeda antiga sem código ISO",
    "currency-not-iso.help":
      "A moeda do sistema anterior (ao lado) não tem código ISO 4217 em Cotações e índices, então não foi trocada por outra: a carga guardou a moeda padrão do escritório só para não perder a regra ou a tabela, que não é faturada até alguém confirmar. Escolha a moeda (ou marque Confirmar moeda) na regra e salve, use Confirmar moeda na tabela, ou informe o código ISO dessa moeda em Cotações e índices › Moedas e rode a carga de novo.",
    "billing-office-not-migrated": "Regra sem escritório faturador",
    "billing-office-not-migrated.help":
      "O sistema anterior não deu um escritório faturador que exista aqui (ao lado, o campo e o valor antigos; vazio quando o caso não tinha escritório a faturar). A regra não fatura até ter um: escolha o Escritório faturador na regra e salve, ou traga o escritório em Tabelas de apoio e rode a carga de novo.",
    "payment-terms-invalid": "Condição de vencimento com valor inválido",
    "payment-terms-invalid.help":
      "Uma linha da condição de vencimento do sistema anterior (ao lado: tipo e valor; D dias após a emissão, M dia do mês, S dia da semana, SUGVENC dias sem condição) estava vazia ou fora do permitido e não foi trazida; o resto da condição foi. Confira a condição de vencimento no cliente ou na regra e salve.",
    "rate-table-gap": "Mês sem valores na tabela",
    "rate-table-gap.help":
      "O sistema anterior não tinha valores desta tabela neste mês; aqui vale a vigência anterior. Confira e, se preciso, crie a vigência do mês.",
    "personal-rate-category-differs": "Valor-hora próprio em outra categoria",
    "personal-rate-category-differs.help":
      "Na tabela do sistema anterior, a linha do profissional estava em outra categoria que a do seu cadastro naquele mês. Confira o período do profissional ou a exceção.",
    "matter-terms-gap": "Mês sem honorários no caso",
    "matter-terms-gap.help":
      "O sistema anterior não tinha os honorários do caso neste mês; aqui continuam os do mês anterior. Confira os honorários do caso.",
    "tariff-without-amount": "Valor-hora do caso sem valor",
    "tariff-without-amount.help":
      "O caso tinha valor-hora único ou máximo sem o valor; aqui ficou pela tabela. Informe o valor nos honorários do caso, se for o caso.",
    "overlapping-legacy-rules": "Exceções sobrepostas no sistema anterior",
    "overlapping-legacy-rules.help":
      "Duas exceções valiam no mesmo mês; como o sistema anterior, ficou o maior de cada campo. Confira a exceção.",
    "valuation-no-rate": "Hora sem valor na tabela",
    "valuation-no-rate.help":
      "A categoria do profissional não tem valor na tabela do caso no mês, mas o sistema anterior valorizou a hora. Complete a tabela antes da virada.",
    "valuation-currency": "Moeda do valor diferente",
    "valuation-currency.help":
      "O lançamento foi valorizado em outra moeda no sistema anterior. Confira a tabela do caso.",
    "valuation-differs": "Valor diferente do sistema anterior",
    "legacy-value-out-of-range": "Valor fora do limite",
    "legacy-value-out-of-range.help":
      "Um valor do sistema anterior não cabe nos limites do LegalDesk e não foi trazido; a linha ficou no arquivo do sistema anterior. Informe o valor certo no cadastro.",
    "legacy-value-rounded": "Valor com mais de 10 casas decimais",
    "legacy-value-rounded.help":
      "O valor do sistema anterior tinha mais de 10 casas decimais e foi arredondado a 10. O valor original está aqui; confira.",
    "valuation-legacy-missing": "Sem valor no sistema anterior",
    "valuation-legacy-missing.help":
      "O sistema anterior não tinha o valor deste lançamento (por exemplo, nunca foi sincronizado com o SISJURI). Confira o valor calculado aqui antes da virada.",
    "valuation-differs.help":
      "O valor calculado aqui difere do que o sistema anterior guardava (por exemplo, um lançamento não revalorizado depois de uma mudança na tabela). Confira o valor; com Explicar valor no caso você vê cada passo.",
    "rate-table": "Tabela de honorários",
    "rate-rule": "Exceção de honorários",
    "matter-rate-terms": "Honorários do caso",
    "time-entry-valuation": "Valor de lançamento",
    "payor-fallback-to-client.help":
      "O pagador do sistema anterior não pôde ser trazido; o próprio cliente ficou como pagador. Confira os pagadores na regra de faturamento do caso e salve.",
    professional: "Profissional",
    timeEntry: "Lançamento de horas",
    "scheduled-vacation": "Férias agendadas",
    "vacation-day-not-created": "Dia de férias sem lançamento",
    "vacation-day-not-created.help":
      "As férias aprovadas no sistema anterior foram agendadas, mas este dia não recebeu lançamento (o valor diz o motivo). Resolva o motivo e salve as férias de novo em Tempo › Férias: salvar cria os dias que faltam.",
    "vacation-request-overlapped": "Férias sobrepostas a outras",
    "vacation-request-overlapped.help":
      "No sistema anterior havia duas solicitações de férias aprovadas com dias em comum. Os dias em comum ficaram numa só; o valor diz o período pedido. Confira as férias do profissional.",
    "vacation-template-matter-not-internal": "Caso do modelo de férias trocado",
    "vacation-template-matter-not-internal.help":
      "O caso do modelo das férias não é do cliente interno do escritório; os lançamentos foram para o caso de férias de Configurações. Confira os lançamentos das férias.",
    "vacation-was-pending-approval": "Férias que estavam em aprovação",
    "vacation-was-pending-approval.help":
      "No sistema anterior estas férias ainda aguardavam aprovação. Elas foram agendadas e os lançamentos estão pendentes: aprovar ou recusar os lançamentos decide as férias.",
    "vacation-template-unmapped": "Modelo de férias incompleto",
    "vacation-template-unmapped.help":
      "O caso ou o tipo de atividade do modelo das férias não foi trazido; valeram os de Configurações. Confira os lançamentos das férias.",
    fixedFeeInstalment: "Parcela de honorário fixo",
    workGroup: "Grupo de trabalho",
    sharedEntry: "Lançamento vinculado",
    narrativeShortcut: "Termo de substituição",
    "narrative-shortcut-duplicate-active": "Termo ativo em dobro",
    "narrative-shortcut-duplicate-active.help":
      "No sistema anterior havia dois termos ativos com a mesma abreviação, diferentes só em maiúsculas ou acentos. O primeiro continua ativo; este veio inativo. Corrija a abreviação ou deixe-o inativo e salve.",
    "narrative-shortcut-unexpandable": "Termo que não se expande",
    "narrative-shortcut-unexpandable.help":
      "A abreviação tem um espaço ou outro caractere que a descrição não reconhece como palavra, então nunca é substituída. Use letras, números, pontos, hifens ou sublinhados e salve.",
    "unknown-shared-status": "Situação do vínculo desconhecida",
    "unknown-shared-status.help":
      "No sistema anterior este lançamento vinculado tinha uma situação que não é pendente, aceito nem recusado. Ele veio pendente: o profissional aceita ou recusa em Lançamentos vinculados.",
    "duplicate-shared-entry": "Lançamento vinculado em dobro",
    "duplicate-shared-entry.help":
      "No sistema anterior o mesmo lançamento foi vinculado duas vezes ao mesmo profissional, e os dois vínculos vieram. Aceite um e recuse o outro em Lançamentos vinculados.",
    "work-group-unknown-professional": "Integrante não encontrado",
    "work-group-unknown-professional.help":
      "No sistema anterior, o grupo tinha um integrante cujo profissional não veio na migração. Ele ficou de fora; se ainda faz parte do grupo, adicione-o e salve.",
    "work-group-unknown-role": "Função desconhecida no grupo",
    "work-group-unknown-role.help":
      "A função do profissional no grupo não era Responsável nem Integrante no sistema anterior; ele ficou como Integrante. Confira a função e salve o grupo.",
    "shared-person": "Pessoa com mais de um profissional",
    "shared-person.help":
      "Outro profissional é a mesma pessoa. Inative o cadastro que não é mais usado, ou aceite a pendência se os dois devem continuar.",
    "person-not-individual": "Pessoa não é física",
    "person-not-individual.help":
      "O profissional está ligado a uma pessoa jurídica ou estrangeira. Corrija o tipo de pessoa e salve o profissional.",
    "history-gap": "Meses sem histórico",
    "history-gap.help":
      "O histórico mensal do sistema anterior não tinha esses meses; o período anterior foi estendido sobre eles. Confira o histórico e salve.",
    "history-overlap": "Histórico sobreposto",
    "history-overlap.help":
      "Dois registros do histórico do sistema anterior cobriam os mesmos meses; valeu o que começa depois. Confira o histórico e salve.",
    "history-current-mismatch": "Histórico diferente do cadastro",
    "history-current-mismatch.help":
      "O cadastro atual do sistema anterior diferia do último mês do histórico; os valores atuais começam um novo período. Confira e salve.",
    "history-category-missing": "Histórico sem categoria",
    "history-category-missing.help":
      "Um mês do histórico do sistema anterior não tinha categoria; foi usada a categoria atual. Confira e salve.",
    "history-invalid-month": "Mês do histórico ilegível",
    "history-invalid-month.help":
      "Um registro do histórico tinha um mês inválido e não foi trazido (ele continua no arquivo do sistema anterior). Confira e salve.",
    "invalid-daily-hours": "Horas por dia fora do limite",
    "invalid-daily-hours.help":
      "As horas por dia estavam fora de 0 a 24 e foram ajustadas ao limite. Informe o valor certo e salve.",
    "end-date-before-start-date": "Saída anterior à entrada",
    "end-date-before-start-date.help":
      "A data de saída era anterior à de entrada; foi usada a data de entrada. Para corrigir, reative e inative com a data certa.",
    "end-date-in-future": "Data de saída futura",
    "end-date-in-future.help":
      "O sistema anterior tinha uma data de saída futura; como lá, o profissional ficou inativo. Para corrigir, reative e, quando ele sair, inative com a data certa.",
    "virtual-professional": "Profissional virtual",
    "virtual-professional.help":
      "Cadastro técnico usado pelo rateio gerencial do sistema anterior. Inative-o se não for uma pessoa que lança horas.",
    "fractional-minutes": "Tempo com fração de minuto",
    "fractional-minutes.help":
      "O tempo trabalhado tinha fração de minuto e foi arredondado para cima. Confira e salve o lançamento.",
    "fractional-billable-minutes": "Tempo revisado com fração de minuto",
    "fractional-billable-minutes.help":
      "O tempo revisado (o que é cobrado do cliente) tinha fração de minuto e foi arredondado para cima. Confira o valor no lançamento.",
    "billable-minutes-out-of-range": "Tempo revisado fora do limite",
    "billable-minutes-out-of-range.help":
      "O tempo revisado (o que é cobrado do cliente) era negativo ou passava de 24 horas e foi limitado a esse intervalo. Confira o valor no lançamento.",
    "fractional-productive-minutes": "Tempo produtivo com fração de minuto",
    "fractional-productive-minutes.help":
      "O tempo produtivo (o que conta nos relatórios de produtividade) tinha fração de minuto e foi arredondado para cima. Confira o valor na revisão por caso.",
    "productive-minutes-out-of-range": "Tempo produtivo fora do limite",
    "productive-minutes-out-of-range.help":
      "O tempo produtivo era negativo ou passava de 24 horas e foi limitado a esse intervalo. Confira o valor na revisão por caso.",
    "productive-above-worked": "Tempo produtivo maior que o trabalhado",
    "productive-above-worked.help":
      "No sistema anterior o tempo produtivo deste lançamento passava do tempo trabalhado, e foi mantido assim. Aqui ele só pode ir até o tempo trabalhado: ajuste-o na revisão por caso.",
    "zero-duration": "Tempo zerado",
    "zero-duration.help": "O lançamento não tinha tempo trabalhado. Informe o tempo e salve, ou exclua o lançamento.",
    "duration-over-24h": "Mais de 24 horas",
    "duration-over-24h.help": "O lançamento tinha mais de 24 horas e foi limitado a 24. Informe o tempo certo e salve.",
    "narrative-missing": "Sem descrição",
    "narrative-missing.help": "O lançamento não tinha descrição. Escreva o que foi feito e salve.",
    "narrative-too-long": "Descrição longa demais",
    "narrative-too-long.help": "A descrição passava de 4.000 caracteres e foi cortada. Confira e salve.",
    "on-open-legacy-prebill": "Estava em pré-fatura aberta no sistema anterior",
    "on-open-legacy-prebill.help":
      "O lançamento estava numa pré-fatura ainda aberta (número e situação ao lado). Pré-faturas abertas não são trazidas: o lançamento veio como pendente de faturamento, liberado para ser faturado no LegalDesk. As observações da pré-fatura antiga continuam no arquivo do sistema anterior. Aceite a pendência depois de conferir.",
    "on-closed-legacy-prebill": "Em pré-fatura já faturada no sistema anterior",
    "on-closed-legacy-prebill.help":
      "O lançamento estava pendente, mas numa pré-fatura já faturada (ou de situação desconhecida; número e situação ao lado). Para nunca ser cobrado duas vezes, ele veio bloqueado. Confira no sistema anterior se foi faturado e aceite a pendência.",
    "payor-shares-not-100": "Percentuais dos pagadores não somam 100%",
    "payor-shares-not-100.help":
      "Na regra de faturamento do sistema anterior, os percentuais dos pagadores somavam o valor ao lado. A regra só fica pronta para faturar quando eles somarem 100%: ajuste os pagadores e salve a regra.",
    "payor-not-migrated": "Pagador da regra não foi trazido",
    "payor-not-migrated.help":
      "Um pagador da regra de faturamento do sistema anterior (código ao lado) não foi trazido e ficou de fora. Se nenhum pagador do SISJURI pôde ser trazido, a regra própria do caso volta a ter o pagador do caso a partir da próxima carga. Confira os pagadores da regra e salve.",
    "payor-suggested-discount-not-applied": "Desconto sugerido do pagador não aplicado",
    "payor-suggested-discount-not-applied.help":
      "O LegalDesk 12 tinha um desconto sugerido para este pagador (ao lado) que nunca foi aplicado às faturas, por isso ele não foi trazido. Se quiser aplicá-lo, informe-o no desconto do pagador na regra e salve; se não, apenas salve a regra.",
    "payor-suggested-terms-not-applied": "Moeda ou idioma sugerido do pagador não aplicado",
    "payor-suggested-terms-not-applied.help":
      "O LegalDesk 12 tinha uma moeda ou idioma sugerido para este pagador (ao lado) que nunca foi aplicado às faturas, por isso não foi trazido. Se quiser aplicá-lo, informe-o nos valores do pagador na regra e salve; se não, apenas salve a regra.",
    "arrangement-member-differs": "Caso agrupado com dados diferentes do caso mãe",
    "arrangement-member-differs.help":
      "No SISJURI, o caso estava agrupado sob um caso mãe e a regra de faturamento do grupo ficou com os dados do caso mãe. A moeda, os idiomas, os pagadores ou o escritório faturador (ORGNCODIG) deste caso eram diferentes (ao lado). Se o escritório faturador é diferente, as minutas deste caso saem numeradas na série do escritório faturador da regra, não na do caso. Confira a regra e salve.",
    "payor-repeated": "Mesmo pagador duas vezes",
    "payor-repeated.help":
      "No SISJURI, dois endereços do cliente (ao lado) eram da mesma pessoa. Para não juntar os dois, os pagadores da regra de faturamento ficaram como estavam. Informe os pagadores certos na regra e salve.",
    "invoice-copy-not-migrated": "Cópia da fatura para endereço não trazido",
    "invoice-copy-not-migrated.help":
      "O caso mandava uma cópia da fatura para um endereço (código ao lado) que não foi trazido. Inclua o destinatário nos contatos de faturamento da regra e salve.",
    "coverage-left-on-rule": "Caso ficou numa regra que não o fatura mais",
    "coverage-left-on-rule.help":
      "A regra de faturamento do sistema anterior (ao lado) deixou de faturar este caso, mas ele não tem uma regra própria para onde voltar: os lançamentos continuam nessa regra, que não fatura mais. Troque a regra no cartão Faturamento do caso.",
    "legacy-rule-not-applied": "Regra de faturamento do LegalDesk 12 não trazida",
    "legacy-rule-not-applied.help":
      "O caso estava numa regra de faturamento do LegalDesk 12 (ao lado), mas o escritório faturava pelo SISJURI, e o LegalDesk 12 nunca faturou por essa regra. A regra não foi trazida (fica no arquivo do sistema anterior); o caso ficou com a regra de faturamento do SISJURI. Aceite a pendência depois de conferir.",
    "group-member-own-payors": "Caso filho tinha pagadores próprios no SISJURI",
    "group-member-own-payors.help":
      "O caso é filho de um caso mãe e é faturado pela regra de faturamento do caso mãe. No SISJURI, ele era faturado com os próprios pagadores (endereços e percentuais ao lado), diferentes dos do caso mãe. Confira os pagadores da regra antes da virada e aceite a pendência.",
    "payor-billing-office-differs": "Pagador com escritório faturador próprio no SISJURI",
    "payor-billing-office-differs.help":
      "No SISJURI, um pagador deste caso (endereço e escritório ao lado) era faturado por um escritório que aqui ele não recebeu. Ou o escritório não foi trazido: traga-o em Tabelas de apoio e rode a pré-carga de novo, e o pagador passa a ser faturado por ele (enquanto isso, a pré-carga não pode ser aceita); ou o pagador era próprio deste caso filho, que aqui é faturado pela regra do caso mãe, com os pagadores dela (a pré-carga também não pode ser aceita enquanto isso não for resolvido com a equipe da migração). Confira o escritório faturador de cada pagador na regra.",
    "group-mother-not-migrated": "Caso mãe do agrupamento não foi trazido",
    "group-mother-not-migrated.help":
      "O caso mãe do agrupamento do SISJURI (ao lado, com o motivo) não foi trazido para cá. Os casos do grupo ficaram juntos numa regra de faturamento com os dados do caso mãe. Confira a regra e salve.",
    "method-terms-invalid": "Condição do misto ou do valor mínimo inválida",
    "method-terms-invalid.help":
      "O valor do SISJURI ao lado (horas ou percentual do excedente) está fora do permitido, então a franquia do misto ou o cálculo do valor mínimo ficou em branco. Preencha na regra de faturamento e salve.",
    "correction-terms-incomplete": "Correção do fixo incompleta",
    "correction-terms-incomplete.help":
      "No SISJURI o honorário fixo era corrigido, mas falta o índice ou a tabela de conversão (ou ela não veio), a periodicidade da correção ou a data-base. A regra veio sem correção. Preencha a correção na regra de faturamento e salve.",
    "correction-periodicity-under-a-year": "Correção do fixo em menos de 12 meses",
    "correction-periodicity-under-a-year.help":
      "A correção do honorário fixo veio do SISJURI com periodicidade menor que 12 meses. A Lei 10.192/2001, art. 2º, § 1º, considera nula a correção com periodicidade inferior a um ano em contratos no Brasil. A regra foi mantida assim: confira o contrato e salve a regra.",
    "fixed-terms-invalid": "Condição do fixo fora do permitido",
    "fixed-terms-invalid.help":
      "Um dado do honorário fixo no SISJURI (ao lado) não cabe na regra de faturamento: periodicidade fora de 1 a 120 meses ou valor base não positivo (ficaram em branco), ou descrição da parcela com mais de 200 caracteres (ficaram os 200 primeiros). Confira na regra de faturamento e salve.",
    "matter-discount-invalid": "Desconto do caso fora do limite",
    "matter-discount-invalid.help":
      "O desconto do caso no SISJURI (ao lado) fica fora de −99,99% a 100%: o caso ficou sem desconto. Informe o desconto certo na regra de faturamento e salve.",
    "instalment-not-offered-in-legacy": "Parcela que o SISJURI não oferecia para faturar",
    "instalment-not-offered-in-legacy.help":
      "A parcela está pendente, mas o caso no SISJURI (situação ao lado) não estava pronto para faturar o fixo: não era de honorário fixo, tinha os honorários encerrados, cadastro não definitivo ou estava em conferência. Ela veio pendente e pode ir para a pré-fatura. Confira se ainda deve ser cobrada e aceite a pendência, ou exclua a parcela.",
    "instalment-on-open-legacy-draft": "Parcela em minuta aberta no SISJURI",
    "instalment-on-open-legacy-draft.help":
      "A parcela estava numa minuta de fatura ainda aberta no SISJURI (unidade e número ao lado). Ela veio pendente e será faturada pelo LegalDesk. Emita ou cancele a minuta no SISJURI antes da virada, para não faturar duas vezes, e aceite a pendência.",
    "instalment-billed-without-invoice": "Parcela faturada sem fatura",
    "instalment-billed-without-invoice.help":
      "No SISJURI a parcela estava como faturada, mas sem nenhuma fatura válida ligada a ela. Para nunca ser cobrada duas vezes, veio como faturada. Confira no SISJURI e aceite a pendência.",
    "instalment-situation-unknown": "Situação da parcela desconhecida",
    "instalment-situation-unknown.help":
      "A situação da parcela no SISJURI (ao lado) não é pendente, faturada nem baixada. Para nunca ser cobrada duas vezes, veio como faturada. Confira no SISJURI e aceite a pendência.",
    "instalment-currency-differs": "Moeda do fixo diferente da regra",
    "instalment-currency-differs.help":
      "A moeda do honorário fixo do caso no SISJURI (ao lado) é diferente da moeda da regra de faturamento. O valor da parcela veio como estava, na moeda da regra. Confira o valor ou a moeda da regra.",
    "instalment-outside-coverage": "Parcela fora do período da regra",
    "instalment-outside-coverage.help":
      "Nenhuma regra faturava os honorários do caso no mês de referência da parcela (ao lado). Ela ficou na regra mais próxima no tempo. Confira a regra da parcela.",
    "instalment-on-open-legacy-prebill": "Parcela em pré-fatura aberta no sistema anterior",
    "instalment-on-open-legacy-prebill.help":
      "A parcela estava numa pré-fatura ainda aberta (número e situação ao lado). Pré-faturas abertas não são trazidas: a parcela veio pendente, liberada para ser faturada no LegalDesk. Aceite a pendência depois de conferir.",
    "instalment-on-closed-legacy-prebill": "Parcela em pré-fatura já faturada ou desconhecida",
    "instalment-on-closed-legacy-prebill.help":
      "A parcela estava numa pré-fatura faturada (ou de situação desconhecida) sem estar marcada como cobrada, ou a pré-fatura não foi encontrada. Para nunca ser cobrada duas vezes, veio como faturada. Confira no sistema anterior e aceite a pendência.",
    "instalment-value-rounded": "Valor da parcela arredondado",
    "instalment-value-rounded.help":
      "O sistema anterior guardava o valor com mais de duas casas decimais (valor original ao lado); ele foi arredondado para centavos. Confira o valor da parcela.",
    "instalment-value-not-positive": "Parcela sem valor",
    "instalment-value-not-positive.help":
      "O valor base da parcela era zero ou negativo. Informe o valor certo na regra de faturamento.",
    "instalment-corrected-not-positive": "Valor corrigido da parcela zero ou negativo",
    "instalment-corrected-not-positive.help":
      "O valor corrigido da parcela no sistema anterior era zero ou negativo (valor ao lado) e não foi usado; vale o valor base. Confira a parcela.",
    "instalment-due-date-repaired": "Vencimento da parcela preenchido",
    "instalment-due-date-repaired.help":
      "A parcela não tinha data de vencimento; foi usado o fim (ou o início) do período de referência. Confira o vencimento na regra de faturamento.",
    "instalment-flagged-success": "Parcela marcada como êxito no SISJURI",
    "instalment-flagged-success.help":
      "No SISJURI esta parcela tinha a marca de êxito, mas era cobrada como uma parcela comum do honorário fixo. Ela veio como parcela da regra de faturamento. Se for um honorário de êxito, exclua a parcela e cadastre o êxito no caso.",
    "instalment-removed-in-legacy": "Parcela excluída no sistema anterior",
    "instalment-removed-in-legacy.help":
      "A parcela foi trazida antes, mas não existe mais no sistema anterior. Ela continua pendente aqui: exclua-a na regra de faturamento se não deve ser cobrada.",
    "coverage-conflict": "Caso em duas regras de faturamento",
    "coverage-conflict.help":
      'O caso estava em duas regras do sistema anterior (ao lado). Ficou na criada por último. Se for outra, mude em Faturamento do caso, "Trocar regra…".',
    "arrangement-created": "Caso sem regra de faturamento",
    "arrangement-created.help":
      "O caso não estava em nenhuma regra do sistema anterior: ficou com uma regra própria, com o cliente como pagador. Confira a regra e salve, ou mova o caso para a regra certa.",
    "unknown-approval-status": "Revisão desconhecida",
    "unknown-approval-status.help":
      "A situação de revisão do sistema anterior não é conhecida; o lançamento ficou pendente de revisão. Aceite a pendência depois de revisá-lo.",
    "unknown-billing-status": "Situação desconhecida",
    "unknown-billing-status.help":
      "A situação de faturamento do sistema anterior não é conhecida; o lançamento ficou bloqueado como faturado. Aceite a pendência se estiver certo.",
    "payor-address": "Endereço de cobrança não encontrado",
    "payor-address.help":
      "O endereço de cobrança do pagador não foi encontrado; foi usado o endereço principal. Confira na regra de faturamento do caso e salve.",
  },
  en: {
    mergeRecords: "Merge records",
    title: "Data issues",
    intro:
      "Records brought over from the legacy system whose data needs a review. Fix the record — the issue resolves when you save — or accept it as is, with a reason.",
    export: "Export",
    exportFailed: "The export didn't work this time. Try again in a moment.",
    byType: "By type",
    entity: "Record type",
    code: "Issue",
    record: "Record",
    legacyId: "Legacy ID",
    legacyValue: "Value in the legacy system",
    since: "Since",
    status: "Status",
    open: "Open",
    resolved: "Resolved",
    accepted: "Accepted",
    openRecord: "Open record",
    accept: "Accept as is",
    acceptOnlyOpen: "Only open issues can be accepted.",
    noLink: "This record has no screen of its own.",
    reason: "reason",
    confirm: "Confirm",
    cancel: "Cancel",
    acceptedMessage: "Issue accepted. It stays in the history, with the reason.",
    acceptFailed: "The issue couldn't be accepted: {message}",
    emptyTitle: "No data issues",
    emptyBody: "When migrated data needs a review, it shows up here.",
    noticeTitle: "{count} data issue(s)",
    noticeIntro:
      "This record came from the legacy system with data to review. Fix it and save, and the issues resolve.",
    issuesCount: "{count} data issue(s)",
    withIssues: "With data issues",
    issuesFilter: "Data issues",
    person: "Person",
    client: "Client",
    matter: "Matter",
    office: "Office",
    "office-municipality-not-found": "Office without a municipality",
    "office-municipality-not-found.help":
      "The office's city in the legacy system matches no IBGE municipality, so the office was left without one. In Reference lists, edit the office, pick its municipality and save.",
    "office-country-unknown": "Office country not recognized",
    "office-country-unknown.help":
      "The office's country in the legacy system is not a known country, so it was kept in Brazil. In Reference lists, check the office's country and save.",
    "invalid-tax-id": "Invalid CPF/CNPJ",
    "invalid-tax-id.help":
      "The CPF/CNPJ from the legacy system isn't valid and was left blank. Enter the correct one and save.",
    "missing-tax-id": "Missing CPF/CNPJ",
    "missing-tax-id.help": "The legacy system had no CPF/CNPJ for this person. Enter it and save.",
    "missing-name": "Missing name",
    "missing-name.help": "The name was set to “(sem nome)”. Enter the name and save.",
    truncated: "Text shortened",
    "truncated.help": "A value was longer than allowed and was shortened. Check the original value and save.",
    "invalid-email": "Invalid email",
    "invalid-email.help":
      "The email from the legacy system isn't valid and was left blank. Enter the correct one and save.",
    "unknown-country": "Country not recognized",
    "unknown-country.help": "An address's country wasn't recognized and was set to Brazil. Check it and save.",
    "unknown-municipality": "Municipality not recognized",
    "unknown-municipality.help":
      "A Brazilian address's city matches no IBGE municipality and was kept as text. Pick the municipality from the list and save.",
    "address-without-street": "Address without a street",
    "address-without-street.help":
      "An address without a street wasn't brought over. Add it again if it's still used, and save.",
    "main-address-not-found": "Main address not found",
    "main-address-not-found.help":
      "The main address set in the legacy system wasn't found; the first address became the main one. Check it and save.",
    "possible-duplicate": "Possible duplicate",
    "possible-duplicate.help":
      "Another person has the same CPF/CNPJ. If it's the same person, merge the records; if not, correct the CPF/CNPJ and save.",
    "close-date-inferred": "Estimated close date",
    "close-date-inferred.help":
      "The legacy system had no close date, so it was estimated (from the last closed matter or the last change, never before the open date). To correct it, reopen and close with the right date.",
    "client-group-not-found": "Client group not found",
    "client-group-not-found.help":
      "The legacy group wasn't migrated; the field was left empty. Choose the client group and save.",
    legacyCurrent: "current",
    "office-missing": "Timekeeper without an office",
    "office-missing.help":
      "In the legacy system this timekeeper had no office now or in some months of their history (listed in the legacy value). Every period needs one: until then, those days count only whole-firm and national holidays. Edit the timekeeper, pick the office and save; for past months, use Correct period in the periods history. It resolves when no period is left without an office.",
    "practice-group-missing": "Timekeeper without a practice group",
    "practice-group-missing.help":
      "In the legacy system this timekeeper had no practice group now or in some months of their history (listed in the legacy value). Every period needs one. Edit the timekeeper, pick the practice group and save; for past months, use Correct period in the periods history. It resolves when no period is left without a practice group.",
    "practice-group-not-found": "Practice group not found",
    "practice-group-not-found.help":
      "The legacy legal group wasn't migrated; the period has none. Choose the practice group and save.",
    "firm-holiday": "Firm holiday",
    "holiday-hours-invalid": "Invalid holiday hours",
    "holiday-hours-invalid.help":
      "The holiday's number of hours in the legacy system wasn't between 0 and 24, so it was kept as a whole day. In Firm holidays, check the hours off and save.",
    "holiday-code-too-long": "Holiday code too long",
    "holiday-code-too-long.help":
      "The holiday's integration code in the legacy system had more than 50 characters and wasn't brought over. In Firm holidays, enter a shorter code if you need one, and save.",
    currency: "Currency",
    "exchange-rate": "Exchange rate",
    "correction-index": "Adjustment index",
    "currency-iso-unknown": "Currency without an ISO code",
    "currency-iso-unknown.help":
      "The legacy currency had no recognizable ISO code (such as BRL or USD). It was created with its old code, and PTAX rates aren't imported for it. Enter the currency's ISO code and save; if it has none, accept the issue.",
    "exchange-rate-not-positive": "Zero or negative rate",
    "exchange-rate-not-positive.help":
      "The legacy system had zero or negative rates for this currency (listed in the legacy value). They weren't brought over: on those days the rate of the business day before applies, or the prebill reports it missing. Enter the right rate if you need it, and accept the issue.",
    "exchange-rate-conflict": "Two rates on the same day",
    "exchange-rate-conflict.help":
      "Two conversion tables of the same pair had different rates that day. The first table's was kept; the other is in the legacy value. If the other one was right, enter it as a firm rate and accept the issue.",
    "exchange-rate-rounded": "Rounded rate",
    "exchange-rate-rounded.help":
      "The rate had more than 10 decimal places and was rounded; the original is in the legacy value. Accept the issue if the rounding is right.",
    "index-value-missing": "Month without an index value",
    "index-value-missing.help":
      "These months had no value in the legacy system, which read them as 0%. Here they stay blank, and an adjustment that needs them reports it. Enter the months' values and accept the issue.",
    "index-value-differs": "Value differs from the Central Bank's",
    "index-value-differs.help":
      "In these months the legacy value differs from the one the Banco Central publishes. The legacy value was kept, so amounts already billed stay explainable. Check and accept the issue, or correct the month's value.",
    "index-value-rounded": "Rounded index value",
    "index-value-out-of-range": "Index value too large",
    "index-value-out-of-range.help":
      "The legacy value has more than 18 digits before the decimal point and wasn't brought over; it stays in the legacy archive. Enter the month's right value and accept the issue.",
    "correction-index-conflict": "Month's values combined",
    "correction-index-conflict.help":
      "The legacy system had more than one value of this index on days of the same month and applied all of them, one on top of the other. The month holds the equivalent value, so the adjustment gives the same result; the original values and the result are in the legacy value. This is for information only: check it and accept the issue.",
    "correction-index-kept-first": "Two index levels in one month",
    "correction-index-kept-first.help":
      "The legacy system had two different values of this accumulated index on days of the same month (both are in the legacy value). The first day's was kept. Check which one is right and correct the month's value, or accept the issue.",
    "exchange-rate-out-of-range": "Exchange rate too large",
    "exchange-rate-out-of-range.help":
      "The legacy rate has more than 18 digits before the decimal point and wasn't brought over; it stays in the legacy archive. Enter the right rate if you need it, and accept the issue.",
    "index-value-rounded.help":
      "These values had more than 10 decimal places and were rounded; the originals are in the legacy value. Accept the issue if the rounding is right.",
    "office-not-found": "Office not found",
    "office-not-found.help": "The legacy office wasn't migrated; the field was left empty. Choose the office and save.",
    "practice-area-not-found": "Practice area not found",
    "practice-area-not-found.help":
      "The legacy area wasn't migrated; the field was left empty. Choose the practice area and save.",
    "practice-subarea-not-found": "Sub-area not found",
    "practice-subarea-not-found.help":
      "The legacy sub-area wasn't migrated; the field was left empty. Choose the sub-area and save.",
    "responsible-partner-not-found": "Responsible attorney not found",
    "responsible-partner-not-found.help":
      "The legacy professional wasn't migrated; the field was left empty. Choose the responsible attorney and save.",
    "requesting-professional-not-found": "Requesting attorney not found",
    "requesting-professional-not-found.help":
      "The legacy professional wasn't migrated; the field was left empty. Choose the requesting attorney and save.",
    "originating-professional-not-found": "Originating attorney not found",
    "originating-professional-not-found.help":
      "The legacy professional wasn't migrated; the field was left empty. Choose the originating attorney and save.",
    "reviewer-not-found": "Matter reviewer not found",
    "reviewer-not-found.help":
      "The legacy professional wasn't migrated; the field was left empty. Choose the reviewer and save.",
    "reviewer-not-migrated": "Additional reviewer not found",
    "reviewer-not-migrated.help":
      "One of the matter's additional reviewers in the legacy system wasn't migrated and was left out. If they still review the matter, add them under Additional reviewers and save.",
    "too-many-reviewers": "More than 20 additional reviewers",
    "too-many-reviewers.help":
      "The matter had more additional reviewers than the limit of 20; the first 20 were brought over. Check the list under Additional reviewers and save.",
    "open-date-inferred": "Estimated open date",
    "open-date-inferred.help":
      "The legacy system had no open date, so it was estimated. Enter the right date and save.",
    "matter-code-collision": "Duplicate matter number",
    "matter-code-collision.help":
      "The number the firm's format gives this matter is another matter's, so it kept a different number. Adjust the numbering in Settings › Numbering or ask the Tenant Admin.",
    "duplicate-title": "Duplicate title",
    "duplicate-title.help":
      "Another of the client's matters had the same title, so the matter number was added. Adjust the title and save.",
    "invalid-parent": "Parent matter not linked",
    "invalid-parent.help":
      "The parent matter from the legacy system couldn't be linked. Choose it, if there is one, and save.",
    "payor-duplicate": "Same person twice as a payor",
    "payor-duplicate.help":
      "The previous system had this person twice as a payor of the matter; both rows were kept on the matter's billing arrangement. Keep only one and save the arrangement.",
    "payor-fallback-to-client": "Payor replaced by the client",
    "currency-not-iso": "Old currency with no ISO code",
    "currency-not-iso.help":
      "The previous system's currency (shown alongside) has no ISO 4217 code in Exchange rates and indexes, so it wasn't swapped for another: the pre-load kept the firm's default currency only so the arrangement or table wasn't lost, and it isn't billed until someone confirms it. Choose the currency (or check Confirm currency) on the arrangement and save, use Confirm currency on the table, or set that currency's ISO code in Exchange rates and indexes › Currencies and run the pre-load again.",
    "billing-office-not-migrated": "Arrangement without a billing office",
    "billing-office-not-migrated.help":
      "The previous system didn't give a billing office that exists here (alongside, the old field and value; empty when the matter had no office to be billed). The arrangement doesn't bill until it has one: choose the Billing office on the arrangement and save, or bring the office over in Reference lists and run the pre-load again.",
    "payment-terms-invalid": "Payment terms with an invalid value",
    "payment-terms-invalid.help":
      "A line of the previous system's payment terms (beside: type and value; D days after issue, M day of the month, S weekday, SUGVENC days without terms) was empty or out of range and wasn't brought over; the rest of the terms was. Check the payment terms on the client or the arrangement and save.",
    "rate-table-gap": "Month without rates on the table",
    "rate-table-gap.help":
      "The previous system had no rates on this table this month; the previous rates apply here. Check and, if needed, add rates for the month.",
    "personal-rate-category-differs": "Own rate under another classification",
    "personal-rate-category-differs.help":
      "On the previous system's table, the timekeeper's row was under another classification than their record that month. Check the timekeeper's period or the exception.",
    "matter-terms-gap": "Month without matter rates",
    "matter-terms-gap.help":
      "The previous system had no rates for the matter this month; the previous month's continue here. Check the matter's rates.",
    "tariff-without-amount": "Matter hourly rate without an amount",
    "tariff-without-amount.help":
      "The matter had a flat or maximum hourly rate without the amount; here it bills from the table. Enter the amount in the matter's rates if it applies.",
    "overlapping-legacy-rules": "Overlapping exceptions in the previous system",
    "overlapping-legacy-rules.help":
      "Two exceptions applied in the same month; as the previous system did, the larger of each field was kept. Check the exception.",
    "valuation-no-rate": "Time without a rate on the table",
    "valuation-no-rate.help":
      "The timekeeper's classification has no rate on the matter's table that month, but the previous system valued the time. Complete the table before cutover.",
    "valuation-currency": "Value in another currency",
    "valuation-currency.help":
      "The previous system valued the entry in another currency. Check the matter's rate table.",
    "valuation-differs": "Value differs from the previous system",
    "legacy-value-out-of-range": "Value out of range",
    "legacy-value-out-of-range.help":
      "A value from the previous system doesn't fit LegalDesk's limits and wasn't brought; the row stays in the previous system's archive. Enter the right value on the record.",
    "legacy-value-rounded": "Value with more than 10 decimal places",
    "legacy-value-rounded.help":
      "The previous system's value had more than 10 decimal places and was rounded to 10. The original value is here; check it.",
    "valuation-legacy-missing": "No value in the previous system",
    "valuation-legacy-missing.help":
      "The previous system had no value for this entry (for example, it was never synced to SISJURI). Check the value computed here before cutover.",
    "valuation-differs.help":
      "The value computed here differs from what the previous system stored (for example, an entry not revalued after a table change). Check it; Explain rate on the matter shows each step.",
    "rate-table": "Rate table",
    "rate-rule": "Rate exception",
    "matter-rate-terms": "Matter rates",
    "time-entry-valuation": "Time entry value",
    "payor-fallback-to-client.help":
      "The payor from the legacy system couldn't be brought over, so the client became the payor. Check the payors on the matter's billing arrangement and save.",
    professional: "Timekeeper",
    timeEntry: "Time entry",
    "scheduled-vacation": "Scheduled vacation",
    "vacation-day-not-created": "Vacation day without an entry",
    "vacation-day-not-created.help":
      "The vacation approved in the previous system was scheduled, but this day got no entry (the value says why). Fix the reason and save the vacation again in Time › Vacations: saving creates the missing days.",
    "vacation-request-overlapped": "Vacation overlapping another",
    "vacation-request-overlapped.help":
      "In the previous system two approved vacation requests shared days. The shared days went to one of them; the value is the period requested. Check the timekeeper's vacations.",
    "vacation-template-matter-not-internal": "Vacation template matter replaced",
    "vacation-template-matter-not-internal.help":
      "The vacation template's matter isn't a matter of the firm's internal client; the entries went to the vacation matter in Settings. Check the vacation's entries.",
    "vacation-was-pending-approval": "Vacation that was awaiting approval",
    "vacation-was-pending-approval.help":
      "In the previous system this vacation was still awaiting approval. It was scheduled and its entries are pending: approving or rejecting the entries decides it.",
    "vacation-template-unmapped": "Incomplete vacation template",
    "vacation-template-unmapped.help":
      "The vacation template's matter or activity type wasn't brought over; the ones in Settings were used. Check the vacation's entries.",
    fixedFeeInstalment: "Flat fee installment",
    workGroup: "Work group",
    sharedEntry: "Shared entry",
    narrativeShortcut: "Text shortcut",
    "narrative-shortcut-duplicate-active": "Active shortcut twice",
    "narrative-shortcut-duplicate-active.help":
      "In the previous system two active shortcuts had the same abbreviation, differing only in case or accents. The first stays active; this one came over inactive. Change the abbreviation or leave it inactive, and save.",
    "narrative-shortcut-unexpandable": "Shortcut that never expands",
    "narrative-shortcut-unexpandable.help":
      "The abbreviation has a space or another character the narrative doesn't treat as part of a word, so it's never replaced. Use letters, digits, dots, dashes or underscores, and save.",
    "unknown-shared-status": "Unknown shared entry status",
    "unknown-shared-status.help":
      "In the previous system this shared entry had a status that is neither pending, accepted nor rejected. It came over pending: the timekeeper accepts or rejects it in Shared entries.",
    "duplicate-shared-entry": "Entry shared twice",
    "duplicate-shared-entry.help":
      "In the previous system the same entry was shared twice with the same timekeeper, and both came over. Accept one and reject the other in Shared entries.",
    "work-group-unknown-professional": "Member not found",
    "work-group-unknown-professional.help":
      "In the previous system, the group had a member whose timekeeper didn't come over in the migration. They were left out; if they still belong to the group, add them and save.",
    "work-group-unknown-role": "Unknown role in the group",
    "work-group-unknown-role.help":
      "The timekeeper's role in the group was neither Leader nor Member in the previous system; they became a Member. Check the role and save the group.",
    "shared-person": "Person with more than one timekeeper",
    "shared-person.help":
      "Another timekeeper is the same person. Deactivate the record that's no longer used, or accept the issue if both should stay.",
    "person-not-individual": "Person isn't an individual",
    "person-not-individual.help":
      "The timekeeper is linked to a company or foreign entity. Correct the person's type and save the timekeeper.",
    "history-gap": "Months missing from history",
    "history-gap.help":
      "The legacy monthly history had no rows for these months, so the earlier period was extended over them. Check the history and save.",
    "history-overlap": "Overlapping history",
    "history-overlap.help":
      "Two legacy history rows covered the same months; the one starting later was kept. Check the history and save.",
    "history-current-mismatch": "History differs from the record",
    "history-current-mismatch.help":
      "The legacy record differed from its latest history month, so the current values start a new period. Check and save.",
    "history-category-missing": "History without classification",
    "history-category-missing.help":
      "A legacy history month had no classification; the current one was used. Check and save.",
    "history-invalid-month": "Unreadable history month",
    "history-invalid-month.help":
      "A history row had an invalid month and wasn't brought over (it stays in the legacy archive). Check and save.",
    "invalid-daily-hours": "Hours per day out of range",
    "invalid-daily-hours.help": "Hours per day were outside 0 to 24 and were capped. Enter the right value and save.",
    "end-date-before-start-date": "End date before start date",
    "end-date-before-start-date.help":
      "The end date was before the start date, so the start date was used. To fix it, reactivate and deactivate with the right date.",
    "end-date-in-future": "End date in the future",
    "end-date-in-future.help":
      "The legacy system had a future end date; as there, the timekeeper is inactive. To fix it, reactivate, and deactivate with the right date when they leave.",
    "virtual-professional": "Placeholder timekeeper",
    "virtual-professional.help":
      "A technical record the legacy system used for managerial allocation. Deactivate it if it isn't a person who records time.",
    "fractional-minutes": "Fraction of a minute",
    "fractional-minutes.help":
      "The time worked had a fraction of a minute and was rounded up. Check it and save the entry.",
    "fractional-billable-minutes": "Billable time with a fraction of a minute",
    "fractional-billable-minutes.help":
      "The billable time (what the client is billed) had a fraction of a minute and was rounded up. Check the value on the entry.",
    "billable-minutes-out-of-range": "Billable time out of range",
    "billable-minutes-out-of-range.help":
      "The billable time (what the client is billed) was negative or over 24 hours and was kept within that range. Check the value on the entry.",
    "fractional-productive-minutes": "Productive time with a fraction of a minute",
    "fractional-productive-minutes.help":
      "The productive time (what productivity reports count) had a fraction of a minute and was rounded up. Check the value in matter review.",
    "productive-minutes-out-of-range": "Productive time out of range",
    "productive-minutes-out-of-range.help":
      "The productive time was negative or over 24 hours and was kept within that range. Check the value in matter review.",
    "productive-above-worked": "Productive time above time worked",
    "productive-above-worked.help":
      "In the previous system this entry's productive time was more than its time worked, and it was kept that way. Here it can be at most the time worked: adjust it in matter review.",
    "zero-duration": "No time worked",
    "zero-duration.help": "The entry had no time worked. Enter the time and save, or delete the entry.",
    "duration-over-24h": "More than 24 hours",
    "duration-over-24h.help": "The entry had more than 24 hours and was limited to 24. Enter the right time and save.",
    "narrative-missing": "No narrative",
    "narrative-missing.help": "The entry had no narrative. Describe the work done and save.",
    "narrative-too-long": "Narrative too long",
    "narrative-too-long.help": "The narrative was longer than 4,000 characters and was cut. Check it and save.",
    "on-open-legacy-prebill": "Was on an open prebill in the previous system",
    "on-open-legacy-prebill.help":
      "The entry was on a prebill that was still open (number and status shown). Open prebills aren't brought over: the entry came in unbilled, free to be billed in LegalDesk. The old prebill's notes stay in the previous system's archive. Accept the issue once checked.",
    "on-closed-legacy-prebill": "On a prebill already billed in the previous system",
    "on-closed-legacy-prebill.help":
      "The entry was unbilled but on a prebill already billed (or of an unknown status; number and status shown). So it's never billed twice, it came in locked. Check in the previous system whether it was billed, then accept the issue.",
    "payor-shares-not-100": "Payor shares don't add up to 100%",
    "payor-shares-not-100.help":
      "In the previous system's billing rule, the payors' shares added up to the value shown. The arrangement is ready to bill only when they add up to 100%: adjust the payors and save it.",
    "payor-not-migrated": "A payor of the rule wasn't brought over",
    "payor-not-migrated.help":
      "A payor of the previous system's billing rule (code shown) wasn't brought over and was left out. If none of the SISJURI payors could be brought over, the matter's own arrangement goes back to the matter's payor from the next load. Check the arrangement's payors and save it.",
    "payor-suggested-discount-not-applied": "Payor's suggested discount not applied",
    "payor-suggested-discount-not-applied.help":
      "LegalDesk 12 had a suggested discount for this payor (shown alongside) that was never applied to invoices, so it wasn't brought over. To apply it, set it as the payor's discount on the arrangement and save; otherwise just save the arrangement.",
    "payor-suggested-terms-not-applied": "Payor's suggested currency or language not applied",
    "payor-suggested-terms-not-applied.help":
      "LegalDesk 12 had a suggested currency or language for this payor (shown alongside) that was never applied to invoices, so it wasn't brought over. To apply it, set it in the payor's own values on the arrangement and save; otherwise just save the arrangement.",
    "arrangement-member-differs": "Grouped matter with details different from the lead matter",
    "arrangement-member-differs.help":
      "In SISJURI the matter was grouped under a lead matter, and the group's billing arrangement took the lead matter's details. This matter's currency, languages, payors or billing office (ORGNCODIG) were different (shown). If the billing office differs, this matter's draft invoices are numbered in the series of the arrangement's billing office, not the matter's. Check the arrangement and save it.",
    "payor-repeated": "Same payor twice",
    "payor-repeated.help":
      "In SISJURI two of the client's addresses (shown) belonged to the same person. So as not to merge them, the billing arrangement's payors were left as they were. Enter the right payors on the arrangement and save it.",
    "invoice-copy-not-migrated": "Invoice copy to an address that wasn't brought over",
    "invoice-copy-not-migrated.help":
      "The matter sent a copy of its invoices to an address (code shown) that wasn't brought over. Add the recipient to the arrangement's invoice contacts and save it.",
    "coverage-left-on-rule": "Matter left on an arrangement that no longer bills it",
    "coverage-left-on-rule.help":
      "The previous system's billing rule (shown) no longer bills this matter, but the matter has no arrangement of its own to go back to: its items stay on that rule's arrangement, which no longer bills. Change the arrangement on the matter's Billing card.",
    "legacy-rule-not-applied": "LegalDesk 12 billing rule not brought over",
    "legacy-rule-not-applied.help":
      "The matter was in a LegalDesk 12 billing rule (shown), but the firm billed through SISJURI and LegalDesk 12 never billed by that rule. The rule wasn't brought over (it stays in the previous system's archive); the matter has its SISJURI billing arrangement. Accept the issue once checked.",
    "group-member-own-payors": "Child matter had its own payors in SISJURI",
    "group-member-own-payors.help":
      "The matter is a child of a lead matter and is billed by the lead matter's billing arrangement. In SISJURI it was billed to its own payors (addresses and shares shown), which differ from the lead matter's. Check the arrangement's payors before the cutover and accept the issue.",
    "payor-billing-office-differs": "Payor billed from its own office in SISJURI",
    "payor-billing-office-differs.help":
      "In SISJURI, a payor of this matter (address and office shown) was billed from an office it didn't get here. Either that office wasn't brought over: bring it over in Reference lists and run the pre-load again, and the payor is billed from it (until then, the pre-load can't be accepted); or the payor belonged to this child matter only, which is billed here by the lead matter's arrangement, with its payors (the pre-load can't be accepted until this is settled with the migration team either). Check each payor's billing office on the arrangement.",
    "group-mother-not-migrated": "The group's lead matter wasn't brought over",
    "group-mother-not-migrated.help":
      "The lead matter of the SISJURI group (shown, with the reason) wasn't brought over here. The group's matters are together on one billing arrangement with the lead matter's details. Check the arrangement and save it.",
    "method-terms-invalid": "Invalid mixed or minimum fee term",
    "method-terms-invalid.help":
      "The previous system's value shown (hours or excess percentage) is out of range, so the mixed fee allowance or the minimum fee calculation was left blank. Fill it in on the billing arrangement and save.",
    "correction-terms-incomplete": "Incomplete flat fee adjustment",
    "correction-terms-incomplete.help":
      "The previous system adjusted this flat fee, but the adjustment can't be computed: the index or conversion table is missing or wasn't brought over, or the adjustment frequency or base date is blank. The arrangement came over without an adjustment. Set the adjustment on the billing arrangement and save.",
    "correction-periodicity-under-a-year": "Flat fee adjusted more often than every 12 months",
    "correction-periodicity-under-a-year.help":
      "The previous system adjusted this flat fee more often than every 12 months. Brazilian Law 10.192/2001, art. 2, § 1, voids adjustments more frequent than once a year in Brazilian contracts. The arrangement kept that frequency: check the contract and save the arrangement.",
    "fixed-terms-invalid": "Flat fee term out of range",
    "fixed-terms-invalid.help":
      "A flat fee term from the previous system (shown) doesn't fit the billing arrangement: a frequency outside 1 to 120 months or a base amount not above zero (left blank), or an installment description over 200 characters (the first 200 kept). Check it on the billing arrangement and save.",
    "matter-discount-invalid": "Matter discount out of range",
    "matter-discount-invalid.help":
      "The matter's discount in SISJURI (shown) is outside −99.99% to 100%: the matter came over without a discount. Enter the right discount on the billing arrangement and save it.",
    "instalment-not-offered-in-legacy": "Installment SISJURI didn't offer for billing",
    "instalment-not-offered-in-legacy.help":
      "The installment is pending, but its matter in SISJURI (status shown) wasn't ready to bill the flat fee: it wasn't a flat fee matter, its fees were closed, its record wasn't final, or it was under review. It came over pending and can go on a prebill. Check whether it should still be billed, then accept the issue or delete the installment.",
    "instalment-on-open-legacy-draft": "Installment on an open draft invoice in SISJURI",
    "instalment-on-open-legacy-draft.help":
      "The installment was on a draft invoice still open in SISJURI (office and number shown). It came in pending and LegalDesk will bill it. Issue or cancel the draft in SISJURI before the cutover so it isn't billed twice, then accept the issue.",
    "instalment-billed-without-invoice": "Installment billed with no invoice",
    "instalment-billed-without-invoice.help":
      "SISJURI had the installment as billed, but with no valid invoice linked to it. So it's never billed twice, it came in as billed. Check in SISJURI, then accept the issue.",
    "instalment-situation-unknown": "Unknown installment status",
    "instalment-situation-unknown.help":
      "The installment's status in SISJURI (shown) isn't pending, billed or written off. So it's never billed twice, it came in as billed. Check in SISJURI, then accept the issue.",
    "instalment-currency-differs": "Flat fee currency differs from the arrangement's",
    "instalment-currency-differs.help":
      "The matter's flat fee currency in SISJURI (shown) differs from the billing arrangement's currency. The installment's amount came over as it was, in the arrangement's currency. Check the amount or the arrangement's currency.",
    "instalment-outside-coverage": "Installment outside the arrangement's period",
    "instalment-outside-coverage.help":
      "No billing arrangement billed the matter's fees in the installment's reference month (shown). It went to the arrangement nearest in time. Check the installment's arrangement.",
    "instalment-on-open-legacy-prebill": "Installment on an open prebill in the previous system",
    "instalment-on-open-legacy-prebill.help":
      "The installment was on a prebill that was still open (number and status shown). Open prebills aren't brought over: the installment came in pending, free to be billed in LegalDesk. Accept the issue once checked.",
    "instalment-on-closed-legacy-prebill": "Installment on a billed or unknown prebill",
    "instalment-on-closed-legacy-prebill.help":
      "The installment was on a billed prebill (or one of an unknown status) without being marked as billed, or the prebill wasn't found. So it's never billed twice, it came in as billed. Check in the previous system, then accept the issue.",
    "instalment-value-rounded": "Installment amount rounded",
    "instalment-value-rounded.help":
      "The previous system kept the amount with more than two decimals (original amount shown); it was rounded to cents. Check the installment's amount.",
    "instalment-value-not-positive": "Installment with no amount",
    "instalment-value-not-positive.help":
      "The installment's base amount was zero or less. Enter the right amount on the billing arrangement.",
    "instalment-corrected-not-positive": "Zero or negative adjusted installment amount",
    "instalment-corrected-not-positive.help":
      "The installment's adjusted amount in the previous system was zero or negative (shown) and wasn't used; the base amount applies. Check the installment.",
    "instalment-due-date-repaired": "Installment due date filled in",
    "instalment-due-date-repaired.help":
      "The installment had no due date; the end (or start) of its reference period was used. Check the due date on the billing arrangement.",
    "instalment-flagged-success": "Installment flagged as success fee in SISJURI",
    "instalment-flagged-success.help":
      "In SISJURI this installment carried the success-fee flag but was billed as an ordinary flat fee installment. It came over as an installment of the billing arrangement. If it is a success fee, delete the installment and record the success fee on the matter.",
    "instalment-removed-in-legacy": "Installment deleted in the previous system",
    "instalment-removed-in-legacy.help":
      "The installment was brought over before but no longer exists in the previous system. It stays pending here: delete it on the billing arrangement if it shouldn't be billed.",
    "coverage-conflict": "Matter in two billing rules",
    "coverage-conflict.help":
      'The matter was in two billing rules of the previous system (shown). It went to the newer one. If it belongs to the other, change it on the matter\'s Billing card, "Change arrangement…".',
    "arrangement-created": "Matter in no billing rule",
    "arrangement-created.help":
      "The matter wasn't in any billing rule of the previous system: it got its own arrangement, with the client as payor. Check and save it, or move the matter to the right arrangement.",
    "unknown-approval-status": "Unknown approval status",
    "unknown-approval-status.help":
      "The legacy approval status isn't known; the entry was left pending approval. Accept the issue once it has been reviewed.",
    "unknown-billing-status": "Unknown billing status",
    "unknown-billing-status.help":
      "The previous system's billing status is unknown; the entry was locked as billed. Accept the issue if that is right.",
    "payor-address": "Billing address not found",
    "payor-address.help":
      "The payor's billing address wasn't found, so its main address was used. Check it on the matter's billing arrangement and save.",
  },
  es: {
    mergeRecords: "Unificar registros",
    title: "Pendientes de registro",
    intro:
      "Registros traídos del sistema anterior con datos para revisar. Corrige el registro — el pendiente se resuelve al guardar — o acéptalo como está, con un motivo.",
    export: "Exportar",
    exportFailed: "No se pudo exportar ahora. Intenta de nuevo en un momento.",
    byType: "Por tipo",
    entity: "Tipo de registro",
    code: "Pendiente",
    record: "Registro",
    legacyId: "ID en el sistema anterior",
    legacyValue: "Valor en el sistema anterior",
    since: "Desde",
    status: "Estado",
    open: "Abierto",
    resolved: "Resuelto",
    accepted: "Aceptado",
    openRecord: "Abrir registro",
    accept: "Aceptar como está",
    acceptOnlyOpen: "Solo se pueden aceptar pendientes abiertos.",
    noLink: "Este registro no tiene pantalla propia.",
    reason: "motivo",
    confirm: "Confirmar",
    cancel: "Cancelar",
    acceptedMessage: "Pendiente aceptado. Queda en el historial, con el motivo.",
    acceptFailed: "No se pudo aceptar el pendiente: {message}",
    emptyTitle: "No hay pendientes de registro",
    emptyBody: "Cuando haya datos migrados para revisar, aparecerán aquí.",
    noticeTitle: "{count} pendiente(s) de registro",
    noticeIntro:
      "Este registro vino del sistema anterior con datos para revisar. Al corregir y guardar, los pendientes se resuelven.",
    issuesCount: "{count} pendiente(s)",
    withIssues: "Con pendientes",
    issuesFilter: "Pendientes",
    person: "Persona",
    client: "Cliente",
    matter: "Asunto",
    office: "Oficina",
    "office-municipality-not-found": "Oficina sin municipio",
    "office-municipality-not-found.help":
      "La ciudad de la oficina en el sistema anterior no corresponde a ningún municipio del IBGE, así que la oficina quedó sin municipio. En Listas de referencia, edita la oficina, elige el municipio y guarda.",
    "office-country-unknown": "País de la oficina no reconocido",
    "office-country-unknown.help":
      "El país de la oficina en el sistema anterior no es un país conocido, así que quedó en Brasil. En Listas de referencia, revisa el país de la oficina y guarda.",
    "invalid-tax-id": "CPF/CNPJ inválido",
    "invalid-tax-id.help":
      "El CPF/CNPJ del sistema anterior no es válido y quedó en blanco. Ingresa el correcto y guarda.",
    "missing-tax-id": "Sin CPF/CNPJ",
    "missing-tax-id.help": "El sistema anterior no tenía CPF/CNPJ para esta persona. Ingrésalo y guarda.",
    "missing-name": "Sin nombre",
    "missing-name.help": "El nombre quedó como “(sem nome)”. Ingresa el nombre y guarda.",
    truncated: "Texto recortado",
    "truncated.help": "Un texto era más largo de lo permitido y se recortó. Revisa el valor original y guarda.",
    "invalid-email": "Correo electrónico inválido",
    "invalid-email.help":
      "El correo del sistema anterior no es válido y quedó en blanco. Ingresa el correcto y guarda.",
    "unknown-country": "País no reconocido",
    "unknown-country.help": "El país de una dirección no se reconoció y quedó como Brasil. Revísalo y guarda.",
    "unknown-municipality": "Municipio no reconocido",
    "unknown-municipality.help":
      "La ciudad de una dirección brasileña no corresponde a ningún municipio del IBGE y quedó como texto. Elige el municipio de la lista y guarda.",
    "address-without-street": "Dirección sin calle",
    "address-without-street.help":
      "Una dirección sin calle no se trajo. Regístrala de nuevo si todavía se usa, y guarda.",
    "main-address-not-found": "Dirección principal no encontrada",
    "main-address-not-found.help":
      "No se encontró la dirección principal indicada en el sistema anterior; la primera dirección quedó como principal. Revísala y guarda.",
    "possible-duplicate": "Posible duplicado",
    "possible-duplicate.help":
      "Otra persona tiene el mismo CPF/CNPJ. Si es la misma, unifica los registros; si no, corrige el CPF/CNPJ y guarda.",
    "close-date-inferred": "Fecha de cierre estimada",
    "close-date-inferred.help":
      "El sistema anterior no tenía fecha de cierre; se estimó (por el último asunto cerrado o la última modificación, nunca antes de la apertura). Para corregirla, reabre y cierra con la fecha correcta.",
    "client-group-not-found": "Grupo económico no encontrado",
    "client-group-not-found.help":
      "El grupo del sistema anterior no se migró; el campo quedó vacío. Elige el grupo económico y guarda.",
    legacyCurrent: "actual",
    "office-missing": "Profesional sin oficina",
    "office-missing.help":
      "En el sistema anterior este profesional no tenía oficina en el registro actual o en algunos meses del historial (listados en el valor anterior). Todo período necesita una: hasta entonces, esos días cuentan solo los feriados de todo el estudio y los nacionales. Edita el profesional, elige la oficina y guarda; para los meses pasados, usa Corregir período en el historial de períodos. Se resuelve cuando ningún período queda sin oficina.",
    "practice-group-missing": "Profesional sin grupo de práctica",
    "practice-group-missing.help":
      "En el sistema anterior este profesional no tenía grupo de práctica en el registro actual o en algunos meses del historial (listados en el valor anterior). Todo período necesita uno. Edita el profesional, elige el grupo de práctica y guarda; para los meses pasados, usa Corregir período en el historial de períodos. Se resuelve cuando ningún período queda sin grupo.",
    "practice-group-not-found": "Grupo de práctica no encontrado",
    "practice-group-not-found.help":
      "El grupo jurídico del sistema anterior no se migró; el período quedó sin él. Elige el grupo de práctica y guarda.",
    "firm-holiday": "Feriado del estudio",
    "holiday-hours-invalid": "Horas del feriado inválidas",
    "holiday-hours-invalid.help":
      "La cantidad de horas del feriado en el sistema anterior no estaba entre 0 y 24, así que quedó como día completo. En Feriados del estudio, revisa las horas sin actividad y guarda.",
    "holiday-code-too-long": "Código del feriado demasiado largo",
    "holiday-code-too-long.help":
      "El código de integración del feriado en el sistema anterior tenía más de 50 caracteres y no se trajo. En Feriados del estudio, ingresa un código más corto si lo necesitas, y guarda.",
    currency: "Moneda",
    "exchange-rate": "Tipo de cambio",
    "correction-index": "Índice de reajuste",
    "currency-iso-unknown": "Moneda sin código ISO",
    "currency-iso-unknown.help":
      "La moneda del sistema anterior no tenía un código ISO reconocible (como BRL o USD). Se creó con su código anterior y no se importa la cotización PTAX para ella. Ingresa el código ISO de la moneda y guarda; si no tiene uno, acepta el pendiente.",
    "exchange-rate-not-positive": "Tipo de cambio cero o negativo",
    "exchange-rate-not-positive.help":
      "El sistema anterior tenía tipos de cambio cero o negativos de esta moneda (listados en el valor anterior). No se trajeron: esos días vale el del día hábil anterior, o la prefactura indica que falta. Ingresa el tipo de cambio correcto si lo necesitas y acepta el pendiente.",
    "exchange-rate-conflict": "Dos tipos de cambio el mismo día",
    "exchange-rate-conflict.help":
      "Dos tablas de conversión del mismo par tenían tipos de cambio distintos ese día. Quedó el de la primera tabla; el otro está en el valor anterior. Si el otro era el correcto, ingrésalo como tipo de cambio del estudio y acepta el pendiente.",
    "exchange-rate-rounded": "Tipo de cambio redondeado",
    "exchange-rate-rounded.help":
      "El tipo de cambio tenía más de 10 decimales y se redondeó; el original está en el valor anterior. Acepta el pendiente si el redondeo es correcto.",
    "index-value-missing": "Mes sin valor del índice",
    "index-value-missing.help":
      "Estos meses no tenían valor en el sistema anterior, que los leía como 0%. Aquí quedan en blanco y el reajuste que los necesita indica que faltan. Ingresa los valores de los meses y acepta el pendiente.",
    "index-value-differs": "Valor distinto del Banco Central",
    "index-value-differs.help":
      "En estos meses el valor del sistema anterior es distinto del que publica el Banco Central de Brasil. Quedó el valor anterior, para que los montos ya facturados sigan siendo explicables. Revisa y acepta el pendiente, o corrige el valor del mes.",
    "index-value-rounded": "Valor del índice redondeado",
    "index-value-out-of-range": "Valor del índice demasiado grande",
    "index-value-out-of-range.help":
      "El valor del sistema anterior tiene más de 18 dígitos antes de la coma y no se trajo; sigue en el archivo del sistema anterior. Ingresa el valor correcto del mes y acepta el pendiente.",
    "correction-index-conflict": "Valores del mes combinados",
    "correction-index-conflict.help":
      "El sistema anterior tenía más de un valor de este índice en días del mismo mes y los aplicaba todos, uno sobre otro. El mes quedó con el valor equivalente, para que el reajuste dé el mismo resultado; los valores originales y el resultado están en el valor anterior. Es solo un aviso: revísalo y acepta el pendiente.",
    "correction-index-kept-first": "Dos niveles del índice en el mismo mes",
    "correction-index-kept-first.help":
      "El sistema anterior tenía dos valores distintos de este índice acumulado en días del mismo mes (ambos están en el valor anterior). Quedó el del primer día. Revisa cuál es el correcto y corrige el valor del mes, o acepta el pendiente.",
    "exchange-rate-out-of-range": "Tipo de cambio demasiado grande",
    "exchange-rate-out-of-range.help":
      "El tipo de cambio del sistema anterior tiene más de 18 dígitos antes de la coma y no se trajo; sigue en el archivo del sistema anterior. Ingresa el tipo de cambio correcto si lo necesitas y acepta el pendiente.",
    "index-value-rounded.help":
      "Estos valores tenían más de 10 decimales y se redondearon; los originales están en el valor anterior. Acepta el pendiente si el redondeo es correcto.",
    "office-not-found": "Oficina no encontrada",
    "office-not-found.help":
      "La oficina del sistema anterior no se migró; el campo quedó vacío. Elige la oficina y guarda.",
    "practice-area-not-found": "Área de práctica no encontrada",
    "practice-area-not-found.help":
      "El área del sistema anterior no se migró; el campo quedó vacío. Elige el área y guarda.",
    "practice-subarea-not-found": "Subárea no encontrada",
    "practice-subarea-not-found.help":
      "La subárea del sistema anterior no se migró; el campo quedó vacío. Elige la subárea y guarda.",
    "responsible-partner-not-found": "Socio responsable no encontrado",
    "responsible-partner-not-found.help":
      "El profesional del sistema anterior no se migró; el campo quedó vacío. Elige el socio responsable y guarda.",
    "requesting-professional-not-found": "Solicitante no encontrado",
    "requesting-professional-not-found.help":
      "El profesional del sistema anterior no se migró; el campo quedó vacío. Elige el solicitante y guarda.",
    "originating-professional-not-found": "Originador no encontrado",
    "originating-professional-not-found.help":
      "El profesional del sistema anterior no se migró; el campo quedó vacío. Elige el originador y guarda.",
    "reviewer-not-found": "Revisor del asunto no encontrado",
    "reviewer-not-found.help":
      "El profesional del sistema anterior no se migró; el campo quedó vacío. Elige el revisor y guarda.",
    "reviewer-not-migrated": "Otro revisor no encontrado",
    "reviewer-not-migrated.help":
      "Uno de los otros revisores del asunto en el sistema anterior no se migró y quedó fuera. Si todavía revisa el asunto, agrégalo en Otros revisores y guarda.",
    "too-many-reviewers": "Más de 20 otros revisores",
    "too-many-reviewers.help":
      "El asunto tenía más otros revisores que el límite de 20; se trajeron los 20 primeros. Revisa la lista en Otros revisores y guarda.",
    "open-date-inferred": "Fecha de apertura estimada",
    "open-date-inferred.help":
      "El sistema anterior no tenía fecha de apertura; se estimó. Ingresa la fecha correcta y guarda.",
    "matter-code-collision": "Código del asunto repetido",
    "matter-code-collision.help":
      "El código que el formato del estudio da a este asunto ya es de otro asunto, así que quedó con otro código. Ajusta la numeración en Configuración › Numeración o habla con el administrador.",
    "duplicate-title": "Título repetido",
    "duplicate-title.help":
      "Otro asunto del cliente tenía el mismo título; se agregó el número del asunto. Ajusta el título y guarda.",
    "invalid-parent": "Asunto principal no vinculado",
    "invalid-parent.help":
      "No se pudo vincular el asunto principal del sistema anterior. Elígelo, si existe, y guarda.",
    "payor-duplicate": "Misma persona dos veces como pagadora",
    "payor-duplicate.help":
      "El sistema anterior tenía a esta persona dos veces como pagadora del asunto; se mantuvieron ambas filas en el acuerdo de facturación del asunto. Deja solo una y guarda el acuerdo.",
    "payor-fallback-to-client": "Pagador reemplazado por el cliente",
    "currency-not-iso": "Moneda antigua sin código ISO",
    "currency-not-iso.help":
      "La moneda del sistema anterior (al lado) no tiene código ISO 4217 en Tipos de cambio e índices, así que no se cambió por otra: la carga guardó la moneda predeterminada del estudio solo para no perder el acuerdo o el tarifario, que no se factura hasta que alguien la confirme. Elige la moneda (o marca Confirmar moneda) en el acuerdo y guarda, usa Confirmar moneda en el tarifario, o informa el código ISO de esa moneda en Tipos de cambio e índices › Monedas y vuelve a ejecutar la carga.",
    "billing-office-not-migrated": "Acuerdo sin oficina de facturación",
    "billing-office-not-migrated.help":
      "El sistema anterior no dio una oficina de facturación que exista aquí (al lado, el campo y el valor antiguos; vacío cuando el asunto no tenía oficina a facturar). El acuerdo no factura hasta tener una: elige la Oficina de facturación en el acuerdo y guarda, o trae la oficina en Listas de referencia y vuelve a ejecutar la carga.",
    "payment-terms-invalid": "Condiciones de pago con un valor inválido",
    "payment-terms-invalid.help":
      "Una línea de las condiciones de pago del sistema anterior (al lado: tipo y valor; D días después de la emisión, M día del mes, S día de la semana, SUGVENC días sin condiciones) estaba vacía o fuera de rango y no se trajo; el resto sí. Revisa las condiciones de pago en el cliente o en el acuerdo y guarda.",
    "rate-table-gap": "Mes sin tarifas en el tarifario",
    "rate-table-gap.help":
      "El sistema anterior no tenía tarifas de este tarifario en este mes; aquí vale la vigencia anterior. Revisa y, si hace falta, crea la vigencia del mes.",
    "personal-rate-category-differs": "Tarifa propia en otra categoría",
    "personal-rate-category-differs.help":
      "En el tarifario del sistema anterior, la fila del profesional estaba en otra categoría que la de su registro ese mes. Revisa el período del profesional o la excepción.",
    "matter-terms-gap": "Mes sin tarifas en el asunto",
    "matter-terms-gap.help":
      "El sistema anterior no tenía las tarifas del asunto en este mes; aquí siguen las del mes anterior. Revisa las tarifas del asunto.",
    "tariff-without-amount": "Tarifa horaria del asunto sin monto",
    "tariff-without-amount.help":
      "El asunto tenía tarifa horaria única o máxima sin el monto; aquí factura según el tarifario. Ingresa el monto en las tarifas del asunto si corresponde.",
    "overlapping-legacy-rules": "Excepciones superpuestas en el sistema anterior",
    "overlapping-legacy-rules.help":
      "Dos excepciones valían en el mismo mes; como el sistema anterior, quedó el mayor de cada campo. Revisa la excepción.",
    "valuation-no-rate": "Hora sin tarifa en el tarifario",
    "valuation-no-rate.help":
      "La categoría del profesional no tiene tarifa en el tarifario del asunto ese mes, pero el sistema anterior valorizó la hora. Completa el tarifario antes del cambio.",
    "valuation-currency": "Valor en otra moneda",
    "valuation-currency.help":
      "El sistema anterior valorizó el registro en otra moneda. Revisa el tarifario del asunto.",
    "valuation-differs": "Valor distinto del sistema anterior",
    "legacy-value-out-of-range": "Valor fuera de rango",
    "legacy-value-out-of-range.help":
      "Un valor del sistema anterior no cabe en los límites de LegalDesk y no se trajo; la fila queda en el archivo del sistema anterior. Ingresa el valor correcto en el registro.",
    "legacy-value-rounded": "Valor con más de 10 decimales",
    "legacy-value-rounded.help":
      "El valor del sistema anterior tenía más de 10 decimales y se redondeó a 10. El valor original está aquí; revísalo.",
    "valuation-legacy-missing": "Sin valor en el sistema anterior",
    "valuation-legacy-missing.help":
      "El sistema anterior no tenía el valor de este registro (por ejemplo, nunca se sincronizó con SISJURI). Revisa el valor calculado aquí antes del cambio.",
    "valuation-differs.help":
      "El valor calculado aquí difiere del que guardaba el sistema anterior (por ejemplo, un registro no revalorizado después de un cambio en el tarifario). Revísalo; Explicar tarifa en el asunto muestra cada paso.",
    "rate-table": "Tarifario",
    "rate-rule": "Excepción de tarifa",
    "matter-rate-terms": "Tarifas del asunto",
    "time-entry-valuation": "Valor del registro",
    "payor-fallback-to-client.help":
      "No se pudo traer el pagador del sistema anterior; el propio cliente quedó como pagador. Revisa los pagadores en el acuerdo de facturación del asunto y guarda.",
    professional: "Profesional",
    timeEntry: "Registro de horas",
    "scheduled-vacation": "Vacaciones programadas",
    "vacation-day-not-created": "Día de vacaciones sin registro",
    "vacation-day-not-created.help":
      "Las vacaciones aprobadas en el sistema anterior se programaron, pero este día no recibió registro (el valor dice el motivo). Resuelve el motivo y guarda las vacaciones de nuevo en Tiempo › Vacaciones: guardar crea los días que faltan.",
    "vacation-request-overlapped": "Vacaciones superpuestas a otras",
    "vacation-request-overlapped.help":
      "En el sistema anterior había dos solicitudes de vacaciones aprobadas con días en común. Los días en común quedaron en una sola; el valor es el período pedido. Revisa las vacaciones del profesional.",
    "vacation-template-matter-not-internal": "Asunto de la plantilla de vacaciones reemplazado",
    "vacation-template-matter-not-internal.help":
      "El asunto de la plantilla de vacaciones no es del cliente interno del estudio; los registros fueron al asunto de vacaciones de Configuración. Revisa los registros de las vacaciones.",
    "vacation-was-pending-approval": "Vacaciones que estaban en aprobación",
    "vacation-was-pending-approval.help":
      "En el sistema anterior estas vacaciones aún esperaban aprobación. Se programaron y sus registros están pendientes: aprobar o rechazar los registros las decide.",
    "vacation-template-unmapped": "Plantilla de vacaciones incompleta",
    "vacation-template-unmapped.help":
      "El asunto o el tipo de actividad de la plantilla de vacaciones no se trajo; se usaron los de Configuración. Revisa los registros de las vacaciones.",
    fixedFeeInstalment: "Cuota de honorario fijo",
    workGroup: "Grupo de trabajo",
    sharedEntry: "Registro compartido",
    narrativeShortcut: "Atajo de texto",
    "narrative-shortcut-duplicate-active": "Atajo activo repetido",
    "narrative-shortcut-duplicate-active.help":
      "En el sistema anterior había dos atajos activos con la misma abreviatura, distintos solo en mayúsculas o tildes. El primero sigue activo; este llegó inactivo. Cambia la abreviatura o déjalo inactivo, y guarda.",
    "narrative-shortcut-unexpandable": "Atajo que no se expande",
    "narrative-shortcut-unexpandable.help":
      "La abreviatura tiene un espacio u otro carácter que la descripción no trata como parte de una palabra, así que nunca se reemplaza. Usa letras, números, puntos, guiones o guiones bajos, y guarda.",
    "unknown-shared-status": "Estado del registro compartido desconocido",
    "unknown-shared-status.help":
      "En el sistema anterior este registro compartido tenía un estado que no es pendiente, aceptado ni rechazado. Llegó pendiente: el profesional lo acepta o lo rechaza en Registros compartidos.",
    "duplicate-shared-entry": "Registro compartido dos veces",
    "duplicate-shared-entry.help":
      "En el sistema anterior el mismo registro se compartió dos veces con el mismo profesional, y llegaron ambos. Acepta uno y rechaza el otro en Registros compartidos.",
    "work-group-unknown-professional": "Integrante no encontrado",
    "work-group-unknown-professional.help":
      "En el sistema anterior, el grupo tenía un integrante cuyo profesional no vino en la migración. Quedó afuera; si todavía es parte del grupo, agrégalo y guarda.",
    "work-group-unknown-role": "Función desconocida en el grupo",
    "work-group-unknown-role.help":
      "La función del profesional en el grupo no era Responsable ni Integrante en el sistema anterior; quedó como Integrante. Revisa la función y guarda el grupo.",
    "shared-person": "Persona con más de un profesional",
    "shared-person.help":
      "Otro profesional es la misma persona. Inactiva el registro que ya no se usa, o acepta el pendiente si ambos deben seguir.",
    "person-not-individual": "La persona no es física",
    "person-not-individual.help":
      "El profesional está vinculado a una persona jurídica o extranjera. Corrige el tipo de persona y guarda el profesional.",
    "history-gap": "Meses sin historial",
    "history-gap.help":
      "El historial mensual del sistema anterior no tenía esos meses; se extendió el período anterior. Revisa el historial y guarda.",
    "history-overlap": "Historial superpuesto",
    "history-overlap.help":
      "Dos registros del historial del sistema anterior cubrían los mismos meses; se mantuvo el que empieza después. Revisa y guarda.",
    "history-current-mismatch": "Historial distinto del registro",
    "history-current-mismatch.help":
      "El registro actual del sistema anterior difería del último mes del historial; los valores actuales inician un nuevo período. Revisa y guarda.",
    "history-category-missing": "Historial sin categoría",
    "history-category-missing.help":
      "Un mes del historial del sistema anterior no tenía categoría; se usó la categoría actual. Revisa y guarda.",
    "history-invalid-month": "Mes del historial ilegible",
    "history-invalid-month.help":
      "Un registro del historial tenía un mes no válido y no se trajo (sigue en el archivo del sistema anterior). Revisa y guarda.",
    "invalid-daily-hours": "Horas diarias fuera de rango",
    "invalid-daily-hours.help":
      "Las horas diarias estaban fuera de 0 a 24 y se ajustaron al límite. Ingresa el valor correcto y guarda.",
    "end-date-before-start-date": "Egreso anterior al ingreso",
    "end-date-before-start-date.help":
      "La fecha de egreso era anterior a la de ingreso; se usó la de ingreso. Para corregirla, reactiva e inactiva con la fecha correcta.",
    "end-date-in-future": "Fecha de egreso futura",
    "end-date-in-future.help":
      "El sistema anterior tenía una fecha de egreso futura; como allí, el profesional quedó inactivo. Para corregirlo, reactívalo e inactívalo con la fecha correcta cuando egrese.",
    "virtual-professional": "Profesional virtual",
    "virtual-professional.help":
      "Registro técnico que el sistema anterior usaba para la distribución gerencial. Inactívalo si no es una persona que registra horas.",
    "fractional-minutes": "Fracción de minuto",
    "fractional-minutes.help":
      "El tiempo trabajado tenía una fracción de minuto y se redondeó hacia arriba. Revisa y guarda el registro.",
    "fractional-billable-minutes": "Tiempo facturable con fracción de minuto",
    "fractional-billable-minutes.help":
      "El tiempo facturable (lo que se cobra al cliente) tenía una fracción de minuto y se redondeó hacia arriba. Revisa el valor en el registro.",
    "billable-minutes-out-of-range": "Tiempo facturable fuera de rango",
    "billable-minutes-out-of-range.help":
      "El tiempo facturable (lo que se cobra al cliente) era negativo o pasaba de 24 horas y se limitó a ese rango. Revisa el valor en el registro.",
    "fractional-productive-minutes": "Tiempo productivo con fracción de minuto",
    "fractional-productive-minutes.help":
      "El tiempo productivo (lo que cuentan los informes de productividad) tenía una fracción de minuto y se redondeó hacia arriba. Revisa el valor en la revisión por asunto.",
    "productive-minutes-out-of-range": "Tiempo productivo fuera de rango",
    "productive-minutes-out-of-range.help":
      "El tiempo productivo era negativo o pasaba de 24 horas y se limitó a ese rango. Revisa el valor en la revisión por asunto.",
    "productive-above-worked": "Tiempo productivo mayor que el trabajado",
    "productive-above-worked.help":
      "En el sistema anterior el tiempo productivo de este registro pasaba del tiempo trabajado, y se mantuvo así. Aquí solo puede llegar al tiempo trabajado: ajústalo en la revisión por asunto.",
    "zero-duration": "Sin tiempo",
    "zero-duration.help": "El registro no tenía tiempo trabajado. Ingresa el tiempo y guarda, o elimina el registro.",
    "duration-over-24h": "Más de 24 horas",
    "duration-over-24h.help":
      "El registro tenía más de 24 horas y se limitó a 24. Ingresa el tiempo correcto y guarda.",
    "narrative-missing": "Sin descripción",
    "narrative-missing.help": "El registro no tenía descripción. Describe el trabajo y guarda.",
    "narrative-too-long": "Descripción demasiado larga",
    "narrative-too-long.help": "La descripción superaba los 4.000 caracteres y se cortó. Revisa y guarda.",
    "on-open-legacy-prebill": "Estaba en una prefactura abierta del sistema anterior",
    "on-open-legacy-prebill.help":
      "El registro estaba en una prefactura aún abierta (número y estado al lado). Las prefacturas abiertas no se traen: el registro llegó pendiente de facturación, libre para facturarse en LegalDesk. Las observaciones de la prefactura antigua siguen en el archivo del sistema anterior. Acepta la pendiente después de revisarla.",
    "on-closed-legacy-prebill": "En una prefactura ya facturada del sistema anterior",
    "on-closed-legacy-prebill.help":
      "El registro estaba pendiente, pero en una prefactura ya facturada (o de estado desconocido; número y estado al lado). Para que nunca se cobre dos veces, llegó bloqueado. Revisa en el sistema anterior si se facturó y acepta la pendiente.",
    "payor-shares-not-100": "Los porcentajes de los pagadores no suman 100%",
    "payor-shares-not-100.help":
      "En la regla de facturación del sistema anterior, los porcentajes de los pagadores sumaban el valor al lado. El acuerdo queda listo para facturar solo cuando sumen 100%: ajusta los pagadores y guárdalo.",
    "payor-not-migrated": "Un pagador de la regla no se trajo",
    "payor-not-migrated.help":
      "Un pagador de la regla de facturación del sistema anterior (código al lado) no se trajo y quedó fuera. Si no se pudo traer ningún pagador de SISJURI, el acuerdo propio del asunto vuelve al pagador del asunto desde la próxima carga. Revisa los pagadores del acuerdo y guárdalo.",
    "payor-suggested-discount-not-applied": "Descuento sugerido del pagador no aplicado",
    "payor-suggested-discount-not-applied.help":
      "LegalDesk 12 tenía un descuento sugerido para este pagador (al lado) que nunca se aplicó a las facturas, por eso no se trajo. Para aplicarlo, ingrésalo como descuento del pagador en el acuerdo y guárdalo; si no, solo guarda el acuerdo.",
    "payor-suggested-terms-not-applied": "Moneda o idioma sugerido del pagador no aplicado",
    "payor-suggested-terms-not-applied.help":
      "LegalDesk 12 tenía una moneda o idioma sugerido para este pagador (al lado) que nunca se aplicó a las facturas, por eso no se trajo. Para aplicarlo, ingrésalo en los valores propios del pagador en el acuerdo y guárdalo; si no, solo guarda el acuerdo.",
    "arrangement-member-differs": "Asunto agrupado con datos distintos del asunto principal",
    "arrangement-member-differs.help":
      "En SISJURI el asunto estaba agrupado bajo un asunto principal, y el acuerdo de facturación del grupo tomó los datos del principal. La moneda, los idiomas, los pagadores o la oficina de facturación (ORGNCODIG) de este asunto eran distintos (al lado). Si la oficina de facturación es distinta, los borradores de este asunto se numeran en la serie de la oficina de facturación del acuerdo, no en la del asunto. Revisa el acuerdo y guárdalo.",
    "payor-repeated": "El mismo pagador dos veces",
    "payor-repeated.help":
      "En SISJURI dos direcciones del cliente (al lado) eran de la misma persona. Para no juntarlas, los pagadores del acuerdo de facturación quedaron como estaban. Ingresa los pagadores correctos en el acuerdo y guárdalo.",
    "invoice-copy-not-migrated": "Copia de la factura a una dirección que no se trajo",
    "invoice-copy-not-migrated.help":
      "El asunto enviaba una copia de sus facturas a una dirección (código al lado) que no se trajo. Agrega el destinatario a los contactos de facturación del acuerdo y guárdalo.",
    "coverage-left-on-rule": "Asunto quedó en un acuerdo que ya no lo factura",
    "coverage-left-on-rule.help":
      "La regla de facturación del sistema anterior (al lado) dejó de facturar este asunto, pero el asunto no tiene un acuerdo propio al cual volver: sus registros siguen en ese acuerdo, que ya no factura. Cambia el acuerdo en la tarjeta Facturación del asunto.",
    "legacy-rule-not-applied": "Regla de facturación de LegalDesk 12 no traída",
    "legacy-rule-not-applied.help":
      "El asunto estaba en una regla de facturación de LegalDesk 12 (al lado), pero el despacho facturaba con SISJURI y LegalDesk 12 nunca facturó con esa regla. La regla no se trajo (queda en el archivo del sistema anterior); el asunto tiene su acuerdo de facturación de SISJURI. Acepta la pendiente después de revisarla.",
    "group-member-own-payors": "El asunto hijo tenía pagadores propios en SISJURI",
    "group-member-own-payors.help":
      "El asunto es hijo de un asunto principal y se factura con el acuerdo de facturación del principal. En SISJURI se facturaba a sus propios pagadores (direcciones y porcentajes al lado), distintos de los del principal. Revisa los pagadores del acuerdo antes del cambio de sistema y acepta la pendiente.",
    "payor-billing-office-differs": "Pagador con oficina de facturación propia en SISJURI",
    "payor-billing-office-differs.help":
      "En SISJURI, a un pagador de este asunto (dirección y oficina al lado) lo facturaba una oficina que aquí no recibió. O esa oficina no se trajo: tráela en Listas de referencia y ejecuta la precarga de nuevo, y el pagador pasa a facturarse desde ella (mientras tanto, la precarga no puede aceptarse); o el pagador era propio de este asunto hijo, que aquí se factura con el acuerdo del asunto principal y sus pagadores (tampoco se puede aceptar la precarga hasta resolverlo con el equipo de migración). Revisa la oficina de facturación de cada pagador en el acuerdo.",
    "group-mother-not-migrated": "El asunto principal del grupo no se trajo",
    "group-mother-not-migrated.help":
      "El asunto principal del grupo de SISJURI (al lado, con el motivo) no se trajo aquí. Los asuntos del grupo quedaron juntos en un acuerdo de facturación con los datos del principal. Revisa el acuerdo y guárdalo.",
    "method-terms-invalid": "Condición del mixto o del valor mínimo inválida",
    "method-terms-invalid.help":
      "El valor del sistema anterior que se muestra (horas o porcentaje del excedente) está fuera de rango, así que la franquicia del mixto o el cálculo del valor mínimo quedó en blanco. Complétalo en el acuerdo de facturación y guarda.",
    "correction-terms-incomplete": "Actualización del fijo incompleta",
    "correction-terms-incomplete.help":
      "El sistema anterior actualizaba este honorario fijo, pero la actualización no se puede calcular: falta el índice o la tabla de conversión (o no se trajo), o la periodicidad o la fecha base está en blanco. El acuerdo vino sin actualización. Complétala en el acuerdo de facturación y guarda.",
    "correction-periodicity-under-a-year": "Actualización del fijo en menos de 12 meses",
    "correction-periodicity-under-a-year.help":
      "El sistema anterior actualizaba este honorario fijo con periodicidad menor de 12 meses. La Ley brasileña 10.192/2001, art. 2, § 1, declara nula la actualización con periodicidad inferior a un año en contratos en Brasil. El acuerdo mantuvo esa periodicidad: revisa el contrato y guarda el acuerdo.",
    "fixed-terms-invalid": "Condición del fijo fuera de rango",
    "fixed-terms-invalid.help":
      "Un dato del honorario fijo del sistema anterior (que se muestra) no cabe en el acuerdo de facturación: periodicidad fuera de 1 a 120 meses o monto base no positivo (quedaron en blanco), o descripción de la cuota de más de 200 caracteres (quedaron los primeros 200). Revísalo en el acuerdo de facturación y guarda.",
    "matter-discount-invalid": "Descuento del asunto fuera de rango",
    "matter-discount-invalid.help":
      "El descuento del asunto en SISJURI (al lado) está fuera de −99,99% a 100%: el asunto llegó sin descuento. Ingresa el descuento correcto en el acuerdo de facturación y guárdalo.",
    "instalment-not-offered-in-legacy": "Cuota que SISJURI no ofrecía para facturar",
    "instalment-not-offered-in-legacy.help":
      "La cuota está pendiente, pero su asunto en SISJURI (estado al lado) no estaba listo para facturar el fijo: no era de honorario fijo, tenía los honorarios cerrados, el registro no era definitivo o estaba en revisión. Vino pendiente y puede ir a una prefactura. Revisa si todavía debe cobrarse y acepta la incidencia, o elimina la cuota.",
    "instalment-on-open-legacy-draft": "Cuota en un borrador de factura abierto en SISJURI",
    "instalment-on-open-legacy-draft.help":
      "La cuota estaba en un borrador de factura todavía abierto en SISJURI (oficina y número al lado). Vino pendiente y LegalDesk la facturará. Emite o cancela el borrador en SISJURI antes del cambio de sistema, para no facturarla dos veces, y acepta la incidencia.",
    "instalment-billed-without-invoice": "Cuota facturada sin factura",
    "instalment-billed-without-invoice.help":
      "En SISJURI la cuota figuraba como facturada, pero sin ninguna factura válida vinculada. Para no cobrarla nunca dos veces, vino como facturada. Revísala en SISJURI y acepta la incidencia.",
    "instalment-situation-unknown": "Estado de la cuota desconocido",
    "instalment-situation-unknown.help":
      "El estado de la cuota en SISJURI (al lado) no es pendiente, facturada ni dada de baja. Para no cobrarla nunca dos veces, vino como facturada. Revísala en SISJURI y acepta la incidencia.",
    "instalment-currency-differs": "Moneda del fijo distinta de la del acuerdo",
    "instalment-currency-differs.help":
      "La moneda del honorario fijo del asunto en SISJURI (al lado) es distinta de la del acuerdo de facturación. El monto de la cuota vino tal cual, en la moneda del acuerdo. Revisa el monto o la moneda del acuerdo.",
    "instalment-outside-coverage": "Cuota fuera del período del acuerdo",
    "instalment-outside-coverage.help":
      "Ningún acuerdo facturaba los honorarios del asunto en el mes de referencia de la cuota (al lado). Quedó en el acuerdo más cercano en el tiempo. Revisa el acuerdo de la cuota.",
    "instalment-on-open-legacy-prebill": "Cuota en una prefactura abierta del sistema anterior",
    "instalment-on-open-legacy-prebill.help":
      "La cuota estaba en una prefactura aún abierta (número y estado al lado). Las prefacturas abiertas no se traen: la cuota llegó pendiente, libre para facturarse en LegalDesk. Acepta la pendiente después de revisarla.",
    "instalment-on-closed-legacy-prebill": "Cuota en una prefactura facturada o desconocida",
    "instalment-on-closed-legacy-prebill.help":
      "La cuota estaba en una prefactura facturada (o de estado desconocido) sin estar marcada como cobrada, o no se encontró la prefactura. Para que nunca se cobre dos veces, llegó como facturada. Revisa en el sistema anterior y acepta la pendiente.",
    "instalment-value-rounded": "Importe de la cuota redondeado",
    "instalment-value-rounded.help":
      "El sistema anterior guardaba el importe con más de dos decimales (importe original al lado); se redondeó a centavos. Revisa el importe de la cuota.",
    "instalment-value-not-positive": "Cuota sin importe",
    "instalment-value-not-positive.help":
      "El importe base de la cuota era cero o negativo. Indica el importe correcto en el acuerdo de facturación.",
    "instalment-corrected-not-positive": "Importe ajustado de la cuota cero o negativo",
    "instalment-corrected-not-positive.help":
      "El importe ajustado de la cuota en el sistema anterior era cero o negativo (al lado) y no se usó; vale el importe base. Revisa la cuota.",
    "instalment-due-date-repaired": "Vencimiento de la cuota completado",
    "instalment-due-date-repaired.help":
      "La cuota no tenía fecha de vencimiento; se usó el fin (o el inicio) de su período de referencia. Revisa el vencimiento en el acuerdo de facturación.",
    "instalment-flagged-success": "Cuota marcada como éxito en SISJURI",
    "instalment-flagged-success.help":
      "En SISJURI esta cuota tenía la marca de éxito, pero se facturaba como una cuota común del honorario fijo. Se trajo como cuota del acuerdo de facturación. Si es un honorario de éxito, elimina la cuota y registra el éxito en el asunto.",
    "instalment-removed-in-legacy": "Cuota eliminada en el sistema anterior",
    "instalment-removed-in-legacy.help":
      "La cuota se trajo antes, pero ya no existe en el sistema anterior. Sigue pendiente aquí: elimínala en el acuerdo de facturación si no debe cobrarse.",
    "coverage-conflict": "Asunto en dos reglas de facturación",
    "coverage-conflict.help":
      'El asunto estaba en dos reglas del sistema anterior (al lado). Quedó en la creada más recientemente. Si corresponde a la otra, cámbialo en la tarjeta de Facturación del asunto, "Cambiar acuerdo…".',
    "arrangement-created": "Asunto sin regla de facturación",
    "arrangement-created.help":
      "El asunto no estaba en ninguna regla del sistema anterior: quedó con un acuerdo propio, con el cliente como pagador. Revísalo y guárdalo, o mueve el asunto al acuerdo correcto.",
    "unknown-approval-status": "Aprobación desconocida",
    "unknown-approval-status.help":
      "La situación de aprobación del sistema anterior no se conoce; el registro quedó pendiente de aprobación. Acepta la pendencia después de revisarlo.",
    "unknown-billing-status": "Estado desconocido",
    "unknown-billing-status.help":
      "El estado de facturación del sistema anterior es desconocido; el registro quedó bloqueado como facturado. Acepta el pendiente si es correcto.",
    "payor-address": "Dirección de cobro no encontrada",
    "payor-address.help":
      "No se encontró la dirección de cobro del pagador; se usó su dirección principal. Revísala en el acuerdo de facturación del asunto y guarda.",
  },
});

export type DataIssueMessages = (typeof dataIssueMessages)["pt-BR"];

/** The message key of a code: the "truncated-*" and payor-address codes share one wording each. */
export function issueKey(code: string): keyof DataIssueMessages & string {
  const key = code.startsWith("truncated-")
    ? "truncated"
    : code === "payor-contact-address-of-other-person" || code === "payor-address-not-found"
      ? "payor-address"
      : code;
  return key as keyof DataIssueMessages & string;
}

/** A record type's name as the Data Issues screen says it, falling back to the type itself. */
export function entityLabel(m: DataIssueMessages, entity: string): string {
  return (
    (
      {
        person: m.person,
        client: m.client,
        matter: m.matter,
        office: m.office,
        "firm-holiday": (m as Record<string, string>)["firm-holiday"],
        professional: m.professional,
        "time-entry": m.timeEntry,
        "work-group": m.workGroup,
        "shared-entry": m.sharedEntry,
        "narrative-shortcut": m.narrativeShortcut,
        "fixed-fee-instalment": m.fixedFeeInstalment,
      } as Record<string, string>
    )[entity] ??
    (m as Record<string, string>)[entity] ??
    entity
  );
}

/** The label and guidance of a code, falling back to the code itself for one this screen doesn't know yet. */
export function describeIssue(m: DataIssueMessages, code: string): { label: string; help: string } {
  const key = issueKey(code);
  const label = (m as Record<string, string>)[key];
  const help = (m as Record<string, string>)[`${key}.help`];
  return { label: label ?? code, help: help ?? "" };
}

export type DataIssue = {
  id: string;
  entity: string;
  recordId: string;
  code: string;
  status: "Open" | "Resolved" | "Accepted";
  legacyId: string | null;
  legacyValue: string | null;
  raisedAt: string;
  closedAt: string | null;
  closedBy: string | null;
  note: string | null;
};

/** A legacy value as the screen shows it: the token "current" (the record's current value, in a missing-entry issue) in the User's language. */
export function legacyValueText(m: DataIssueMessages, value: string | null | undefined): string | null {
  return value ? value.replace(/\bcurrent\b/g, m.legacyCurrent) : null;
}
