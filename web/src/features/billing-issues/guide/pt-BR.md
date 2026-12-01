# Pendências de faturamento

Uma **pendência de faturamento** é algo que impede o escritório de faturar corretamente um trabalho. O LegalDesk não fatura errado nem deixa o trabalho para trás em silêncio: ele registra a pendência, diz a causa e mostra onde corrigir. Fica em **Faturamento › Pendências de faturamento**.

## O que aparece hoje

- **Lançamentos sem regra de faturamento**: um caso tem lançamentos ainda não faturados de um tipo (honorários, tabelado, despesas ou êxito) num mês que nenhuma [regra de faturamento](/billing-arrangements) cobre. Eles não vão para nenhuma pré-fatura até que uma regra os cubra. A pendência é aberta assim que o lançamento é salvo e também na conferência de toda noite.
- **Regra criada automaticamente**: um caso ficou sem nenhuma regra (por exemplo, por uma falha ao criá-lo) e o LegalDesk criou a regra própria dele. Abra a regra, confira pagadores e condições e salve: a pendência se resolve.

Quando a emissão de pré-faturas chegar, ela também registra aqui o que impedir a pré-fatura de uma regra (por exemplo, uma categoria sem valor na tabela de honorários ou descontos maiores que o valor). Nesse caso a regra inteira fica sem pré-fatura, e as demais seguem normalmente.

## Onde corrigir

Cada pendência diz **onde corrigir**. Use **Ações › Corrigir** para ir direto à tela:

- Lançamentos sem regra: o caso, no quadro **Faturamento**, com **Trocar regra…**. Assim que uma regra cobrir o mês, a pendência se resolve sozinha. Ela também se resolve quando os lançamentos saem desse mês ou são faturados.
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
