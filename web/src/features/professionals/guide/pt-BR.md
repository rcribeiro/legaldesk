# Profissionais

Cadastre as pessoas do escritório cujas horas são lançadas: sócios, advogados, estagiários, paralegais. Cada profissional é uma **pessoa física** já cadastrada (ou cadastrada aqui) e tem uma sigla, uma categoria e uma situação (Ativo ou Inativo). Somente os **administradores do escritório** alteram profissionais e categorias; todos os usuários podem consultá-los.

## Antes de começar: categorias

Em [Administração › Categorias](/professionals/categories), cadastre as categorias do escritório (por exemplo, Sócio, Associado sênior, Estagiário), com uma sigla e um nome. As tabelas de honorários darão um valor por hora a cada categoria. Uma categoria **inativa** não pode mais ser escolhida, mas os profissionais que já a têm a mantêm no histórico. Não há exclusão.

O **Limite de horas por dia** é opcional: o máximo que um profissional da categoria lança em um mesmo dia (por exemplo, 6:00 para estagiários; em branco, só vale o limite de 24 horas). Ele é conferido com a categoria do **mês do lançamento**: se um estagiário foi promovido, os meses anteriores à promoção continuam com o limite de estagiário, e os seguintes, com o da nova categoria.

## Cadastrar um profissional

1. Em **Profissionais**, clique em **Novo profissional** (ou use **Novo › Profissional**).
2. Em **Pessoa**, busque a pessoa por nome ou CPF e clique em **Escolher**. Se ela ainda não existir, clique em **Cadastrar nova pessoa** e informe nome, CPF e e-mail. Uma pessoa que já é profissional não pode ser escolhida de novo.
3. Informe a **sigla** (até 10 caracteres, única), a **categoria**, se é **sócio** ou **revisor** e as **horas por dia** esperadas.
4. Informe a **data de entrada** e, se a pessoa entra no LegalDesk, o seu **usuário**. Sem usuário, ela não poderá lançar horas.
5. Clique em **Salvar**.

Os dados da pessoa (nome, CPF, e-mail) valem para todos os seus cadastros: se ela também for cliente ou pagadora, a alteração aparece lá. Use **Editar dados da pessoa** na tela do profissional.

## Mudança de categoria: vigência por mês

A categoria, o sócio e as horas por dia têm **vigência mensal**: as horas de cada mês são classificadas pelos valores daquele mês. Ao alterar um desses campos, escolha **Vigência a partir de** (o mês atual, um mês passado para corrigir, ou um mês futuro para agendar uma promoção). A alteração vale desse mês em diante e substitui as mudanças posteriores do histórico, o que a tela avisa antes de salvar. O **Histórico mensal** mostra cada período, o vigente e os agendados.

## Unidade do escritório e grupo jurídico

Cada profissional tem, obrigatoriamente, uma **unidade do escritório** (onde trabalha) e um **grupo jurídico** (sua equipe), escolhidos em **Administração › Tabelas de apoio**; sem eles o cadastro não é salvo. Os feriados da unidade contam no corte de timesheet e na meta de horas do profissional. Como a categoria, os dois valem por mês: uma mudança vale a partir do mês em **Vigência a partir de**, e os meses anteriores mantêm a unidade e o grupo que tinham. Só itens ativos podem ser escolhidos; o profissional mantém um item desativado depois. A lista filtra por unidade e grupo jurídico e ordena pelos nomes deles, e a exportação traz os dois.

Na migração do LegalDesk 12, a unidade e o grupo jurídico de cada mês vêm do histórico mensal do profissional; um que não foi migrado, ou que estava vazio lá (no cadastro ou em algum mês do histórico), deixa o campo vazio com uma **pendência de cadastro** que lista os meses; nesses meses, os dias do profissional contam só os feriados de todo o escritório e os nacionais.

**Corrigir período.** No histórico de períodos, **Corrigir período** muda só a unidade e o grupo jurídico daquele período, por exemplo um mês migrado sem eles ou com a unidade errada: a categoria, as horas, o sócio e os períodos seguintes não mudam. Informe o motivo; a correção fica no histórico do profissional. Pode ser escolhida uma unidade ou um grupo já desativado, porque o período é passado. A pendência só se resolve quando nenhum período fica sem unidade (ou sem grupo jurídico); salvar outros campos não a resolve.

## Inativar ou reativar

Abra o profissional e clique em **Inativar**: informe o motivo e a data de saída (hoje ou antes). Para desfazer, clique em **Reativar** e informe o motivo. Tudo fica no histórico de situação, com quem e quando. Profissionais não são excluídos.

## Encontrar um profissional

Busque por nome, sigla, OAB, usuário ou CPF. Use as abas **Ativo**, **Inativo** e **Todos**, e **Mais filtros** para categoria, sócio, usuário, unidade do escritório, grupo jurídico e pendências de cadastro.

## Campos do escritório

O administrador pode acrescentar campos e organizar a tela em **Configuração**, como nos clientes.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, os sócios de uma categoria: _Sócio é igual a Sim_ e _Categoria é …_. As listas de categorias também ordenam e filtram assim.

## Ajuda na tela

Cada página de profissionais (lista, cadastro e categorias) mostra um tour guiado na primeira visita. Para revê-lo, ou para ler a ajuda de cada campo, clique em **Ajuda** (?) no alto da tela.
