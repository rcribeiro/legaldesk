# E-billing (códigos LEDES)

Clientes corporativos, em geral multinacionais, exigem que o escritório os fature por **e-billing**: um arquivo no formato **LEDES**, com cada lançamento de horas classificado por **códigos de tarefa e de atividade** (os códigos UTBMS, como `L110` e `A102`). No LegalDesk, o e-billing é ligado **por cliente**, e quem lança horas nos casos desse cliente escolhe os códigos de uma lista pronta, o **conjunto de códigos**.

## Conjuntos de códigos

Em **Administração › Códigos de e-billing** ficam os conjuntos de códigos do escritório. Só perfis com a permissão **Cadastrar códigos de e-billing e o e-billing dos clientes** (nos perfis que já vêm prontos: Administrador e Administrador de faturamento) alteram esta tela.

- **Conjuntos oficiais:** os códigos UTBMS publicados pelo LEDES Oversight Committee (utbms.com), prontos para usar: **Litígio** (5 fases e 29 tarefas, ABA 1997) e **Consultoria** (4 códigos, ABA 1997), cada um com os 11 códigos de **atividade** da ABA (1997). Clique em **Ativar** para copiar o conjunto para o escritório. A cópia guarda a origem, a versão e o aviso de direitos autorais da ABA, que aparece sempre junto do conjunto.
- **Conjunto próprio:** clique em **Novo conjunto**, informe uma **sigla** (até 30 caracteres, sem espaços) e um nome, e adicione os códigos. Use-o para os códigos que um cliente criou (por exemplo, `X900` a `X998`).
- **Códigos:** cada código tem um **tipo** (fase, tarefa, atividade ou despesa), o **código** (até 10 caracteres, o limite do LEDES XML) e um nome. Num conjunto com fases, cada tarefa pertence a uma fase. Nos códigos de Consultoria, que são só quatro, `C100` a `C400` são usados como tarefas, sem fase: é no campo de tarefa que o arquivo LEDES os leva.

Nada é excluído: um conjunto ou um código é **desativado**. Uma fase só é desativada depois das suas tarefas, e uma tarefa só é reativada com a sua fase ativa. Um código desativado não pode mais ser escolhido em lançamentos novos ou alterados, e um conjunto desativado não pode ser escolhido para um cliente novo. A sigla de um conjunto não muda depois de criada.

## Ligar o e-billing de um cliente

Na tela do cliente, na seção **E-billing**, clique em **Alterar e-billing** e:

1. Marque **Utiliza e-billing**.
2. Escolha o **conjunto de códigos** que o cliente usa.
3. Escolha o **formato LEDES** que o cliente recebe (1998B, 1998BI V2 ou V5, XML 2.0, 2.1 ou 2.2).
4. Em **Códigos obrigatórios**, marque o que o cliente exige: **tarefa** e **atividade** (as duas, por padrão) e **despesa** (para as despesas, quando existirem).
5. Clique em **Salvar**.

## Lançar horas com códigos

Quando o caso escolhido no **Lançar horas** é de um cliente com e-billing, aparece a seção **E-billing**, com três campos: **Fase**, **Tarefa** e **Atividade**. Digite parte do código ou do nome e escolha na lista (setas e Enter também funcionam).

- Escolher a **tarefa** já preenche a **fase** dela. Escolher uma **fase** mostra só as tarefas dessa fase; uma fase sem tarefa não é aceita.
- Ao trocar o caso, os códigos são escolhidos de novo: o outro cliente pode usar outro conjunto.
- Os códigos marcados como obrigatórios no cliente têm o asterisco de sempre.
- O sistema confere ao salvar: cada código precisa existir e estar **ativo** no conjunto do cliente; a tarefa precisa ser da fase escolhida; uma atividade precisa de uma tarefa ("Activity Codes should not be used without Task Codes", regra do LEDES); e os códigos obrigatórios precisam estar preenchidos.
- Em casos de clientes sem e-billing, os códigos não são gravados.

## Por que os códigos não mudam depois

Os códigos são **copiados** para o lançamento como texto, com a sigla do conjunto. Por isso, renomear, desativar um código ou trocar o conjunto do cliente **nunca altera** horas já lançadas.

A consequência: ao **editar** um lançamento cujo código foi desativado, ou ao movê-lo para um caso de outro cliente com outro conjunto, é preciso escolher códigos ativos do conjunto atual. Lançamentos feitos antes de o e-billing ser ligado ficam sem códigos; ao editá-los, os códigos passam a ser exigidos.

No **Timesheet**, a coluna **E-billing** mostra a tarefa e a atividade de cada lançamento, e o **filtro avançado** encontra lançamentos por conjunto, fase, tarefa ou atividade (por exemplo, "Tarefa (e-billing) está vazio"). A exportação traz as quatro colunas.

## Unidade de tempo recomendada

Clientes com e-billing costumam exigir horas em décimos (0,1 h). Use unidade de tempo de 6 minutos para que as horas do arquivo LEDES fechem exatamente com o valor da fatura. A unidade de tempo do escritório fica em **Administração › Configurações**.
