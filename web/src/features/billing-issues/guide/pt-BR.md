# Pendências de faturamento

Uma **pendência de faturamento** é algo que impede o escritório de faturar corretamente um trabalho. O LegalDesk não fatura errado nem deixa o trabalho para trás em silêncio: ele registra a pendência, diz a causa e mostra onde corrigir. Fica em **Faturamento › Pendências de faturamento**.

## O que aparece hoje

- **Lançamentos sem regra de faturamento**: um caso tem lançamentos ainda não faturados de um tipo (honorários, tabelado, despesas ou êxito) num mês que nenhuma [regra de faturamento](/billing-arrangements) cobre. Eles não vão para nenhuma pré-fatura até que uma regra os cubra. A pendência é aberta assim que o lançamento é salvo e também na conferência de toda noite.
- **Caso filho fora da regra do caso principal**: um caso filho é faturado pelas regras do caso principal, mas um tipo de lançamento dele não pôde ser movido para a regra do caso principal na verificação noturna (por exemplo, porque o mês já está numa pré-fatura). Troque a regra no cartão Faturamento: a pendência se resolve na verificação seguinte.
- **Regra criada automaticamente**: um caso ficou sem nenhuma regra (por exemplo, por uma falha ao criá-lo) e o LegalDesk criou a regra própria dele. Abra a regra, confira pagadores e condições e salve: a pendência se resolve.

A geração de pré-faturas também registra aqui o que impede a pré-fatura de uma regra. Nesse caso a **regra inteira fica sem pré-fatura**, e as demais do lote seguem normalmente. Ela junta todas as causas que encontra de uma vez, para você corrigir tudo numa passada:

- **Sem valor na tabela**, **sem período do profissional** ou **caso sem tabela de honorários**: algum lançamento não tem valor-hora. A pendência diz quantos lançamentos e profissionais.
- **Moedas diferentes**: as horas de um caso estão em tabelas de moedas diferentes; use uma tabela só por caso.
- **Câmbio não cadastrado**: a pré-fatura precisa converter um valor (horas de uma tabela em outra moeda, parcela, valor mínimo, limite ou pagador em outra moeda) e não há cotação do par no dia anterior à geração nem nos dias úteis antes dele. A pendência diz o par e o dia; informe a cotação em Cotações e índices e gere de novo.
- **Descontos maiores que o valor**: os descontos da regra passariam do valor dos honorários.
- **Regra incompleta**, **honorário fixo incompleto** ou **parcela sem aprovação**: falta algo na regra, ou a regra exige aprovar as parcelas e uma que vence no período ainda não foi aprovada.
- **Horas aguardando revisão por caso**: o escritório ligou **Segurar pré-faturas até a revisão por caso** (em Configurações) e algum lançamento do período ainda não foi revisado.
- **Valores dos lançamentos em atualização**: uma mudança de valor-hora ainda estava sendo aplicada; gere de novo em alguns minutos.
- **Índice de correção sem valor**: a regra corrige o fixo por um índice e falta o valor de um mês que a correção precisa. A pendência diz o índice e os meses; informe ou importe o valor em Cotações e índices e gere de novo. Um mês sem valor nunca conta como 0%.
- **Forma de cobrança ainda não disponível**: pendência de versões anteriores, quando a correção do fixo ainda não era calculada. Hoje todas as formas de cobrança são atendidas, e essas pendências foram resolvidas automaticamente.
- **Muitos períodos de valor mínimo de uma vez**: mais de três períodos terminaram sem ser cobrados (a referência inicial do fixo está no passado). Na regra, use **Cobrar os períodos** ou mude a referência inicial.
- **Limite do contrato esgotado**: todo o limite geral da regra já foi faturado ou está em pré-faturas abertas, e o escritório não emite pré-fatura com o limite esgotado (**Configurações › Limites**). As horas continuam a faturar. Aumente o limite na regra, cancele uma pré-fatura que reservou parte dele (o valor volta ao limite) ou ligue a emissão com limite esgotado: a pré-fatura sai zerada e fatura as horas.
- **Consumo do limite trazido do sistema anterior a conferir**: o limite geral veio do sistema anterior, mas o quanto já foi faturado lá ainda não foi trazido; até a próxima carga, a regra não é faturada, para não cobrar acima do limite.
- **Saldos do limite não conferem**: a conferência de toda noite soma os movimentos do limite de cada regra; quando o total não bate com o consumido ou com o saldo a faturar que a regra mostra, abre esta pendência. Nada é corrigido sozinho: avise o suporte. Quando os valores voltam a conferir, ela se resolve.
- **Moeda trazida sem código ISO a confirmar**: a moeda da regra, ou de uma tabela de honorários que os casos dela usam, veio do sistema anterior sem código ISO, e a carga guardou a moeda padrão do escritório só para não perder o registro. A regra não é faturada até alguém confirmar: na regra, escolha a moeda ou marque **Confirmar moeda** e salve; na tabela, use **Confirmar moeda**. Salvar outra coisa na regra não confirma a moeda.

Corrigida a causa, a próxima geração de pré-faturas dessa regra a gera e a pendência se resolve sozinha.

## Onde corrigir

Cada pendência diz **onde corrigir**. Use **Ações › Corrigir** para ir direto à tela:

- Lançamentos sem regra: o caso, no quadro **Faturamento**, com **Trocar regra…**. Assim que uma regra cobrir o mês, a pendência se resolve sozinha. Ela também se resolve quando os lançamentos saem desse mês ou são faturados.
- Caso filho fora da regra do caso principal: o cartão Faturamento do caso.
- Regra criada automaticamente: a própria regra de faturamento.

O caso também avisa no quadro **Faturamento** quais meses estão sem regra, com um link para as pendências dele.

## Verificar de novo

**Ações › Verificar de novo** confere na hora o caso da pendência, sem esperar a conferência da noite. A tela diz se a pendência foi resolvida ou continua aberta. Como pode reabrir ou resolver pendências, é de quem pode descartá-las.

## Descartar e reabrir

Se o trabalho não é para faturar agora (por exemplo, "Cliente pediu para não faturar este mês"), use **Ações › Descartar** e informe o motivo. A pendência sai da aba **Abertas** e fica em **Descartadas**, com quem descartou, quando e por quê.

- O descarte vale para os lançamentos que existiam quando você descartou. Se depois algum lançamento desse caso, tipo e mês for **incluído ou alterado**, a pendência é **reaberta** sozinha, mesmo que agora haja menos lançamentos, para ninguém perder trabalho novo.
- Se uma regra passar a cobrir o mês (ou os lançamentos forem faturados), a pendência descartada fica **Resolvida**, e o histórico guarda o descarte e o motivo.
- **Ações › Reabrir** volta uma pendência descartada para **Abertas**.
- **Ações › Histórico** mostra tudo o que aconteceu com a pendência: quando abriu, quem descartou e com que motivo, quando foi reaberta ou resolvida.

## Quem vê e quem descarta

- Ver a lista: perfis com a permissão **Consultar pendências de faturamento** (de fábrica, Faturista, Sócio revisor e Administrador de faturamento; o Administrador sempre).
- Descartar, reabrir e verificar de novo: perfis com **Descartar e reabrir pendências de faturamento** (de fábrica, o Faturista; o Administrador sempre).

O Administrador do escritório pode mudar isso em **Administração › Perfis**.

## No Início

O widget **Pendências de faturamento** mostra quantas pendências estão abertas, por tipo. Clique num tipo para abrir a lista filtrada por ele.

## Filtrar e exportar

- **Abas**: Abertas, Resolvidas, Descartadas e Todas, cada uma com a quantidade.
- **Por tipo**: clique num tipo para ver só ele; clique de novo para tirar o filtro.
- **Cliente**: escolha um cliente no campo ao lado dos filtros.
- **Filtro avançado**: caso, tipo de lançamento, mês, data de abertura, quem abriu e quantidade de lançamentos. Cada condição vira uma etiqueta; clique no × para tirá-la.
- A lista mostra as mais recentes primeiro. Use **Mais antigas** e **Mais recentes** para passar de página.
- **Exportar** gera um arquivo CSV (abre no Excel) com as pendências do filtro e da aba atuais. Arquivos grandes são preparados em segundo plano e ficam em [Minhas exportações](/exports).
