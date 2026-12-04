# Pendências de cadastro

Quando o escritório migra do sistema anterior, **todos os registros são trazidos**, mesmo os que têm dados com problema: um CPF/CNPJ inválido, uma pessoa sem CPF/CNPJ, dois cadastros com o mesmo CPF/CNPJ, um caso encerrado sem data. Cada problema vira uma **pendência de cadastro**. Ela fica no registro, com o valor que estava no sistema anterior, até alguém resolvê-la — antes ou depois da virada.

## Onde ver

- **Administração › Pendências de cadastro** (administradores do escritório): a lista completa, com a quantidade por tipo. Clique em um tipo para filtrar; use as abas para ver as pendências em aberto, resolvidas ou aceitas.
- **No próprio registro**: o cliente ou o caso mostra um aviso no topo, com o que está errado e o que fazer.
- **Nas listas de clientes e casos**: o filtro **Com pendências** (em **Mais filtros**) mostra só os registros com pendências em aberto.
- **No Início**: os administradores veem quantas pendências estão em aberto.

## Resolver

1. Clique em **Abrir registro** (ou abra o cliente ou caso pelo menu).
2. Corrija o dado indicado no aviso e clique em **Salvar**. A pendência se resolve sozinha.

Casos especiais:

- **Possível duplicidade**: se as duas pessoas forem a mesma, una os cadastros; se não, corrija o CPF/CNPJ de uma delas.
- **Data de encerramento estimada**: reabra o cliente e encerre-o de novo com a data certa.

Se o seu perfil não tem a permissão **Ver CPFs completos na tela**, o CPF vindo do sistema anterior aparece mascarado (`***.456.789-**`), aqui e na exportação, e a lista não pode ser filtrada nem ordenada pelo valor no sistema anterior. É a proteção de dados pessoais da LGPD (Lei 13.709/2018); o CNPJ é dado público da empresa e aparece sempre completo. Na lista, o CPF ao lado do nome da pessoa aparece sempre mascarado.

## Aceitar como está

Se o dado estiver certo assim (por exemplo, um CNPJ antigo de uma empresa já baixada), um administrador pode clicar em **Aceitar como está** e informar o motivo. A pendência sai da lista de abertas e fica no histórico, com quem aceitou e por quê.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- Percorra a lista com **Anterior** e **Próxima**, no rodapé; a posição (por exemplo "11–20 de 70") mostra onde você está, e **Por página** define quantas linhas cada página tem. Não há salto para um número de página: para chegar a uma pendência, filtre por tipo ou situação, ou ordene pela coluna que você conhece.
- **Exportar** gera um arquivo CSV da lista (por exemplo, para dividir o trabalho com a equipe), com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, as pendências cujo valor no sistema anterior contém um texto: _Valor no sistema anterior contém …_.
