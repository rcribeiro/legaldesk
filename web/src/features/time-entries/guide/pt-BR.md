# Lançamento de horas (Timesheet)

Um **lançamento de horas** registra o tempo que um profissional trabalhou em um caso, num dia: o **caso**, o **tipo de atividade**, a **data**, o **tempo** e a **descrição** do que foi feito (o texto que o cliente verá na fatura). Os lançamentos formam o **Timesheet**, em **Tempo › Timesheet**, e mais tarde serão faturados.

## Lançar horas rapidamente

1. Em **Timesheet**, clique em **Lançar horas** (ou use **Novo › Lançamento de horas**, ou **Lançar horas** no menu **Ações** de um caso ou na tela do caso, que já traz o caso escolhido).
2. Busque o **caso** por título, número ou cliente e escolha-o na lista.
3. Escolha o **tipo de atividade**.
4. Confira a **data** (hoje, por padrão) e informe o **tempo**.
5. Escreva a **descrição**. Se quiser, clique em **Adicionar observação interna** para uma anotação que o cliente não vê.
6. Desmarque **Cobrável** se o tempo não deve ser cobrado do cliente.
7. Clique em **Salvar lançamento**.

A tela confirma na hora (por exemplo, "Lançamento salvo: 1:30 em 100/0001 · Consultoria") e limpa o formulário, mantendo o profissional e a data, para você lançar o próximo em seguida.

## Como informar o tempo

| Você digita       | Significa                                                   |
| ----------------- | ----------------------------------------------------------- |
| `1:30` ou `01:30` | 1 hora e 30 minutos                                         |
| `1,5` ou `1.5`    | 1 hora e meia                                               |
| `1h30`, `1h`      | horas, com ou sem minutos                                   |
| `90m` ou `90min`  | 90 minutos                                                  |
| `2`               | 2 horas (um número sozinho são horas, como no LegalDesk 12) |

O tempo é **arredondado para cima** em múltiplos da **unidade de tempo** do escritório, **10 minutos** por padrão: `1:01` vira `1:10` (com 6 minutos, vira `1:06`). O administrador define a unidade em **Administração › Configurações**. O formulário mostra o valor arredondado ao lado do campo antes de salvar (por exemplo, "= 1:10").

## Regras

- **Sem datas futuras:** só se lançam horas de hoje ou de dias anteriores. A exceção são os casos do **cliente de tempo complementar** (o cliente interno do escritório, definido em **Administração › Configurações**), que aceitam datas futuras, por exemplo para férias programadas; o formulário avisa quando o caso escolhido é dele.
- **Até 24 horas por dia** para cada profissional, somando todos os lançamentos do dia. Cada lançamento tem mais de zero e no máximo 24 horas.
- **Limite de horas por dia da categoria:** se a categoria do profissional tem um limite (por exemplo, 6 horas para estagiários), a soma do dia não pode passar dele. Vale a categoria do profissional **no mês do lançamento**, não a de hoje. Perfis com a exceção **Pode exceder o limite diário da categoria** (Administrador e Faturista, de início) não estão sujeitos a ele; ao limite de 24 horas, ninguém escapa. Editar um lançamento sem aumentar o tempo do dia é sempre aceito.
- **Casos com lançamentos bloqueados** não recebem horas: aparecem na busca, mas não podem ser escolhidos, e o motivo é mostrado. Peça a quem cuida do caso para desbloquear.
- **Casos encerrados** aceitam horas somente até a data de encerramento; o formulário avisa e limita a data. Perfis com a exceção **Pode lançar em caso encerrado** (Administrador e Faturista, de início) não estão sujeitos a isso. Um caso encerrado sem data de encerramento continua aceitando horas, como no LegalDesk 12. Por isso, **Duplicar para hoje** fica indisponível em lançamentos de um caso encerrado antes de hoje.
- A **descrição** é obrigatória (até 4.000 caracteres); a observação interna tem até 2.000.
- O **tipo de atividade** precisa estar ativo.
- **Caso sem regra de faturamento:** se nenhuma regra de faturamento cobre os honorários do caso no mês do lançamento, ele é salvo mesmo assim, mas a tela avisa que não será faturado até que uma regra o cubra, e o faturamento recebe uma pendência (veja o guia de Regras de faturamento).

## Quem lança para quem

Cada usuário lança horas para o **seu próprio profissional** e vê somente os seus lançamentos. Para isso, o administrador precisa informar o usuário de acesso no cadastro do profissional; sem isso, a tela explica que você ainda não pode lançar horas.

O que mais você pode fazer depende do seu **perfil ativo** (no canto superior direito; veja o guia de Perfis):

- **Lançar e corrigir horas de outros profissionais** (Secretariado, Faturista, Administrador): você busca o profissional por nome ou sigla no formulário e filtra o Timesheet por profissional (por padrão, o próprio).
- **Ver as horas de todos os profissionais** (Sócio revisor, Faturista, Administrador): você filtra o Timesheet por profissional.
- **Alterar o profissional revisado** (Sócio revisor, Faturista, Administrador): o formulário mostra **Profissional revisado**, em nome de quem as horas serão cobradas. Deixe vazio para cobrar em nome de quem trabalhou. Ninguém altera o das próprias horas: o campo não aparece nos seus lançamentos. Quem não pode lançar horas daquele profissional (como o sócio revisor) abre o lançamento com os demais campos bloqueados e altera só este. As ações sem permissão aparecem desabilitadas com o motivo.

## A semana

O Timesheet mostra uma semana por vez, de segunda a domingo. Use **Semana anterior**, **Esta semana** e **Próxima semana**. Cada dia mostra o total de horas lançadas (hoje fica destacado); clique em um dia para ver só os lançamentos dele, e clique de novo para voltar à semana. Acima da lista aparecem o **total da semana**, também em horas decimais (por exemplo, 1:30 = 1,50 h, sempre com duas casas, arredondadas a partir do total em minutos), e o total **cobrável**.

## Editar, duplicar e excluir

No menu **Ações** de cada lançamento:

- **Editar** abre o lançamento no formulário.
- **Duplicar para hoje** cria uma cópia com a data de hoje: útil para trabalhos que se repetem. A cópia é um lançamento novo: seu tempo é arredondado na unidade de tempo atual do escritório. Editar um lançamento sem redigitar o tempo nunca muda o tempo salvo.
- **Excluir** pede confirmação na própria linha.

Lançamentos **faturados**, em **write-off**, **revisados** ou em **pré-fatura** aparecem com o selo **Bloqueado** e não podem ser editados nem excluídos (o menu mostra o motivo). Isso vale também para os lançamentos trazidos do sistema anterior nessas situações. Lançamentos migrados sem descrição precisam de uma antes de serem salvos de novo.

## Tipos de atividade (administradores)

Em [Administração › Tipos de atividade](/time-entries/activity-types), cadastre os tipos que classificam cada lançamento (por exemplo, Consultoria, Audiência, Reunião). Edite o nome na própria lista. Um tipo **inativo** não pode mais ser escolhido, mas os lançamentos que já o usam o mantêm. Não há exclusão. Sem nenhum tipo ativo, ninguém consegue lançar horas.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- **Exportar** baixa a lista com os filtros e a ordenação atuais em CSV, que abre no Excel (até 50.000 linhas).

Por exemplo, os lançamentos cobráveis da semana com mais de duas horas: _Cobrável é igual a Sim_ e _Tempo (minutos) é maior que 120_. Os totais da semana acompanham os filtros. A lista de tipos de atividade também ordena e filtra assim.
