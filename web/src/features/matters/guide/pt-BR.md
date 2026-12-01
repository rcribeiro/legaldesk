# Casos

O caso é a unidade de trabalho e de faturamento de um cliente: nele se lançam horas, despesas e faturas. Cada caso tem um número e um **código** (por exemplo, 1023/7, o código do cliente e o número; o formato e se a numeração é por cliente ou única para o escritório são definidos em Administração › Configurações › Numeração), um título único para o cliente e uma situação (Em andamento ou Encerrado).

## Abrir um caso

Só perfis com a permissão **Cadastrar e alterar casos** abrem e alteram casos; nos perfis que já vêm prontos, o Faturista, o Administrador de faturamento e o Administrador. Os demais consultam os casos.

1. Em **Casos**, clique em **Novo caso** (ou, na tela do cliente, em **Novo caso**).
2. Escolha o **cliente** e informe o **título**. Se quiser, indique o **caso principal**.
3. Clique em **Salvar**. O número é o próximo da sequência; se o escritório permite digitar o código, informe-o em **Número do caso** (ele precisa estar livre) ou deixe em branco.

Clientes encerrados, ou que não aceitam novos casos, não podem receber casos novos.

## Responsáveis e classificação

Em **Responsáveis e classificação**:

- **Sócio responsável:** um sócio ativo, ou um profissional ativo marcado como **revisor**. Um caso novo começa com o sócio responsável do cliente; você pode trocá-lo.
- **Solicitante** (quem pediu a abertura do caso) e **originador** (quem trouxe o trabalho): qualquer profissional ativo.
- **Revisor do caso:** revisa os lançamentos do caso antes do faturamento; um sócio, ou um profissional marcado como revisor.
- **Unidade do escritório**, **área jurídica** e **subárea:** vêm de **Administração › Tabelas de apoio**. Escolha antes a área: a subárea pertence a ela.

O caso mantém esses valores quando um profissional depois sai ou deixa de ser sócio, ou quando um item é desativado; para escolhê-los de novo, eles precisam estar ativos. Todos os campos são opcionais; o escritório pode torná-los obrigatórios no layout da tela.

Na lista, o **Filtro avançado** oferece cada um deles; a lista ordena pelos nomes da unidade, da área e da subárea, mas não pelo nome de um profissional. A exportação traz todos, com siglas e nomes.

Na migração do LegalDesk 12, esses campos vêm da unidade, da área e da subárea jurídica do caso e dos profissionais responsável, solicitante, originador e revisor. Um valor que a migração não encontra deixa o campo vazio e aparece como **pendência de cadastro** com o valor anterior: escolha o certo e salve.

## Faturamento e pagadores

Ao salvar um caso novo, ele recebe a sua própria **regra de faturamento**: ela fatura honorários, tabelado, despesas e êxito do caso a partir do mês de abertura, com o cliente pagando 100% no endereço principal. Os **pagadores** e seus percentuais ficam na regra, não no caso: veja o guia de Regras de faturamento.

O quadro **Faturamento**, na tela do caso, mostra que regra fatura cada tipo de lançamento neste mês. Um tipo sem regra aparece como **Não coberto** e não será faturado. Use **Trocar regra…** para passar um tipo de lançamento para outra regra do mesmo cliente a partir de um mês, por exemplo para faturar as despesas de vários casos juntas.

Na lista de casos, a coluna **Regra de faturamento** mostra que regra fatura cada caso neste mês, com um link para ela. Quando os tipos de lançamento são faturados por regras diferentes (por exemplo, as despesas por uma regra que junta vários casos), aparecem todas, cada uma com os tipos que fatura. **Sem regra de faturamento** quer dizer que nada do caso está coberto neste mês. No **Filtro avançado**, o campo **Regra de faturamento** procura uma regra pelo nome ou código e mostra os casos que ela fatura neste mês; a exportação traz as mesmas regras. A coluna, o filtro e as colunas da exportação só aparecem para quem tem a permissão **Ver regras de faturamento** (nos perfis padrão: Administrador, Sócio revisor, Faturista, Administrador de faturamento e Administrador financeiro).

## Encerrar, bloquear e inativar

- **Encerrar/Reabrir** exige motivo e fica no histórico.
- **Bloquear horas** ou **Bloquear despesas** impede novos lançamentos sem encerrar o caso; também exige motivo.
- **Inativar** só esconde o caso das listas de seleção.

## Ordenar, filtrar e exportar

- **Buscar:** a caixa de busca entende o código do caso (63/2, com barra, hífen ou ponto), o código do cliente seguido de barra (63/, todos os casos dele), o CNPJ ou CPF do cliente (com ou sem pontuação) e palavras do título ou do nome do cliente, em qualquer ordem e sem acentos: o mesmo que a escolha de caso no Timesheet. Cada palavra vale pelo começo das palavras ("trab" acha "trabalhista", "balhista" não acha), e letras soltas são ignoradas. Uma palavra muito comum, como um sobrenome (Silva), também funciona; quando a lista passa de 1.000 casos, os totais aparecem como "1.000+" e a exportação é gerada em segundo plano.
- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, os casos com lançamento de horas bloqueado abertos a partir de 2024: _Lançamento de horas bloqueado é igual a Sim_ e _Data de abertura é a partir de 01/01/2024_.
