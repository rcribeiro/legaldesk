# Relatório de migração

Quando o escritório migra do sistema anterior para o LegalDesk, a equipe de migração executa primeiro uma **varredura de prontidão** (que confere tudo sem gravar nada) e depois a **pré-carga** (que traz o histórico e pode ser repetida até a virada). Cada execução fica registrada e aparece nesta tela, em **Administração › Relatório de migração**. Apenas administradores do escritório a veem.

## O que o relatório mostra

- **Situação:** se a execução terminou e se algum registro ficou para trás. Registros que ficaram para trás **bloqueiam a virada**.
- **Conferência de registros:** para pessoas, clientes e casos, quantos registros foram lidos no sistema anterior e quantos foram criados, atualizados, unificados (cadastros que o escritório já uniu a outro) ou não migrados. A soma sempre tem de fechar; a coluna **Confere** mostra isso. Abaixo, os totais no novo sistema (em andamento, encerrados, confidenciais…).
- **Tabelas do sistema anterior:** cada linha das tabelas que o LegalDesk assume é guardada no **arquivo do sistema anterior**, com todas as colunas. Clique em **Mostrar tabelas** para ver, por tabela, as linhas lidas e guardadas e quais colunas já são usadas pelo novo sistema.
- **Registros que ficaram para trás:** o motivo e os códigos no sistema anterior, para corrigir lá antes da próxima execução. A tela mostra os 20 primeiros de cada motivo; **Baixar lista completa** traz todos numa planilha.
- **Pendências de cadastro:** por tipo, quantas surgiram na execução e quantas continuam em aberto agora. **Ver pendências** abre a lista já filtrada. O escritório decide se corrige antes ou depois da virada.
- **Divergências intencionais:** as diferenças aprovadas entre o sistema anterior e o LegalDesk que afetaram os seus dados, com a explicação e onde foi decidida.
- **Execuções:** o histórico de todas as execuções. Clique em **Ver** para abrir uma anterior.

## Conferência de valores das horas

Na pré-carga, o LegalDesk calcula o valor de cada lançamento de horas trazido do sistema anterior, com as tabelas de honorários, os honorários dos casos e as exceções que vieram com ele, e compara com o valor que o SISJURI guardava. A seção **Valorização** (para quem pode ver valores de faturamento) mostra quantos lançamentos deram o mesmo valor e cada diferença:

- **explicadas** (avisos): só arredondamento; valor zero no sistema anterior, que deixava a hora sem valor quando não achava o valor-hora; valor-hora próprio do profissional numa categoria diferente da do seu cadastro; lançamento já faturado, que mantém o valor do sistema anterior;
- **a conferir** (pendências de cadastro em [Pendências de cadastro](/data-issues)): hora sem valor na tabela, moeda diferente, lançamento sem valor no sistema anterior ou qualquer outro valor diferente, por exemplo um lançamento que o sistema anterior não revalorizou depois de uma mudança na tabela.

Os totais por moeda dos lançamentos ainda não faturados mostram quanto cada sistema faturaria depois da virada, e a lista a conferir pode ser exportada. Resolva as pendências a conferir antes de aceitar.

## Conferência das pré-faturas

Na pré-carga, o LegalDesk também refaz as contas das pré-faturas do SISJURI: cada uma **aberta** hoje e cada uma **faturada nos últimos 12 meses**. Ele usa os mesmos lançamentos e os mesmos termos da pré-fatura (o desconto padrão do caso, os percentuais dos pagadores e o desconto distribuído na emissão) e compara, por caso, por pagador e no total. A seção **Pré-faturas** mostra (os valores, só para quem pode ver valores de faturamento):

- **mesmos valores**: a conta deu igual, centavo a centavo;
- **explicadas** (avisos): um centavo entre pagadores (o SISJURI arredondava a parte de cada pagador separadamente; aqui as partes sempre somam o total e o centavo que sobra vai para a maior parte); um centavo de um desconto distribuído entre casos, que o SISJURI não devolvia; honorários digitados na emissão, quando o valor calculado aqui é o que o SISJURI tinha calculado antes da digitação; desconto padrão que mudou depois da pré-fatura; e diferenças que vêm só de lançamentos cujo valor já foi explicado na conferência de valores das horas;
- **a conferir**: um lançamento da pré-fatura que não foi trazido, uma revisão feita no LegalDesk 12 que ainda não tinha chegado ao SISJURI, um total de caso diferente da soma dos seus lançamentos, valores das horas ainda a conferir, ou qualquer outra diferença;
- **fora da conferência**: pré-faturas que esta versão ainda não recalcula, apenas contadas: honorário misto, honorário fixo ainda não faturado, serviços tabelados, teto num honorário fixo, lançamentos em outra moeda (conversão), honorário fixo de um caso que não foi trazido ou pré-faturas sem honorários.

Uma pré-fatura de honorário fixo já faturada é conferida pelas parcelas que ela faturou; as horas ligadas a ela foram faturadas a zero, junto com a parcela.

Numa pré-fatura aberta, o SISJURI ainda não tinha dividido os valores entre os pagadores: a coluna do sistema anterior mostra a divisão pela regra dele, marcada como **prevista**. Em **Cadastro migrado**, a seção conta as pré-faturas cujo caso tem, na regra de faturamento trazida, um desconto diferente do caso no SISJURI, e as que juntavam casos que ficaram em regras diferentes: confira essas regras antes de faturar. Cada pré-fatura a conferir abre os seus casos, pagadores e lançamentos diferentes, e a lista pode ser exportada.

## Regras, pré-faturas e minutas do sistema anterior

- **Regras de faturamento:** cada regra do sistema anterior vira uma regra de faturamento, com os seus pagadores e os seus casos. Só regras ativas recebem casos. Um caso que estava em duas regras ativas fica, para cada tipo de lançamento, na criada por último, com a pendência **Caso em duas regras de faturamento**; um caso que não estava em nenhuma fica com uma regra própria, com a pendência **Caso sem regra de faturamento**. Nenhuma das duas bloqueia a virada.
- **Pré-faturas abertas não são trazidas.** Os lançamentos de uma pré-fatura ainda aberta (pendente, revisada, em análise…) chegam como **pendentes de faturamento**, liberados para serem faturados no LegalDesk, com a pendência **Estava em pré-fatura aberta no sistema anterior**. O tempo revisado vem no próprio lançamento; as observações da pré-fatura antiga continuam no arquivo do sistema anterior. Um lançamento pendente numa pré-fatura **já faturada** vem bloqueado, para nunca ser cobrado duas vezes, com a pendência **Em pré-fatura já faturada no sistema anterior**. A varredura conta as pré-faturas abertas por situação, para o escritório planejar o último fechamento no sistema anterior.
- **Minutas enviadas ao cliente e ainda não faturadas bloqueiam a virada.** O cliente já recebeu número e valor: fature ou cancele a minuta no sistema anterior antes da última execução.

## Aceitar o relatório

Na virada, o escritório confere e aceita o relatório da última pré-carga (ou do delta):

1. Confira as seções acima. Use **Imprimir** para gerar um PDF, se quiser guardá-lo ou assiná-lo à mão.
2. Em **Aceite do relatório**, digite o seu nome completo e, se quiser, o cargo e uma observação.
3. Marque **Conferi este relatório e o aceito em nome do escritório** e clique em **Aceitar relatório**.

O aceite fica registrado com o seu usuário, a data e a hora, e **não pode ser alterado**. Uma varredura de prontidão não é aceita; um relatório com registros que ficaram para trás também não — a tela diz o motivo quando o botão está desabilitado.
