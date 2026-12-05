# Pré-faturas

Uma **pré-fatura** reúne o que uma [regra de faturamento](/billing-arrangements) tem a faturar num período: as horas dos casos que ela cobre e as parcelas de honorário fixo que vencem. Ela fica em **Faturamento › Pré-faturas** e começa **Em revisão**.

A pré-fatura guarda as **condições da regra no momento em que foi gerada**: pagadores e participações, contatos de cobrança, descontos, moeda e idioma. Se alguém alterar a regra depois, a pré-fatura já gerada não muda; a mudança vale para a próxima geração. Assim o valor que o cliente vai receber é sempre o que foi conferido.

## A lista de pré-faturas

Em **Faturamento › Pré-faturas**, as abas separam as pré-faturas, cada uma com a sua quantidade:

- **Minhas revisões**: as pré-faturas não canceladas em que você revisa ou revisou algum caso, mesmo depois de concluí-lo. Aparece para quem tem a permissão **Revisar pré-faturas dos meus casos**. Quem não pode ver todas as pré-faturas vê só esta aba.
- **Em revisão**: as que ainda têm casos sendo revisados (a lista abre nela).
- **Revisadas**: as que têm todos os casos concluídos, com ou sem restrições.
- **Encaminhadas**: as encaminhadas para minuta ou para faturar, que esperam a emissão. Nesta aba, **Emitir…** emite várias de uma vez ([veja como](#emitir-varias-pre-faturas-de-uma-vez)).
- **Minuta emitida** e **Faturadas**: as que já têm minutas ou [faturas](/invoices).
- **Canceladas** e **Todas**.

Filtre por cliente, por regra ou por **Período até**; [gere novas pré-faturas](#gerar-pre-faturas) com **Gerar pré-faturas** e [exporte](#exportar) a lista com **Exportar** (em todas as abas menos **Minhas revisões**). Clique no número de uma pré-fatura para abri-la.

Para achar uma pré-fatura pelo número, digite-o em **Número** (por exemplo `98`) ou uma faixa (`90-120`) e tecle Enter; o filtro aparece como etiqueta e fica no endereço da página, e a exportação leva o mesmo filtro. Clique no título **Número** da tabela para ordenar pelo número (de novo, do maior para o menor; uma terceira vez volta às mais recentes primeiro).

Nos filtros de cliente e de regra, digite parte do nome ou do código e escolha na lista; os filtros que têm ajuda mostram um ⓘ ao lado do nome. Se o seu perfil não permite gerar pré-faturas, **Gerar pré-faturas** fica desativado com o motivo ao lado. Se não permite ver valores, um aviso no alto da lista diz isso, e as colunas de valores não aparecem.

## Gerar pré-faturas

Use **Gerar pré-faturas** e escolha:

- **Quais regras**: regras escolhidas, as regras dos clientes escolhidos, ou todas as regras do escritório (até 500 regras ou clientes por vez).
- **Período de honorários**: **Até** é obrigatório; **De** é opcional. Em branco, entra tudo o que estiver pendente até a data final.
- **Tipos de lançamento**: esta versão gera pré-faturas de **honorários** (horas e parcelas de honorário fixo).

O LegalDesk cria um **lote de pré-faturas** e gera uma pré-fatura por regra que tenha algo a faturar. A tela do lote abre na hora e mostra o andamento. Na tela de uma regra de faturamento, **Gerar pré-fatura** faz o mesmo só para aquela regra.

Uma regra que já está num lote em andamento não entra em outro ao mesmo tempo: o segundo lote mostra a regra como **Em outro lote**, com o link para ele.

Para achar uma pré-fatura na lista, filtre por cliente, por regra ou por **Período até**: a data em que termina o período de honorários da pré-fatura.

## Acompanhar o lote

A tela do lote se atualiza sozinha a cada 5 segundos enquanto ele está em andamento. Ela mostra quantas regras terminaram com cada resultado; clique num resultado para ver só aquelas regras:

- **Gerada**: a pré-fatura está pronta, com o link para ela.
- **Nada a faturar**: a regra não tinha nada pendente no período.
- **Com pendências**: algo impede a pré-fatura dessa regra, como um profissional sem valor na tabela ou uma parcela sem aprovação. A regra inteira fica sem pré-fatura e as demais seguem normalmente. O link leva às [pendências de faturamento](/billing-issues) da regra, cada uma com a causa e onde corrigir.
- **Falhou**: um erro técnico, depois de três tentativas.
- **Em outro lote**: a regra já estava sendo gerada por outro lote.

Quando o lote termina, **Reprocessar falhas** cria um novo lote, com o mesmo período, para as regras que falharam ou ficaram com pendências. Corrija as pendências antes. **Cancelar lote** (só quem iniciou) deixa de gerar as regras que ainda estão na fila; as que já estão sendo geradas terminam, para nunca ficar meia pré-fatura.

Se algum cliente do lote tem lançamentos que nenhuma regra cobre, o lote avisa quantas pendências desse tipo há: esses lançamentos não entram em pré-fatura nenhuma até uma regra cobri-los.

Se algum caso de uma pré-fatura ficou sem revisor (ninguém da regra de quem revisa, nem o revisor padrão do escritório, pode revisar pré-faturas), o lote avisa quantos, e a linha da regra traz o link **casos sem revisor**, que abre a pré-fatura já filtrada. A pré-fatura é gerada mesmo assim: escolha um revisor para esses casos ou ajuste o [revisor padrão](/settings).

## Lotes de pré-faturas

Em **Faturamento** › [Lotes de pré-faturas](/prebill-batches) ficam os lotes que você iniciou, do mais recente ao mais antigo, nas abas **Em andamento**, **Concluídos**, **Cancelados** e **Todos**. Os lotes em andamento mostram o progresso; os concluídos, quantas regras foram geradas, ficaram com pendências ou falharam. Quem pode ver os lotes de todos marca **Mostrar os lotes de todos**.

## Por que um lançamento não está na pré-fatura

Um lançamento de horas entra na pré-fatura quando é faturável, ainda não foi faturado, é de um caso e de um mês que a regra cobre e está dentro do período. Ele fica de fora quando:

- **nenhuma regra cobre** o caso naquele mês: veja as pendências de faturamento;
- foi marcado como **não faturável**;
- **já está em outra pré-fatura em revisão**: um lançamento nunca está em duas pré-faturas ao mesmo tempo, e um lote novo não substitui uma pré-fatura em revisão;
- o escritório ligou **Segurar pré-faturas até a revisão por caso** e o lançamento ainda **aguarda a revisão por caso**: nesse caso a regra fica com uma pendência e sem pré-fatura até a revisão;
- a regra é de **honorário fixo**: as horas dos casos dela entram só quando estão no período de referência de uma parcela faturada, como **Incluído no honorário fixo**, com valor zero (se o escritório usa essa opção em Configurações);
- a regra é de **valor mínimo** e o lançamento é de um período que ainda não terminou (ele entra quando o período terminar) (um lançamento de um período já faturado entra na próxima pré-fatura, veja abaixo).

### Valor mínimo

Numa regra de **valor mínimo**, a pré-fatura cobra cada período que terminou até a data final do lote e ainda não foi faturado, do mais antigo ao mais novo, mesmo um período sem horas. As horas do período aparecem pelo valor delas; uma linha a mais em cada caso com horas no período (dividida pelas horas de cada um) leva o total do período ao que ele cobra: **Complemento ao valor mínimo** quando as horas ficam abaixo do mínimo, **Desconto sobre o valor mínimo** quando a regra tem desconto sobre o mínimo, ou **Ajuste ao valor mínimo** quando parte das horas já está incluída no mínimo. Os descontos da regra valem sobre esse total. O período é cobrado inteiro, com todas as horas dele, mesmo quando o lote começa depois do início do período.

Um lançamento registrado depois que o período dele foi faturado entra na próxima pré-fatura: o período é recalculado com ele e a pré-fatura cobra só a diferença em relação ao que já foi cobrado, nunca menos que zero, numa linha **Ajuste do valor mínimo por lançamentos posteriores**. Se as horas continuam abaixo do mínimo já cobrado, a diferença é zero.

### Limites

Numa regra **por hora com limite**, a pré-fatura aplica os limites aos honorários das horas, antes dos descontos (os descontos valem sobre o que é cobrado):

- **Limite por fatura**: quando os honorários passam do limite, uma linha **Excedente do limite por fatura** tira o que passou, e esse valor fica como **saldo a faturar**. Numa pré-fatura que fica abaixo do limite, uma linha **Saldo de faturas anteriores** cobra desse saldo até chegar ao limite. Um período sem horas também gera pré-fatura quando há saldo. Exemplo: limite de 10.000,00; janeiro com 14.000,00 cobra 10.000,00 e guarda 4.000,00; fevereiro com 7.000,00 cobra 7.000,00 + 3.000,00 do saldo; março sem horas cobra o 1.000,00 que sobrou.
- **Limite geral do contrato**: o que restar do limite (o limite menos o já consumido antes do LegalDesk e o reservado pelas pré-faturas) é o máximo que a pré-fatura cobra. Acima disso, uma linha **Excedente do limite do contrato** tira a diferença. O valor cobrado fica **reservado** no limite desde a geração, para duas pré-faturas abertas nunca cobrarem o mesmo saldo; cancelar a pré-fatura devolve a reserva.
- Com os dois limites, vale primeiro o limite por fatura e depois o limite geral sobre o resultado.
- **Limite esgotado**: sem nada restante, a regra fica com a pendência **Limite do contrato esgotado** e as horas continuam a faturar, a menos que o escritório ligue **Emitir pré-fatura com o limite esgotado** em Configurações: aí a pré-fatura sai zerada (o excedente tira tudo) e as horas são faturadas.
- Com vários casos, cada linha de limite é dividida entre eles pelos honorários de cada um; com vários pagadores, pela parte de cada pagador.

Uma parcela de honorário fixo entra quando está pendente, vence até a data final do período (mais os dias de antecedência configurados) e, se a regra exige, foi aprovada.

### Misto

Numa regra **mista**, a pré-fatura cobra as parcelas do fixo que vencem no período, como no honorário fixo, e cada período de excedente que terminou até a data final do lote e ainda não foi cobrado. As horas do período aparecem pelo valor delas e uma linha **Franquia do contrato** desconta o que o fixo já inclui (a franquia, em valor ou em horas): o que sobra é o excedente. Se as horas não passam da franquia, o período sai com valor zero e as horas ficam cobradas por ela. Um lançamento registrado depois que o período dele foi cobrado entra na próxima pré-fatura, só pela diferença que faz no excedente.

## Descontos e pagadores

Cada caso da pré-fatura mostra seus honorários brutos, os **descontos** em linhas separadas, com a origem de cada um (**Da regra**, **Do caso** ou **Do pagador**), e os honorários líquidos.

- Um desconto percentual é calculado uma vez sobre os honorários do caso e arredondado em centavos. O desconto do caso, quando existe, substitui o desconto padrão da regra para aquele caso.
- Um desconto em valor fixo é dividido entre os casos na proporção dos honorários de cada um.
- **Por que a pré-fatura mostra o mesmo desconto duas vezes?** Quando a pré-fatura cobre mais de um mês e os descontos em vigor mudam entre esses meses (um desconto que começa ou termina no meio do período, ou um desconto do caso que muda), cada mês recebe os seus: as horas de setembro têm o desconto de setembro, e as de outubro, o de outubro; uma parcela de honorário fixo conta no seu mês de referência. Cada linha mostra então o mês a que se refere, por exemplo "horas e parcelas de 09/2026", e a base daquele mês. Um desconto de valor fixo é dado uma vez na pré-fatura e repartido entre os meses em que vale. O desconto próprio de um pagador vale em todos os meses, também naqueles em que a regra não tem desconto, e aparece em uma linha por mês. Quando os descontos são os mesmos em todos os meses, há uma linha só por desconto.
- Os descontos nunca passam do valor a que se aplicam: se passariam, a regra fica com a pendência **Descontos maiores que o valor**.

Quando a regra tem mais de um **pagador**, cada caso tem uma parte para cada um, pela participação. Um pagador com desconto próprio tem o desconto calculado sobre a parte dele, no lugar dos descontos percentuais da regra.

- No topo da pré-fatura, **Maiores pagadores** mostra os pagadores com os maiores valores líquidos.
- A aba **Pagadores** lista todos, com participação, desconto próprio e totais. Clique no nome de uma coluna para ordenar (de novo inverte, uma terceira vez desfaz; com **Shift** soma uma segunda coluna) e use **Filtrar** para ver só os pagadores que atendem às condições: pagador, parcela, desconto próprio, escritório faturador e, se você vê valores, bruto, descontos e líquido. A ordem e o filtro ficam no endereço da página. **Ver casos e condições** abre a moeda e o idioma da fatura do pagador (com a indicação **da regra** ou **deste pagador**), o contato principal e a parte dele em cada caso.
- Na página de um caso, **Ver a parte de cada pagador** mostra quanto cabe a cada pagador naquele caso.

A parte de cada pagador em cada caso é calculada pela mesma regra que gerou a pré-fatura, sempre que você a abre, e por isso sempre fecha com os totais do caso e do pagador.

**O centavo que sobra.** Ao dividir um valor, cada parte é arredondada em centavos e as partes sempre somam exatamente o total. O centavo que sobra (ou falta) vai para a parte maior; em caso de empate, para o primeiro pagador da regra, ou para o caso de menor número. Por exemplo, R$ 100,01 dividido meio a meio fica R$ 50,00 para o primeiro pagador e R$ 50,01 para o segundo, pela ordem da regra.

## Valor corrigido

Numa regra com **correção** do honorário fixo (por índice ou por câmbio, na regra de faturamento), a pré-fatura corrige sozinha cada parcela, o valor mínimo e a franquia em valor do misto. A linha mostra **Correção IPCA: valor base × fator = valor corrigido**, na moeda do honorário fixo; clique nela para abrir a **Memória da correção**, com os meses e os índices usados.

- **Que mês vale?** A parcela é corrigida até o último mês do seu período de referência; o valor mínimo e a franquia, até o último mês do período cobrado. O valor só muda nos meses de aniversário (a data-base mais a periodicidade).
- **Em outra moeda**, o valor é corrigido na moeda do honorário fixo e depois convertido pela cotação da pré-fatura.
- Num valor mínimo ou numa franquia dividida entre vários casos, a memória aparece na linha do primeiro caso.
- **Sem o índice de um mês** necessário, a regra fica com a pendência **Índice de correção sem valor** e a pré-fatura não é gerada até o índice ser informado.
- Cancelar a pré-fatura devolve a parcela com o valor corrigido que ela tinha antes.

## Outra moeda e câmbio

A pré-fatura é sempre na moeda da regra. Quando algo dela está em outra moeda, ela converte pelo câmbio e mostra o painel **Câmbio da pré-fatura** com cada taxa usada, o dia e a origem (PTAX de fechamento, informada pelo escritório ou migrada do sistema anterior).

- **Que taxa é usada?** A do dia anterior ao dia em que a pré-fatura foi gerada. Sem cotação nesse dia (fim de semana, feriado), a do último dia útil com cotação, dentro dos dias úteis configurados (5, no padrão); o painel avisa "sem cotação em ...". Uma cotação informada pelo escritório vale antes da PTAX do mesmo dia, salvo se o escritório configurou o contrário.
- **Sem taxa** no período, a regra fica com a pendência **Câmbio não cadastrado**, com o par e o dia; informe a cotação em [Administração › Cotações e índices](/indicators) e gere a pré-fatura de novo.
- **Horas** valoradas por uma tabela em outra moeda: cada linha mostra o valor na moeda da tabela e "× taxa = valor convertido". O arredondamento é um só por grupo (caso, profissional, valor-hora e taxa): os centavos do caso podem diferir da soma das linhas convertidas uma a uma.
- **Parcelas** de honorário fixo em outra moeda: cada parcela é convertida e arredondada em centavos.
- **Valor mínimo** e **franquia em valor** do misto em outra moeda: o valor é convertido uma vez e arredondado antes de comparar com as horas.
- **Limites** em outra moeda: o limite por fatura, o saldo a faturar e o que resta do limite do contrato são convertidos para a moeda da pré-fatura. O que a pré-fatura reserva ou guarda volta para a moeda do limite; quando a pré-fatura usa todo o restante, a reserva é exatamente o restante, sem centavo de diferença.
- **Pagador** com faturas em outra moeda: a aba **Pagadores** mostra, abaixo do líquido, o valor na moeda dele.

A taxa fica gravada na pré-fatura: revisar a pré-fatura não muda o câmbio.

## Casos, profissionais e histórico

A pré-fatura abre numa só tela de trabalho, que ocupa a janela inteira e não rola: só a lista de casos e a lista de lançamentos rolam, e a posição e os botões de página ficam sempre no rodapé.

- **No alto**, numa linha: o número e a situação da pré-fatura, o cliente, a regra e o período, e os totais (honorários, descontos, líquido, total, linhas, horas e quantos casos já foram concluídos). Ao lado das abas ficam **Exportar** e o botão **⋯**, com **Cancelar pré-fatura** e o lote que a gerou.
- **À esquerda, os casos** da pré-fatura, todos de uma vez (numa pré-fatura com mais de 400 casos, a lista traz 400 por vez e carrega os seguintes quando você rola até o fim ou clica em **Carregar mais casos**; a busca, as abas, a ordem e o filtro valem para todos os casos). Escolha o que ver: **Meus** (os casos em que você é o revisor agora), **A revisar** (os ainda não concluídos), **Concluídos** ou **Todos**, cada um com a sua contagem. Busque pelo código, pelo título ou pelo cliente. **Ordenar**: clique numa coluna (código, situação, cliente, revisor, linhas, editadas ou valor) para ordenar por ela; clique de novo para inverter e uma terceira vez para voltar à ordem da pré-fatura; com **Shift+clique** você junta mais uma coluna (até três), como no LegalDesk 12, e a seta e o número mostram a ordem. **Filtrar** mostra só os casos que atendem às condições: cliente, sócio responsável, revisor, situação da revisão, com lançamentos editados ou uma faixa de valor; cada condição vira um chip, e o ✕ do chip a remove. A ordem e o filtro ficam no endereço da página (um link mostra a mesma lista), só mudam a lista na tela, nunca a ordem da fatura, e **Todos os casos › Lançamentos** passa a reunir só os lançamentos dos casos filtrados. A vista **Todos os casos › Casos** ainda não segue esse filtro: ela tem os próprios filtros de situação e revisor, e as ações em lote dela valem para os casos que ela mostra. Numa pré-fatura com mais de 400 casos, a ordem por cliente (pelo código) e por revisor (pelo nome), o filtro por cliente e por sócio responsável e a busca valem para todos os casos; as escolhas de cliente e de sócio do filtro são as dos casos já carregados. Um nome mudado no cadastro (do cliente, do caso ou do profissional) chega a essa ordem em poucos segundos. Numa pré-fatura gerada antes dessa melhoria, a ordem por nome fica desligada com mais de 400 casos e diz por quê; **Cancelar e gerar de novo** a liga. Cada caso mostra a situação (um ponto colorido), quem é o revisor (**você**, quando é você), as linhas, as horas e o valor. **Suas revisões nesta pré-fatura** mostra quantos dos seus casos você já concluiu ou passou adiante. O botão ao lado das abas, ou a tecla **[** (com o cursor na lista ou nos lançamentos), esconde e mostra essa lista; no celular ela abre pelo botão **Casos**. **Atalhos de uma tecla**, como **[** e as teclas dos lançamentos, podem ser desligados na **Ajuda** (útil para quem usa leitor de tela ou comandos de voz); os botões continuam fazendo o mesmo.
- **No centro**, o caso escolhido (veja abaixo) ou **Todos os casos**, que tem duas vistas. **Lançamentos** mostra todos os lançamentos dos casos da lista à esquerda numa só lista, agrupados por caso: cada caso começa com uma linha de título com o código (clique para abrir o caso), as linhas, o valor, o revisor e a situação, e a linha de totais soma os casos da lista. Troque o filtro à esquerda (por exemplo, **Meus**) para ver só os lançamentos desses casos. Numa pré-fatura com mais de 400 casos, a vista mostra os lançamentos dos 400 primeiros casos da lista e avisa; escolha uma aba ou busque o caso para ver os outros. Para alterar lançamentos, abra o caso. **Casos** mostra os maiores pagadores, o câmbio, quem gerou a pré-fatura e a lista de casos com filtros, para marcar vários e concluí-los ou delegá-los de uma vez.

As outras abas usam o mesmo centro:

- **Profissionais**: o resumo por profissional da pré-fatura inteira (veja abaixo).
- **Pagadores**: veja acima.
- **Instruções**: as instruções ao faturamento e os textos da fatura (veja abaixo).
- **Histórico**: o que aconteceu com a pré-fatura, do mais recente ao mais antigo; **Carregar mais** traz os anteriores. Em **Ordenar**, escolha data e hora, evento ou quem fez; **Filtrar** mostra só alguns eventos (por exemplo, só **Caso concluído**) ou só os de uma pessoa.

A tela traz uma página por vez de cada aba, para continuar rápida mesmo numa pré-fatura com centenas de casos e pagadores.

### Resumo por profissional

A aba **Profissionais** mostra, para cada profissional que tem horas cobradas na pré-fatura, uma linha por **categoria** e por **valor-hora**: um profissional com dois valores-hora (por exemplo, por ter mudado de categoria no período) aparece em duas linhas. As linhas vêm ordenadas por categoria e, dentro dela, pelo nome do profissional.

- **Lanç.**: quantos lançamentos cobrados.
- **Trabalhado** e **Total trabalhado**: o tempo que o profissional lançou e esse tempo ao mesmo valor-hora.
- **Revisado** e **Total revisado**: o tempo cobrado nesta pré-fatura, depois da revisão, e o valor dos lançamentos ao valor-hora.
- **% do valor**: a parte do profissional no total revisado.
- **Total**: a soma de todos os profissionais da pré-fatura, não só da página que está na tela.

A categoria e o valor-hora são os do lançamento na pré-fatura (os da geração, ou os da última alteração dele), não os do cadastro de hoje. Os valores estão na moeda da pré-fatura; um valor-hora de uma tabela em outra moeda aparece na moeda da tabela. Lançamentos não cobráveis ficam fora do resumo, e as horas incluídas num honorário fixo contam como horas com valor 0,00. Descontos não aparecem aqui: eles são do caso e da pré-fatura, e você os vê nos totais do caso.

**Por que o total desta aba pode não bater com os honorários da pré-fatura.** O resumo soma só os lançamentos de horas, ao valor-hora. Ficam fora as parcelas de honorário fixo, os ajustes de mínimo e de excedente, os ajustes de limite e os descontos: eles são do caso ou da pré-fatura e aparecem nos totais do caso. Além disso, o resumo arredonda o valor uma vez por linha (profissional, categoria e valor-hora), e os honorários arredondam por caso, mês e grupo de cobrança. Com câmbio, ou quando o escritório guarda os valores dos lançamentos sem arredondar, os dois podem diferir em alguns centavos.

**Por que o total trabalhado pode diferir do revisado em um centavo, mesmo com as mesmas horas.** Quando o escritório arredonda o valor de cada lançamento ao centavo (o padrão), o total revisado soma esses valores já arredondados; o total trabalhado multiplica as horas trabalhadas somadas pelo valor-hora e arredonda uma vez só. Por exemplo, três lançamentos de 10 minutos a R$ 350,00 a hora valem R$ 58,33 cada, R$ 174,99 no total revisado; os mesmos 30 minutos trabalhados dão R$ 175,00 no total trabalhado.

Se o seu perfil não permite ver valores, a aba mostra só as horas e os lançamentos, com uma linha por profissional e categoria, e a coluna **% das horas** em vez de **% do valor**. **Exportar profissionais** baixa uma planilha com as mesmas linhas, na mesma ordem, e com os valores só para quem pode vê-los.

**Ordenar e filtrar.** Clique no nome de uma coluna para ordenar por ela (de novo inverte, a terceira vez volta à ordem por categoria; **Shift+clique** junta mais uma coluna). **Filtrar** mostra só as linhas que atendem às condições: profissional (que é também o **cobrar como**: cada linha é o profissional pelo qual as horas são cobradas), categoria, valor-hora, lançamentos, horas trabalhadas, horas revisadas, total revisado ou % do total. Com um filtro, a linha de total vira **Total do filtro** e soma só as linhas que ficaram; a % é a parte delas no total da pré-fatura. A ordem e o filtro valem para todas as linhas, não só para a página na tela, ficam no endereço da página e vão para a planilha de **Exportar profissionais**.

## Revisar os casos

Cada caso da pré-fatura tem o seu **revisor do caso**. Ao gerar a pré-fatura, a plataforma copia o **fluxo de revisão** do caso: primeiro o revisor do caso, depois o sócio responsável e depois os outros revisores, na ordem em que estão no cadastro do caso (como no SISJURI e no LegalDesk 12, o revisor do caso vem antes do sócio; a ordem dos outros revisores se muda no próprio caso). **Só entra quem pode revisar pré-faturas**: profissionais ativos com usuário cujo perfil tem **Revisar pré-faturas dos meus casos** (ou **Revisar qualquer pré-fatura**). Quem não tem fica de fora e o próximo do fluxo toma o lugar. Por padrão, o Sócio revisor, o Gerente jurídico e o Coordenador revisam; o Advogado, o Paralegal, o Estagiário e o Secretariado não. Se no seu escritório os advogados revisam, o administrador acrescenta a permissão ao perfil Advogado. O primeiro do fluxo é o revisor.

**Quando ninguém do caso pode revisar.** Se nenhuma pessoa do caso pode revisar pré-faturas, a plataforma tenta, nesta ordem, até achar alguém que pode: o **caso pai** (para um caso filho), com a mesma ordem; o **sócio responsável do cliente**; e o **revisor padrão de pré-faturas** do escritório (em **Administração › Configurações**). Uma etiqueta ao lado do fluxo diz de onde veio o revisor, por exemplo **pelo sócio do cliente**. O escritório precisa definir o revisor padrão antes de gerar a primeira pré-fatura: sem ele, ou se ele não puder mais revisar (inativo, sem usuário ou sem a permissão), **Gerar pré-faturas** e **Cancelar e gerar de novo** não começam e dizem por quê, antes de cancelar qualquer coisa. Se mesmo assim ninguém puder revisar, o caso aparece como **Sem revisor** e só quem pode revisar qualquer pré-fatura age nele; o lote avisa quantos casos ficaram assim em cada pré-fatura, com um link para eles.

Você vê a pré-fatura mesmo sem a permissão de ver pré-faturas quando é revisor de algum caso dela e tem **Revisar pré-faturas dos meus casos**: a lista mostra a aba **Minhas revisões**, com as pré-faturas em que você revisa ou revisou algum caso, mesmo depois de concluí-lo. O menu **Pré-faturas** aparece para quem tem essa permissão, para que o revisor chegue lá. Ao abrir uma pré-fatura em que há caso seu por revisar, a tela já abre no primeiro deles, com a lista em **Meus**; em **Minhas revisões**, **Revisar meus N casos** mostra quantos casos seus faltam e leva direto ao primeiro; ele some quando você não tem mais nada a revisar naquela pré-fatura. A permissão vale no momento em que você age: se ela sai do seu perfil, você continua como revisor do caso, mas não age mais nele (a barra diz por quê) e quem pode revisar qualquer pré-fatura o conclui ou delega. **Se você tem mais de um perfil**, você entra nos fluxos se _qualquer_ um deles tiver a permissão, mas só vê e age nas pré-faturas com esse perfil ativo: troque de perfil no menu do perfil, no alto à direita.

**A barra do caso** fica fixa acima dos lançamentos, com tudo o que o revisor precisa: a situação do caso, o **fluxo de revisão** (quem já revisou aparece riscado e o revisor atual vem marcado com ▶), **Concluir** (ou **Ctrl+Enter**), **Passar a** o próximo do fluxo (ou **Ctrl+Shift+Enter**; a tela pergunta antes, dizendo para quem o caso vai, porque depois só o próximo revisor pode devolvê-lo), **Delegar…**, **Mais** (concluir com restrições, pedir segunda revisão, devolver ao revisor anterior, devolver ao revisor, assumir) e **Próximo**, que abre o caso seguinte da lista (ou **Alt+↓**; **Alt+↑** volta ao anterior). Quando você não pode agir no caso, uma linha logo abaixo da barra diz por quê, por exemplo quando o revisor atual é outra pessoa: você vê tudo, mas só altera quando for a sua vez. Quando é a sua vez, um aviso diz quantos casos seus faltam nesta pré-fatura e qual vem depois. Um caso devolvido mostra a instrução do faturamento logo abaixo da barra.

**Ao concluir, o próximo abre sozinho**: depois de Concluir, Passar, Devolver ao anterior ou Delegar, a tela abre o seu próximo caso por revisar e diz o que fez ("Concluir: caso 0412/0001. Abrindo 0412/0002."), com **Desfazer** para reabrir o caso que você acabou de concluir. Quando não sobra nenhum, ela avisa que você terminou e oferece a próxima pré-fatura de **Minhas revisões** que ainda tem caso seu por revisar. Para continuar no mesmo caso depois de agir, desmarque **Abrir o próximo caso ao concluir** em **Mais**; a escolha fica guardada para você.

Situações de um caso:

- **Pendente**: ninguém mexeu nele ainda.
- **Em revisão**: alguém já o alterou, ou ele foi reaberto.
- **Devolvida**: o faturamento o devolveu ao revisor com uma instrução, que aparece no caso até ele ser concluído de novo.
- **Concluída**: o revisor terminou.
- **Concluída com restrições**: o revisor terminou, mas deixou um aviso ao faturamento (por exemplo, "aguardar aprovação do cliente para 2 horas").

**Concluir revisão** marca como revisados os lançamentos do caso que ainda estavam pendentes de revisão, como o LegalDesk 12 fazia. Reabrir ou devolver o caso depois não desfaz essa marcação: para isso, desfaça a revisão de cada lançamento. Concluir um caso só muda esse caso. Quando o último caso é concluído, a pré-fatura passa a **Revisada**, ou **Revisada com restrições** se algum caso foi concluído com restrições. Se um caso é reaberto ou devolvido, ela volta a **Em revisão**. Enquanto os valores que se dividem entre os casos estão sendo recalculados, a conclusão do último caso espera alguns segundos.

O revisor também pode **Passar ao próximo revisor** ou **Devolver ao revisor anterior** no fluxo, e **Delegar** o caso a outro profissional que pode revisar pré-faturas: a lista de **Delegar** mostra só esses profissionais, e a plataforma recusa quem não pode. Se esse profissional já está no fluxo, o caso vai para a etapa dele; se não, ele toma o lugar do revisor atual no fluxo. O revisor anterior continua vendo a pré-fatura. **Passar** e **Devolver ao anterior** são recusados quando a pessoa daquela etapa não pode mais revisar; nesse caso, delegue. **Assumir** faz de você o revisor do caso. Na aba **Casos** você pode marcar vários casos e concluí-los ou delegá-los de uma vez; cada caso é tratado separadamente e a tela diz quantos deram certo. Para concluir de uma vez, os casos escolhidos podem ter até 30.000 lançamentos; acima disso, conclua menos casos por vez.

**Segunda revisão.** Depois de revisar um caso, você pode pedir que outra pessoa o revise também, por exemplo um sócio sênior: em **Mais**, escolha **Pedir segunda revisão**, o segundo revisor (só aparecem os que podem revisar pré-faturas) e, se quiser, o motivo. O caso fica **Em revisão** com ele, logo depois de você no fluxo, e o histórico registra o pedido. Funciona com o caso em aberto ou já concluído, enquanto a pré-fatura está em revisão. **Pedir segunda revisão não conclui o caso**: num caso em aberto, os seus lançamentos ainda não revisados só ficam marcados como revisados quando o segundo revisor concluir; num caso que você já concluiu, ele é reaberto e os lançamentos que a sua conclusão marcou como revisados continuam revisados. O segundo revisor conclui o caso, ou o devolve a você com **Devolver ao revisor anterior**.

## Ver os lançamentos

Abaixo da barra do caso ficam os lançamentos dele, as horas e as parcelas; à direita, o **painel de detalhes** (veja abaixo) mostra o lançamento em foco e o caso. Cada lançamento cabe numa linha, com todos os campos à vista: **#** (a posição do lançamento no caso), as marcas (● editado: difere do original, ✓ marcado como revisado), **Data**, **Cobrar como** (o profissional revisado; quando outro profissional trabalhou, aparece "por" e a sigla dele), **Cat.** (a categoria do profissional revisado no mês do lançamento), **Tipo de atividade**, **Descrição**, os tempos **Trab.** (trabalhado), **Revis.** (revisado, o que é cobrado; com ▲ em vermelho quando passa do trabalhado) e **Prod.** (produtivo), **Taxa** (o valor-hora), **Valor** e **Situação** (cobrável ou não cobrável). Passe o mouse sobre uma célula para ver o texto inteiro ou o nome completo. Um lançamento **não cobrável** aparece riscado, fora dos totais; um lançamento editado tem uma barra amarela à esquerda (veja **O que foi editado**, abaixo).

Em **Colunas** você mostra colunas a mais: **Caso**, **Profissional que trabalhou**, **Categoria de fatura**, **Aprovação**, **Revisão de faturamento**, **Valor original** e **ID**. Na **densidade** (o botão ao lado) você escolhe linhas **Compactas** (o padrão, com mais lançamentos na tela), **Normais** ou **Confortáveis** (a descrição em duas linhas). As duas escolhas ficam guardadas para você.

Só a lista rola: a barra do caso, os nomes das colunas e a **linha de totais** ficam sempre à vista. A linha de totais mostra quantos lançamentos o caso tem e soma o tempo revisado e o valor dos lançamentos cobráveis (os não cobráveis ficam fora). Um total grande ocupa as colunas vazias ao lado dele na linha de totais, por isso nunca aparece cortado, nem em **Todos os casos** de uma pré-fatura com um milhão de lançamentos. No rodapé fica a posição ("Lançamentos 201–219 de 20.000"), a página de 100 lançamentos ("Página 3 de 200") com os botões de primeira, anterior, próxima e última, e **Ir para a linha**: digite o número e tecle Enter para ir direto a ele. A tela busca os lançamentos 100 por vez enquanto você rola e mantém só os que estão perto do que você vê, por isso continua rápida mesmo num caso com dezenas de milhares de lançamentos.

### Filtrar os lançamentos

Acima dos lançamentos, a **Situação** mostra **Todos**, só os **Cobráveis** ou só os **Não cobráveis** com um clique. Em **Filtrar** (ou tecle **F** na lista) você monta condições sobre **Data**, **Cobrar como**, **Categoria**, **Tempo revisado** e **Tempo trabalhado** (em horas, como na lista), **Valor**, **Situação**, **Editado**, **Editado no campo** (qual campo foi alterado na revisão), **Revisado acima do trabalhado** e **Com instrução**, e sobre o lançamento de horas: **Profissional que trabalhou**, **Tipo de atividade**, **Tempo produtivo**, **Marcado como revisado**, **Aprovação** (**Pendente**, **Aprovado** ou **Recusado**), **Escritório** e **Grupo jurídico** de quem trabalhou, e, dentro de um caso, **Descrição** (contém, não contém, vazia ou preenchida, sem diferenciar maiúsculas ou acentos); em **Todos os casos** também **Caso**. Escolha se valem **todas as condições** (E) ou **qualquer uma** (OU). Cada condição vira um chip: o ✕ dele a remove, e **Limpar filtros** tira todas.

Com um filtro, a linha de totais passa a dizer **Total do filtro** e, com o rodapé, conta só os lançamentos que o atendem: quantos são, o tempo revisado e o valor dos que são cobráveis. O valor filtrado é a soma desses lançamentos arredondada uma vez aos centavos, por isso pode diferir por centavos do total do caso, que arredonda por grupo. Se a soma demorar mais de 5 segundos, a tela pede para você refinar o filtro (um caso, um período menor). Num caso, clique no nome de uma coluna (**Data**, **Trab.**, **Revis.**, **Valor**, **Situação**) para ordenar os lançamentos por ela; em **Todos os casos** eles seguem a ordem da fatura dentro de cada caso. Com filtro, a lista lê as páginas em ordem, do começo ou do fim: o botão de **última página** vai direto ao fim, e dali **‹** volta página a página; **Ir para a linha** alcança até 5 páginas além das já lidas, de um lado ou do outro.

Os campos do lançamento de horas acompanham cada edição da revisão na hora, inclusive **Concluir** o caso, que marca os lançamentos como revisados. Uma pré-fatura gerada antes desses campos existirem não os oferece no filtro, e a barra avisa, e os filtros salvos que usam esses campos ficam indisponíveis com o mesmo motivo; para tê-los, use **Cancelar e gerar de novo**. **Marcado como revisado** e **Aprovação** valem só para lançamentos de horas: **Não revisados** nunca lista parcelas ou ajustes. Já em **Tempo produtivo** uma linha que não é de horas conta como 0, como no tempo revisado. **Tipo de atividade** oferece também os tipos inativos, e **Profissional que trabalhou** procura todos os profissionais, inclusive os desligados. **Escritório** e **Grupo jurídico** são os do período do profissional no mês do lançamento, como no cadastro do profissional: quem mudou de escritório em setembro aparece no antigo em agosto e no novo a partir de setembro. Lançamentos sem profissional que trabalhou (parcelas, ajustes) não têm escritório nem grupo: ficam de fora tanto de **é um de** quanto de **não é um de**.

**Descrição** procura no texto de cada lançamento de horas, por isso vale só dentro de um caso (em **Todos os casos** a barra explica e pede para escolher o caso) e só junto com as outras condições por **E**. Num caso grande a busca é feita aos poucos: enquanto ela anda, a linha de totais mostra **x+ encontrados** e o rodapé **de x+**, e os números crescem até a contagem terminar; os lançamentos já encontrados aparecem desde o início. Com Descrição as páginas são lidas só em ordem, do começo: avance com **›**, role a lista ou use **Ir para a linha** (até 5 páginas além das já lidas); a **última página** não é lida direto, mesmo depois que a contagem termina.

Em **Filtros salvos** ficam os filtros prontos (**Não revisados**, **Revisado acima do trabalhado**, **Editados**) e os seus: filtre e use **Salvar filtro atual…** para guardá-lo com um nome (até 20), disponível em qualquer pré-fatura. O filtro fica no endereço da página, por isso um link copiado mostra os mesmos lançamentos, e ele continua ao passar de um caso para outro. No **Resumo por profissional**, clique no nome de um profissional para ver os lançamentos dele já filtrados.

### Painel de detalhes

**Detalhes** (ou a tecla **I**, com a lista em foco) abre e fecha, à direita da lista, o painel com tudo do lançamento em foco e do caso. Quando a tela tem espaço, ele fica ao lado da lista: a lista de casos à esquerda se recolhe (a tecla **[** a mostra de novo) e as colunas dão lugar a ele até caberem, sem rolar para o lado: primeiro as colunas a mais, depois **Cat.** e **Taxa**, depois **Trab.** e **Situação** (o painel mostra esses campos do lançamento em foco; um lançamento não cobrável continua riscado). Em telas de 1500 px ou mais ele já vem aberto, e a sua escolha (aberto ou fechado) fica guardada para você. Numa tela estreita ele abre por cima da área de trabalho, como uma janela, só naquela visita. Esc ou o × fecham o painel e o foco volta para **Detalhes**.

- **Aba Lançamento**: segue o lançamento em foco na lista. Mostra cada campo dele (data, cobrar como, quem trabalhou, categoria, tipo de atividade, os tempos, taxa, valor, situação, aprovação e revisão de faturamento). Um campo diferente do original mostra **era …** e um ↺ que volta só aquele campo (o mesmo do ● da lista); **Voltar o lançamento inteiro ao original** fica no fim. Abaixo vêm a **Descrição** inteira, para editar com espaço (**Ctrl + Enter**, **Salvar descrição** ou sair da caixa salvam no lançamento de horas), as **Instruções do lançamento** ao faturamento (escreva e clique em **Adicionar instrução**; quem revisa o caso ou pode revisar qualquer pré-fatura escreve) e o **Histórico do lançamento**: quem mudou o quê, de quanto para quanto e em qual pré-fatura, do mais novo para o mais antigo, 20 por vez (**Carregar mais** traz os anteriores).
- **Aba Caso**: os totais do caso (bruto, descontos e líquido, para quem vê valores), quantos lançamentos ele tem, quantos estão editados e as horas revisadas; os descontos do caso; a parte de cada pagador, com o **escritório faturador** que emite a fatura para ele (com dois pagadores ou mais, ordene por pagador, parcela ou líquido e use **Filtrar** para ver só alguns, inclusive pelo escritório faturador); o **fluxo de revisão**, com o revisor da vez, quem concluiu e quem devolveu; e as instruções e o texto da fatura do caso.

## Alterar os lançamentos

Na página do caso, o revisor do caso (ou quem pode revisar qualquer pré-fatura) altera os lançamentos ali mesmo, como na pré-fatura do LegalDesk 12. **A alteração vai para o próprio lançamento de horas**: se a pré-fatura for cancelada e gerada de novo, as alterações continuam lá. Cada alteração fica no histórico do lançamento, com o antes e o depois e o número da pré-fatura, e na aba **Histórico** da pré-fatura.

**Na própria célula.** Data, Cobrar como, Tipo de atividade, Descrição, Revis. e Prod. se alteram na célula, como numa planilha: tecle Enter ou F2, dê um duplo clique, ou clique de novo na célula em foco. Num tempo ou na data, basta começar a digitar um número. **Tab** salva e vai para a próxima célula alterável (Data → Cobrar como → Tipo de atividade → Descrição → Revis. → Prod. → próximo lançamento), **Shift + Tab** volta; **Enter** salva e desce um lançamento, **Shift + Enter** sobe; **Esc** desiste. Clicar fora da célula também salva. Enquanto salva, a célula mostra o que você digitou em itálico; depois mostra o lançamento recalculado, e o aviso acima da lista diz o que mudou e quanto o caso passou a valer, com **Desfazer**, que devolve tudo o que a alteração mudou (um tipo de atividade que zera o tempo revisado também devolve o tempo). Você pode seguir digitando: as alterações de um mesmo lançamento são salvas na ordem em que você as fez.

**Quando a célula não se altera**, uma mensagem logo abaixo dela diz por quê e o que fazer: por exemplo, um lançamento que não é de horas (uma parcela de honorário fixo), um lançamento marcado como revisado, ou um perfil sem a permissão daquela alteração (a mensagem diz qual alteração; peça a permissão a um administrador ou peça a alteração a um colega que a tenha). Tecle Esc ou mude de célula para fechá-la.

- **Revis.** (tempo revisado) e **Prod.** (tempo produtivo): digite em horas (1,5), h:mm (1:30), minutos (90m) ou 1h30. Com ↑ e ↓ o tempo sobe ou desce uma unidade de tempo do escritório. O tempo revisado é arredondado para cima a essa unidade e pode passar do trabalhado; 0 cobra nada (**Zerar**). O tempo produtivo conta nos relatórios de produtividade, nunca passa do trabalhado e não muda valores; vazio volta a seguir o trabalhado. Se o escritório exige justificativa para cobrar menos que o trabalhado, um campo aparece logo abaixo da célula: escreva o motivo e tecle Enter para salvar os dois.
- **Data**: digite só o dia (15, no mês do lançamento), dia/mês (15/11) ou a data inteira. Ou escolha no calendário que abre sob a célula: clique no dia, ou tecle ↓ para entrar nele, mova com as setas (Page Up e Page Down mudam o mês) e tecle Enter; Esc volta ao texto. Enquanto você altera, a data aparece inteira, mesmo com a coluna estreita. Ela precisa estar no período de honorários da pré-fatura (o calendário só deixa escolher esses dias e diz qual é o período) e num mês que o contrato cobre para o caso.
- **Cobrar como** (o profissional revisado, em nome de quem as horas são cobradas) e **Tipo de atividade**: abre uma lista na célula. Digite parte do nome ou a sigla para filtrar (acentos não importam), escolha com ↑ e ↓ e tecle Enter ou Tab. A lista marca o valor atual com ✓, mostra a categoria de cada profissional no mês em que a pré-fatura termina e avisa os tipos que **zeram o revisado**.
- **Descrição**: o texto que o cliente lê na fatura, numa linha.
- Quando uma alteração não pode ser feita, a célula volta ao valor de antes e o motivo aparece logo abaixo dela, por exemplo "o tempo produtivo não pode passar do trabalhado" ou "nenhum valor/hora se aplica a este profissional neste caso".
- **Copiar para baixo (Ctrl + D)**: marque os lançamentos que vão receber o valor (Espaço, ou Shift + ↑ / ↓), foque a célula que tem o valor e tecle Ctrl + D. Acima de 20 lançamentos a tela pergunta antes, dizendo quantos são.
- Em **Mais**: os mesmos campos (para um lançamento, abre a célula; para vários marcados, uma janela com o valor), **Desfazer revisão** e **Voltar ao original**. Voltar ao original desfaz só o que o seu perfil permite alterar (por exemplo, a data só com **Editar data na revisão**); o resto fica como está, e o aviso diz o que ficou. Voltar ao original também devolve o tempo produtivo, se o seu perfil permite alterá-lo (**Alterar tempo produtivo**). Quando tudo volta ao original, a linha deixa de aparecer como editada; se algo ficou como estava, ela continua marcada.
- **Marcar como não cobrável**: o lançamento fica na pré-fatura, riscado e fora dos totais, e volta com **Marcar como cobrável**. A pré-fatura precisa manter ao menos um lançamento cobrável; sem nenhum, cancele-a.
- **Marcar como revisado**: um lançamento revisado (✓) fica somente leitura na pré-fatura. Ao tentar alterá-lo, a célula oferece **Desfazer revisão e editar**, que desfaz a revisão e abre a célula num passo só, se o seu perfil permite desfazer revisões.

**O que foi editado.** Um lançamento é **editado** enquanto algum campo dele está diferente do que era quando entrou na pré-fatura: tempo revisado, tempo produtivo, cobrável ou não, profissional revisado, data, tipo de atividade ou descrição. É uma comparação, como no LegalDesk 12: se você digitar de volta o valor original (por exemplo, 2:00 de novo num lançamento que tinha 2:00), o campo deixa de contar como editado, e quando nenhum campo difere a marca some. Marcar como revisado não edita o lançamento. Um lançamento editado tem uma barra amarela à esquerda e um ● na coluna de marcas, e cada campo alterado aparece em amarelo, com um triângulo no canto; passe o mouse sobre ele para ver o original ("Original: 2,00 h"). O **Valor** também fica amarelo quando difere do valor original, mesmo que só porque o tempo ou a data mudaram. Clique no ● (ou abra o painel de detalhes) para ver **o que mudou neste lançamento**: cada campo com o valor que era e um ↺ que volta **só aquele campo** ao original, e **Voltar o lançamento inteiro ao original** no fim (ou foque o lançamento e tecle **O**; com vários marcados, O volta todos). Cada campo volta só se o seu perfil permite alterá-lo; o que não pode voltar diz por quê. O valor não tem ↺ próprio: ele volta sozinho quando os campos voltam. Na lista de casos à esquerda, **"ed."** diz quantos lançamentos de cada caso estão editados, e um clique duplo na coluna **Editadas** mostra primeiro os casos com mais lançamentos editados.

**Por que o valor mudou.** O valor de um lançamento vem sempre do valor-hora do profissional revisado no caso, no mês do lançamento: ao mudar o tempo, a data, o tipo de atividade ou o profissional, a plataforma calcula de novo o valor do lançamento, do caso, dos pagadores e da pré-fatura na hora. O valor-hora não é digitado aqui. Se não houver valor-hora para o novo profissional ou mês, a alteração é recusada e nada muda. Um lançamento alterado passa a usar os valores-hora atuais. Num contrato com franquia, valor mínimo, limite ou desconto fixo, a parte que se divide entre os casos aparece como **recalculando** por alguns segundos.

**Datas e aprovação.** Na pré-fatura, o revisor pode mudar a data e o tipo de atividade mesmo de um lançamento já aprovado, sem a trava do corte de timesheet, porque o mês já está fechado e ajustar o que será cobrado é trabalho de faturamento. A aprovação continua. Fora da pré-fatura, o lançamento continua bloqueado para todos.

**Suas próprias horas.** Você altera a cobrança das suas próprias horas só nos casos de que é revisor, e nunca muda em nome de quem elas são cobradas.

**Barra de seleção.** Com lançamentos marcados, a barra acima da lista passa a mostrar quantos são, o tempo revisado e o valor cobrável deles (os não cobráveis ficam fora, como nos totais; o valor é somado exato e arredondado ao centavo como nos totais), e as ações para todos: **Revisado** (R), **Não cobrável** (N), **Zerar** (Del ou Backspace), **Tipo de atividade**, **Cobrar como** e ↺ **Voltar ao original** (O). Em **Mais** ficam os outros campos, **Desfazer revisão**, **Editar total das selecionadas…** e **Instrução…**, que grava a mesma instrução ao faturamento em cada lançamento marcado (ela aparece no painel de detalhes e na aba Instruções, nunca na fatura; o botão da janela diz a quantos lançamentos ela vai). Numa tela estreita, Tipo de atividade e Cobrar como também passam para **Mais**. Uma ação em mais de 20 lançamentos pergunta antes, dizendo quantos são; as janelas de Tipo de atividade, Cobrar como e Instrução já dizem a quantidade. **Zerar** cobra nada desses lançamentos e o aviso oferece **Desfazer**, que devolve a cada um o tempo revisado que tinha; um lançamento que mudou depois de Zerar (por você ou por outro revisor) fica como está, e o aviso diz quantos voltaram e quantos ficaram. Sem lançamentos marcados, Del zera o lançamento em foco (também com Desfazer). Del, Backspace, R, N e O funcionam só com os atalhos de uma tecla ligados. **✕** (ou Esc) limpa a seleção e volta à barra do lançamento em foco.

**Vários de uma vez.** Marque lançamentos (ou todos os carregados, na caixa do título) e use a barra de ações: cada lançamento é tratado separadamente, e o aviso diz quantos foram alterados e por que os outros não. Se outro revisor alterou o caso enquanto você o via, a lista é recarregada e a tela diz quantos dos lançamentos escolhidos mudaram nesse meio-tempo: nada é salvo até você escolher **Reaplicar**. Ao editar uma única célula, a alteração é salva assim mesmo, desde que aquele lançamento não tenha mudado; se ele mudou, a célula diz que o lançamento mudou e a lista é recarregada para você conferir.

**Teclado.** Clique numa célula ou use as setas para andar como numa planilha: ↑ e ↓ andam pelos lançamentos, ← e → pelas células; Home e End vão ao início e ao fim da linha; PgUp e PgDn andam uma tela; Ctrl + Home e Ctrl + End vão ao primeiro e ao último lançamento. Espaço marca; Shift + ↑ / ↓ estende a marcação; Enter, F2 ou um número alteram a célula em foco; Tab e Enter salvam e andam; Ctrl + D copia para os marcados; R marca como revisado; N, como não cobrável; O volta ao original; Del (ou Backspace) zera o tempo revisado; Esc cancela ou limpa a seleção; ? mostra os atalhos. R, N, O, Del, Backspace e ? são atalhos de uma tecla: com eles desligados na **Ajuda**, use os botões da barra.

## Editar total

Quando o caso, o trabalho de um profissional ou a pré-fatura inteira deve somar um valor combinado (um corte, um teto prometido ao cliente), digite o novo total e a plataforma **distribui a diferença pelos lançamentos**, como no LegalDesk 12.

**Onde fica.**

- **O caso**: na barra do caso, **Mais › Editar total do caso…**.
- **Lançamentos marcados**: marque os lançamentos e use **Mais › Editar total das selecionadas…** (até 500).
- **Um lançamento**: foque o lançamento e use **Mais › Editar valor do lançamento…**; o valor digitado vira tempo revisado.
- **Um profissional**: na aba **Profissionais**, em **Ações › Editar total…** da linha (a categoria e o valor-hora daquela linha, em todos os casos da pré-fatura).
- **A pré-fatura**: o botão **Editar total**, no alto da página.

**Como funciona.** A janela abre com o **total atual** do escopo (os honorários por tempo, antes de descontos e limites do contrato). Digite o novo total. Ela calcula uma **prévia** sozinha, ou com **Calcular**, e mostra o total obtido, cada lançamento ajustado com o tempo e o valor antes → depois, os lançamentos que não mudam e o motivo, e o líquido de cada caso depois (ou **recalculando**, quando o contrato tem franquia, valor mínimo ou limite). **Aplicar** só fica disponível com a prévia do valor digitado; se outro revisor alterar um caso nesse meio-tempo, a prévia é refeita e a janela pede que você confira de novo.

**A regra.** A diferença entre o total atual e o novo é dividida entre os lançamentos **na proporção do valor de cada um**. A parte de cada lançamento é convertida em tempo pelo valor-hora dele e arredondada à **unidade de tempo mais próxima** (metade para cima). O valor de cada lançamento vem do novo tempo vezes o valor-hora, como sempre.

**Por que as horas mudam.** O cliente vê menos (ou mais) horas, aos mesmos valores-hora: é isso que o LegalDesk 12 faz ao editar o total. O **tempo trabalhado nunca muda**: muda só o tempo revisado (cobrado). O tempo original e o revisado ficam no histórico de cada lançamento, para auditorias e para o faturamento eletrônico, quando o cliente confere as horas.

**Por que o total pode ficar alguns reais longe do alvo.** Como o tempo anda em unidades de tempo inteiras, nem sempre a soma bate exatamente. A diferença (o resíduo) aparece na prévia e não é escondida em nenhum lançamento. Exemplo, com unidade de tempo de 6 minutos: um caso de 2.200,00, com 400,00 de uma reunião com o cliente que não se ajusta; alvo 2.050,00. A tela mostra "Total obtido 2.040,00; alvo 2.050,00 (−10,00): o tempo anda em unidades de 6 minutos". Para chegar mais perto, ajuste um lançamento à mão.

**Lançamentos que não mudam.** A prévia lista cada um com o motivo:

- o tipo de atividade está marcado **Não ajustar ao editar total** (por exemplo, reuniões com o cliente), em Administração › Tipos de atividade;
- o lançamento está **marcado como revisado**;
- são **suas próprias horas** num caso que você não revisa;
- o tipo de atividade **zera o tempo revisado**;
- o lançamento **não tem valor-hora**;
- o caso **não pode ser alterado por você** (concluído, ou de outro revisor).

Se o novo total ficar **abaixo** do valor desses lançamentos, os demais vão a **zero**, nunca a menos. Se nenhum lançamento pode mudar, a janela diz que não há nada a ajustar.

**Permissões.** Baixar um total pede **Reduzir total na revisão**; aumentar pede **Aumentar total na revisão**. Também são necessárias **Ver valores de faturamento** e **Editar tempo revisado**, e ser o revisor do caso (ou **Revisar qualquer pré-fatura**). Uma ação indisponível diz por quê.

**Desfazer.** Depois de aplicar, o aviso traz **Desfazer**, que devolve o tempo de todos os lançamentos ajustados. Se um desses lançamentos foi alterado depois, o desfazer é recusado e nada muda: desfaça antes a alteração mais recente. O desfazer não pede justificativa, mesmo quando o escritório a exige para cortes de tempo: ele só devolve o tempo que os lançamentos tinham antes.

**O que muda em cada escopo.**

- **Um lançamento**: o valor digitado vira o tempo revisado dele.
- **Lançamentos marcados**: a diferença é distribuída **só entre os lançamentos marcados**; os não marcados do caso ficam como estão.
- **O caso**: entre todos os lançamentos de horas do caso.
- **Um profissional**: só entre os lançamentos daquela linha (o profissional, com a categoria e o valor-hora dela), em todos os casos; os de outros profissionais ficam como estão.
- **A pré-fatura**: entre todos os lançamentos de horas de todos os casos.

**Até 500 lançamentos por vez.** Se o escopo tem mais lançamentos de horas, edite o total de um caso, de um profissional ou de lançamentos marcados. A ação fica desativada quando o caso, a linha do profissional ou a pré-fatura já tem mais de 500 lançamentos, e diz quantos são: no menu, o motivo aparece logo abaixo da ação; no botão **Editar total** do alto da página, clique nele para ler o motivo.

## Instruções e textos da fatura

Na aba **Instruções** da pré-fatura e na página de cada caso você deixa três tipos de texto:

- **Instrução ao faturamento**: um recado interno para a equipe de faturamento ("faturar só em janeiro", "conferir o pedido de compra"). Não sai na fatura. Pode haver várias, na pré-fatura ou num caso.
- **Texto da fatura**: a redação impressa na fatura, um para a pré-fatura e um para cada caso.
- **Frase de serviço**: a frase que descreve o serviço na nota fiscal de serviço, uma para a pré-fatura e uma para cada caso.

**Quem vê e onde aparece.** Quem pode abrir a pré-fatura vê todas as instruções e textos dela; quem tem a permissão **Revisar qualquer pré-fatura** escreve, edita e exclui; o revisor de um caso também, nas instruções e textos do próprio caso enquanto ele está em aberto. A aba **Instruções** da pré-fatura mostra tudo, cada um com a indicação de onde vale: a pré-fatura inteira ou um caso. A página de um caso mostra só as instruções e os textos daquele caso. Você escreve na aba **Instruções** o que vale para a pré-fatura inteira, e na página do caso o que vale para ele. As instruções ao faturamento nunca saem na fatura; o texto da fatura e a frase de serviço são os que serão impressos quando a fatura for emitida.

**Compor a partir das descrições** monta o texto da fatura do caso com as descrições dos lançamentos, na ordem das datas, separadas por ponto; **Usar a redação da regra** traz o texto de redação cadastrado na regra de faturamento. Nos dois casos o texto aparece na caixa para você revisar e só é gravado quando você clica em **Adicionar**. O texto tem até 4.000 caracteres; se as descrições passarem disso, a composição para no limite e avisa.

**Replicar para os casos** copia o texto da fatura da pré-fatura para os casos. Quem já tem texto próprio fica com ele, a menos que você marque **Substituir também o texto dos casos que já têm um**.

Cada instrução mostra quem a escreveu e quando. Editar ou excluir fica registrado no **Histórico** da pré-fatura, com o trecho do texto antes e depois. Só é possível escrever enquanto a pré-fatura está em revisão.

Na aba **Instruções**, **Ordenar** põe a lista por data, tipo, nível ou quem escreveu, e **Filtrar** mostra só um nível (pré-fatura, caso, lançamento, pagador ou parcela), um tipo, quem escreveu ou um trecho do texto. A ordem e o filtro ficam no endereço da página, e a pré-fatura continua com todas as instruções.

## Exportar

**Exportar** na lista gera uma planilha das pré-faturas do filtro e da aba atuais; **Exportar lançamentos** na pré-fatura, uma planilha com todos os lançamentos dela, com caso, profissional, tipo de atividade, descrição e horas. Exportações grandes são preparadas em segundo plano e ficam em **Minhas exportações**. Sem a permissão de ver valores, as colunas de valores saem em branco.

## Valores mudaram desde a geração

Se o valor-hora de algum lançamento muda depois que a pré-fatura foi gerada (por exemplo, uma tabela de honorários corrigida), a pré-fatura mostra o aviso **Valores mudaram desde a geração** com a diferença. A pré-fatura não muda sozinha: o que foi conferido continua igual. Para usar os valores novos, use **Cancelar e gerar de novo**: a pré-fatura é cancelada com o motivo e um novo lote gera a pré-fatura da regra para o mesmo período. Essa ação só fica disponível com a regra ativa. Se o novo lote não puder começar, a tela avisa que a pré-fatura já foi cancelada e oferece **Gerar de novo**, com a mesma regra e o mesmo período.

## Cancelar uma pré-fatura

**Cancelar pré-fatura** pede o motivo (até 2.000 caracteres). Os lançamentos voltam a ficar disponíveis para a próxima geração, as parcelas voltam a pendentes e os períodos de valor mínimo voltam a ser cobrados na próxima geração. O que ela reservou do limite geral volta para o limite, e o que ela levou ou usou do saldo a faturar volta como era. A pré-fatura cancelada fica em **Canceladas**, com o histórico, e não volta: a próxima geração cria uma nova. As pendências de faturamento não mudam.

## Encaminhar para minuta

Quando todos os casos estão concluídos, a pré-fatura fica **Revisada**. Depois:

- **Encaminhar para minuta** a deixa **Encaminhada para minuta**: a revisão fica fechada e quem fatura pode emitir as [minutas](/draft-invoices). Ela não pode ser encaminhada enquanto ainda está sendo recalculada, nem com **Valores mudaram desde a geração** pendente.
- **Emitir minutas** abre uma janela com o que será emitido: uma minuta por pagador, cada uma com o valor líquido, o vencimento e de onde veio a condição de pagamento, a série e o primeiro número (quando um pagador tem [escritório faturador próprio](/billing-arrangements), cada linha mostra o escritório e o número que ele vai receber), e as cotações mantidas com a sua idade. Você pode mudar um vencimento (nunca para antes de hoje). As minutas são emitidas em segundo plano, todos os pagadores juntos, e a pré-fatura passa a **Minuta emitida**, com os números das minutas na página.
- **Recolher** leva uma pré-fatura encaminhada para minuta a **Em ajuste**, com a instrução do que ajustar. **Retornar à revisão** a reabre, na situação que os casos tiverem.
- **Cancelar minutas e ajustar** cancela todas as minutas da pré-fatura, guardando os números, e a deixa em ajuste com a sua instrução.

Uma pré-fatura encaminhada para minuta ou em ajuste ainda pode ser cancelada; uma com minutas emitidas, só depois de as minutas serem canceladas.

### Quando as minutas não podem ser emitidas

A janela de emissão diz o motivo e mantém **Emitir minutas** desabilitado até que seja resolvido. Nenhum número é usado quando a emissão é recusada:

- **Pagador sem endereço.** Inclua um endereço no cadastro da pessoa; a minuta guarda o endereço com que foi emitida.
- **Sem escritório faturador.** As minutas são numeradas na série do escritório faturador da pré-fatura: o [escritório faturador](/billing-arrangements) que a regra tinha quando a pré-fatura foi gerada (ou, para um pagador com escritório próprio, o que esse pagador tinha então), que não muda na revisão. Uma regra sem escritório faturador nem gera pré-fatura; se aparecer este aviso, informe o escritório faturador na regra, cancele a pré-fatura e gere outra.
- **O escritório não tem série de minutas ativa** (ou de faturas, ao emitir faturas). O aviso diz qual escritório e qual documento, e **Criar a série deste escritório** abre Administração › Séries de faturas já filtrada por esse escritório, com a nova série preenchida: confira e salve. Se o seu perfil não administra séries, o aviso diz para pedir a quem administra.
- **Despesas na pré-fatura.** Pré-faturas com despesas ainda não podem ir para minuta.
- **A divisão entre pagadores veio da migração.** Gere a pré-fatura de novo, para que a parte de cada pagador seja calculada a partir dos casos.
- **Valor líquido negativo para um pagador.** Descontos maiores que os honorários não podem ser faturados; ajuste-os. Um líquido zero é emitido e numerado.

Se a pré-fatura mudar depois do seu clique (alguém a recolher, alterar ou encaminhar de novo antes de as minutas serem emitidas), a emissão é recusada por estar desatualizada: abra a janela de novo e confira os novos valores. Enquanto a emissão espera, a página e a lista mostram **Emissão na fila desde** a hora do clique; **Emitindo…** só aparece quando o processamento em segundo plano a começa. Se ele não dá sinal, um aviso diz desde quando e que nada foi emitido: peça ao administrador do sistema para verificá-lo, e a emissão começa sozinha quando ele voltar. Se ela espera mais de 2 minutos com o processamento ativo, o aviso diz que ele está ocupado. Enquanto uma emissão da pré-fatura está na fila ou em andamento, **Emitir** fica desativado com o motivo, para que um segundo clique não ponha outra na fila.

Quando várias pré-faturas são emitidas juntas, cada uma é emitida ou recusada sozinha: se uma falhar por um erro do sistema, ela é tentada mais duas vezes e, se ainda falhar, fica recusada (**a emissão falhou**), sem usar número, e as outras seguem normalmente. Emita-a de novo depois; se falhar outra vez, avise o suporte.

### Escritório faturador

O cabeçalho da pré-fatura mostra o **Escritório faturador** (código e nome): as minutas e as faturas são numeradas na série dele. Um pagador com escritório faturador próprio é numerado na série do escritório dele, e a janela de emissão mostra o escritório de cada pagador. Quando a pré-fatura está revisada ou encaminhada e um desses escritórios não tem série ativa do documento, a página avisa antes de você clicar e **Emitir** fica desativado com o motivo; nada é numerado até a série existir.

## Encaminhar para faturar

Quando a pré-fatura revisada não precisa de minuta, **Encaminhar para faturar** a deixa **Encaminhada para faturar**: a revisão fica fechada e quem fatura emite as faturas direto, sem minuta. Uma pré-fatura cuja regra pede minuta antes da fatura só pode ser encaminhada para minuta.

- **Emitir faturas** abre a mesma janela das minutas: uma fatura por pagador, com o valor líquido, o vencimento, a série e o primeiro número. A série é a de faturas do escritório faturador: a de moeda estrangeira quando a pré-fatura não está em reais e o escritório numera essas faturas à parte, a de honorários quando ele numera honorários à parte, senão a série padrão. As faturas são emitidas em segundo plano, todos os pagadores juntos, e a pré-fatura passa a **Faturada**, com os números das faturas na página. Em seguida, os lançamentos de horas da pré-fatura passam a **Faturado**, apontando para a fatura; numa pré-fatura grande isso leva alguns minutos, e a página mostra o andamento enquanto isso. Até terminar, os lançamentos continuam bloqueados na pré-fatura, como antes.
- Ao emitir, as parcelas de honorário fixo, os períodos de valor mínimo e os períodos de excedente (regra mista) da pré-fatura ficam faturados e não voltam em outra pré-fatura; o que ela reservou do limite geral passa a ser consumo do limite, sem mudar o que resta.
- **Recolher** também leva uma pré-fatura encaminhada para faturar a **Em ajuste**, com a instrução do que ajustar.

O número de uma fatura é definitivo, e numa série um número maior nunca tem data de emissão anterior. A emissão é com a data do dia pelo relógio do servidor (nos últimos minutos antes da meia-noite, a fatura pode já levar o dia seguinte, quando a série já numerou esse dia). Se o dia virar enquanto as faturas são emitidas, elas levam o novo dia, mas uma fatura nunca passa para o mês seguinte, que é outro mês para o fechamento do escritório: nesse caso a emissão é recusada, sem usar número, e basta emitir de novo no novo mês. Uma pré-fatura faturada não pode ser cancelada.

### Emitir várias pré-faturas de uma vez

Na aba **Encaminhadas** da lista, filtre as pré-faturas (por cliente, regra, lote ou período) e escolha **Emitir…**. A janela mostra quantas estão encaminhadas para faturar e quantas para minuta; escolha **Faturas** ou **Minutas** e confirme. A emissão só começa se os filtros ainda encontram o mesmo número de pré-faturas que a janela mostrou: se alguém encaminhar ou recolher uma pré-fatura nesse meio-tempo, a emissão não começa, as contagens são atualizadas e você confere antes de emitir de novo. Toda pré-fatura emitida atende aos seus filtros e está encaminhada para o documento escolhido; uma recolhida depois que você confirma é recusada, não emitida. Uma pré-fatura que outra emissão ainda tem na fila ou em andamento não entra de novo: ela fica recusada (**já está sendo emitida**) e as outras são emitidas normalmente. Cabem até 5.000 pré-faturas de uma vez; para mais, filtre e emita por partes. A emissão corre em segundo plano e a barra diz, no fim, quantas foram emitidas e quantas recusadas; abra uma recusada para ver o motivo.

Antes de confirmar, a janela confere as pré-faturas e diz quantas podem ser emitidas agora e quantas seriam recusadas, por motivo, com o número de algumas para abrir: escritório sem série ativa do documento (com o link para criá-la), pré-faturas já sendo emitidas por outra emissão, ou ainda sendo recalculadas. Se nenhuma pode ser emitida, o botão fica desativado com o motivo. Enquanto a emissão está na fila, o aviso diz desde quando e, se o processamento em segundo plano não dá sinal, que nada foi emitido e que é preciso pedir ao administrador do sistema para verificá-lo; depois, mostra o andamento. No fim, o aviso diz quantas foram emitidas e quantas recusadas, agrupa as recusadas por motivo e traz o link de cada uma.

## Quem pode

- **Ver pré-faturas**: abrir a lista e as pré-faturas.
- **Gerar pré-faturas**: iniciar lotes, acompanhá-los, reprocessá-los e cancelá-los. Cada lote é visto por quem o iniciou.
- **Ver os lotes de pré-faturas de todos**: ver também os lotes iniciados por outras pessoas. Sem ela, **Ver lote** fica indisponível nos lotes dos outros e diz por quê.
- **Revisar pré-faturas dos meus casos**: entrar no fluxo de revisão dos seus casos quando a pré-fatura é gerada, receber casos delegados e pedidos de segunda revisão e, como revisor do caso, concluir, reabrir, passar adiante, delegar, pedir segunda revisão e escrever as instruções e os textos dele enquanto está em aberto; ver as pré-faturas em que revisa em **Minhas revisões**. Vem no Sócio revisor, no Gerente jurídico e no Coordenador.
- **Revisar qualquer pré-fatura**: concluir e reabrir qualquer caso, não só os seus; escrever, editar e excluir as instruções e os textos da fatura de qualquer pré-fatura em revisão e de qualquer caso dela, e replicar o texto da fatura para os casos. Também vale como **Revisar pré-faturas dos meus casos**.
- **Revisar horas por caso**, **Editar tempo revisado**, **Editar descrição na revisão**, **Editar data na revisão**, **Alterar tipo de atividade na revisão**, **Editar tempo produtivo**, **Alterar o profissional revisado** e **Definir se as horas são cobráveis**: cada alteração de lançamento na pré-fatura pede a sua, nos casos que você revisa (ou em todos, com **Revisar qualquer pré-fatura**). O Sócio revisor e o Faturista já vêm com todas; o Administrador de faturamento, com todas menos **Alterar o profissional revisado**; uma ação sem a permissão fica indisponível e diz por quê.
- **Reduzir total na revisão** e **Aumentar total na revisão**: editar o total de um lançamento, de lançamentos marcados, de um caso, de um profissional ou da pré-fatura, para menos ou para mais (veja **Editar total**).
- **Delegar revisão de outros**: delegar casos de outros revisores e **Assumir**.
- **Recolher e devolver pré-faturas**: **Devolver ao revisor** um caso concluído, com uma instrução.
- **Cancelar pré-faturas**: separado da revisão, como no LegalDesk 12.
- **Encaminhar pré-faturas**: **Encaminhar para minuta** e **Encaminhar para faturar**. **Emitir minutas** e **Cancelar minutas** emitem as minutas de uma pré-fatura encaminhada e as cancelam para ajustá-la; **Recolher e devolver pré-faturas** também recolhe uma pré-fatura encaminhada, e **Revisar qualquer pré-fatura** a retorna à revisão.
- **Emitir faturas**: emitir as faturas de uma pré-fatura encaminhada para faturar. Vem no Faturista e no Administrador de faturamento.
- **Ver valores de faturamento**: sem essa permissão, a tela mostra horas, casos e situações, mas nenhum valor.
