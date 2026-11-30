# Casos

O caso é a unidade de trabalho e de faturamento de um cliente: nele se lançam horas, despesas e faturas. Cada caso tem um número (sequencial por cliente), um título único para o cliente e uma situação (Em andamento ou Encerrado).

## Abrir um caso

1. Em **Casos**, clique em **Novo caso** (ou, na tela do cliente, em **Novo caso**).
2. Escolha o **cliente** e informe o **título**. Se quiser, indique o **caso principal**.
3. Clique em **Salvar**. O número é gerado automaticamente.

Clientes encerrados, ou que não aceitam novos casos, não podem receber casos novos.

## Pagadores

Sem pagadores informados, o próprio cliente paga 100%. Para dividir o faturamento, adicione **pagadores** e informe o percentual de cada um: a soma deve ser exatamente 100%. Cada pessoa aparece uma vez.

## Encerrar, bloquear e inativar

- **Encerrar/Reabrir** exige motivo e fica no histórico.
- **Bloquear horas** ou **Bloquear despesas** impede novos lançamentos sem encerrar o caso; também exige motivo.
- **Inativar** só esconde o caso das listas de seleção.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, os casos com lançamento de horas bloqueado abertos a partir de 2024: _Lançamento de horas bloqueado é igual a Sim_ e _Data de abertura é a partir de 01/01/2024_.
