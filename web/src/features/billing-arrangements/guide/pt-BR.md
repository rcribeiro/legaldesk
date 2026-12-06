# Regras de faturamento

Uma **regra de faturamento** é o acordo com o cliente sobre como parte do trabalho dele é cobrada: o **tipo de honorário**, a moeda, o idioma da fatura, **quem paga e em que percentual**, e quais lançamentos de quais casos ela fatura, a partir de que mês. As regras ficam em [Faturamento › Regras de faturamento](/billing-arrangements).

## A regra de cada caso

Todo caso novo recebe a sua própria regra, com o número e o título do caso como nome (por exemplo "0001 – Consultoria Fictícia"). Ela fatura **honorários, tabelado, despesas e êxito** do caso a partir do mês de abertura, em reais e em português, com o tipo de honorário **Hora**, e o próprio cliente paga 100% no seu endereço principal. Os casos que já existiam ganharam uma regra igual, com os pagadores que tinham.

A maioria dos casos fica só com a sua regra. Crie outras regras quando o escritório fatura de outro jeito, por exemplo:

- **vários casos numa só fatura mensal**: uma regra que fatura os honorários dos doze casos de um cliente;
- **despesas à parte**: uma regra "Despesas trimestrais" que fatura as despesas de vários casos, em outra fatura e em outro momento.

Os valores de uma regra nova são **copiados** do cliente na criação. Mudar o cliente depois não muda as regras que já existem.

## Encontrar uma regra

Em **Faturamento › Regras de faturamento**, busque pelo nome ou código da regra, filtre por **Tipo de honorário** ou escolha um **Cliente** para ver só as regras dele. As abas **Pronta para faturar**, **Incompleta**, **Inativa** e **Todas** mostram quantas regras há em cada situação. Uma regra **incompleta** ainda não gera pré-fatura: abra-a para ver o que falta (veja [Pronta para faturar](#pronta-para-faturar)). No **Filtro avançado**, combine condições; clique no título de uma coluna para ordenar; **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais.

## A tela da regra

A tela de uma regra mostra, de cima para baixo:

- no topo, a situação da regra e, se faltar algo, o que falta para ela ficar [pronta para faturar](#pronta-para-faturar); ao lado, **Gerar pré-fatura** ([só desta regra](#gerar-a-pre-fatura-de-uma-regra)) e **Inativar** ou **Ativar** ([Inativar uma regra](#inativar-uma-regra));
- **Geral**: o cliente, o nome, o tipo de honorário, o [escritório faturador](#escritorio-faturador), a [moeda](#moeda) e os textos da regra;
- **Pagadores**: quem paga e em que percentual, com o idioma e os contatos de cada um ([Pagadores](#pagadores), [Contatos de faturamento](#contatos-de-faturamento));
- conforme o tipo de honorário, o [honorário fixo e as parcelas](#honorario-fixo-e-parcelas) ou o [mínimo e os limites](#misto-valor-minimo-e-limites);
- [Descontos](#descontos), a [Apresentação na fatura](#apresentacao-na-fatura) e [Encerrar cobrança](#encerrar-cobranca);
- **Salvar regra** e, abaixo, os [casos e lançamentos cobertos](#casos-e-lancamentos-cobertos), salvos à parte ([Dois botões de salvar](#dois-botoes-de-salvar));
- o [Histórico](#historico) das alterações.

Numa regra nova, a abrangência e o histórico aparecem depois que você salva a regra pela primeira vez.

## Escritório faturador

O **escritório faturador** é o escritório que fatura a regra. As minutas e faturas da regra são numeradas na **série desse escritório** (veja Séries de faturas) e o vencimento conta os **feriados desse escritório**. É obrigatório: uma regra sem escritório faturador fica **incompleta** e não gera pré-fatura (pendência de faturamento "Regra sem escritório faturador").

- **Caso novo:** a regra própria do caso recebe o escritório do caso. Se o caso foi aberto sem escritório, escolha o escritório faturador na regra antes de faturar.
- **Regra nova:** escolha o escritório na lista (só escritórios ativos). Um escritório inativado depois continua na regra que já o tem.
- **Mudar o escritório** vale para as próximas pré-faturas. Cada pré-fatura guarda o escritório que a regra tinha quando ela foi gerada, e a minuta e a fatura usam esse escritório, como no SISJURI: o escritório da pré-fatura não muda na revisão.
- **Regras trazidas do sistema anterior:** o escritório vem do campo **Escritório a faturar** do caso que dá as condições da regra no SISJURI (o caso mãe do agrupamento), e não do escritório do caso, que pode ser outro. Nas regras do BackOffice do LegalDesk 12, vem do escritório da regra. Se o caso não tinha escritório a faturar, ou o escritório não foi trazido, a regra fica sem escritório faturador, com uma pendência de cadastro, até alguém escolhê-lo.

### Escritório faturador de um pagador

Um pagador pode ser faturado por **outro escritório** que não o da regra: abra **Contatos e valores próprios** do pagador e escolha o **Escritório faturador**. A minuta e a fatura **desse pagador** são numeradas na série desse escritório (cada escritório continua com a sua numeração, sem saltos) e o vencimento conta os feriados dele; os outros pagadores continuam no escritório da regra. Numa mesma emissão, cada minuta recebe o número da série do escritório do seu pagador. Em branco, vale o escritório da regra.

Cada pré-fatura guarda, na geração, o escritório de cada pagador. Mudar o escritório do pagador depois vale só para as próximas pré-faturas: ao cancelar as minutas para ajustar e emitir de novo, cada pagador continua na série que a pré-fatura guardou.

Nas regras trazidas do SISJURI, o escritório próprio de um pagador do caso mãe (o escritório do pagador no cadastro de vários pagadores do caso) vira o escritório faturador desse pagador. Se esse escritório não foi trazido, o pagador fica com o escritório da regra, com uma pendência de cadastro nos casos do grupo, e a virada espera até o escritório ser trazido e a carga rodar de novo. A virada também espera quando um caso filho de um agrupamento tinha no SISJURI um pagador próprio faturado por outro escritório: aqui o caso filho é faturado com os pagadores da regra do caso mãe, e o caso filho recebe uma pendência de cadastro para a equipe da migração decidir.

## Moeda

A **moeda** da regra, a moeda própria de um pagador, a do honorário fixo e a dos limites são escolhidas numa lista: digite o código (BRL, USD) ou parte do nome (dólar) e escolha. A lista tem as **moedas ativas do escritório**, pelo código ISO 4217, com o nome no idioma do sistema ("BRL — Real brasileiro"). Uma moeda que não está na lista não pode ser escolhida; quem administra **Cotações e índices** ativa outras na aba Moedas (o link aparece no fim da lista para quem tem esse acesso).

Uma regra que já está numa moeda inativada depois continua salvando com ela; só não dá para escolhê-la de novo. Nas regras trazidas do sistema anterior, a moeda vem pelo cadastro de moedas migrado (o "R" do SISJURI vira BRL). Uma moeda antiga sem código ISO não é trocada por outra: a carga guarda a moeda padrão do escritório só para não perder a regra, a regra recebe uma pendência de cadastro com o código antigo, e a virada espera. Enquanto isso a regra **não é faturada** (pendência de faturamento "Moeda trazida sem código ISO a confirmar"). Para liberar, escolha a moeda certa ou, se a moeda mostrada estiver certa, marque **Confirmar moeda** e salve; salvar outra coisa na regra não confirma a moeda. A moeda dos limites é confirmada à parte, do mesmo jeito (**Confirmar moeda dos limites**): mudar uma das moedas não confirma a outra. Também resolve informar o código ISO dessa moeda em Cotações e índices e rodar a carga de novo.

**Data do câmbio.** Quando algo da pré-fatura está em outra moeda, a pré-fatura sempre converte pela cotação do dia anterior à geração e mostra a taxa usada. A **Data do câmbio** fica registrada na regra: a da **data da emissão da fatura** (o padrão) ou a da **data da pré-fatura**. Por enquanto ela não muda nenhum valor.

## Pagadores

Os **pagadores** são de cada regra: quem paga as faturas dela e em que percentual. Cada pagador é uma pessoa com CPF ou CNPJ (ou estrangeira), aparece uma vez e tem um **endereço de cobrança**, que deve ser um endereço dela: **a fatura e a NFS-e vão para esse endereço**. Sem endereço escolhido, vale o endereço principal.

Se a pessoa do pagador não tem nenhum endereço, o pagador fica sem **endereço de cobrança**. A regra continua **Pronta para faturar** e as pré-faturas por hora são geradas, mas a tela mostra o aviso "Atenção antes de faturar": cadastre um endereço na pessoa e escolha-o no pagador antes de emitir a fatura, que é enviada para esse endereço.

Os percentuais têm até duas casas decimais e devem somar **exatamente 100%**; o sistema confere ao salvar. Por exemplo, 60% e 40% são aceitos; 60% e 30%, não. Cada pagador pode ter o **número do pedido (PO)** do cliente, impresso nas faturas dele.

Quando duas pessoas são unificadas, os pagadores passam para o cadastro mantido; se as duas pagavam a mesma regra, os percentuais são somados.

## Contatos de faturamento

Cada pagador tem um ou mais **contatos de faturamento**: quem recebe a fatura dele. O pagador é quem deve; o contato é quem recebe. Muitas vezes são a mesma pessoa, mas nem sempre: a empresa paga, e as faturas vão para Maria, no escritório de contabilidade dela.

- Um contato é uma pessoa (que não precisa de CPF), alcançada pelo **e-mail**, **telefone** e, se for o caso, **endereço de entrega** escolhidos para ela. Em branco, valem o e-mail e o telefone principais da pessoa.
- **Exatamente um contato é o principal**: ele é o destinatário (A/C) da fatura; os demais recebem cópia.
- **A fatura e a NFS-e vão para o endereço de cobrança do pagador.** Escolha um endereço de entrega só quando a fatura for enviada para outro lugar.
- Um pagador novo começa com ele mesmo como contato principal, no seu e-mail principal.
- Se um e-mail, telefone ou endereço escolhido for removido do cadastro da pessoa, a tela avisa e usa o principal até você escolher outro.
- Quando duas pessoas são unificadas, os contatos passam para o cadastro mantido, com o e-mail escolhido.

Abra **Contatos e valores próprios** na linha do pagador para editar. Para quem ainda não está cadastrado, use **Novo contato**: basta o nome e o e-mail, sem CPF. Se já existir uma pessoa com o mesmo nome e e-mail, ela é usada.

Um **pagador** é o tomador da NFS-e e precisa de CPF ou CNPJ. Uma pessoa sem CPF/CNPJ pode ser escolhida como pagador; a regra é salva com um aviso para completar o cadastro dela antes de faturar.

## Valores próprios de um pagador

Cada pagador recebe a sua própria fatura, pela sua parte. Alguns valores podem ser diferentes para ele: **moeda**, **idioma do relatório**, **idioma da carta** e **desconto (%)**. O desconto próprio de um pagador substitui, na parte dele, os descontos percentuais da regra: por exemplo, com pagadores de 60% e 40%, desconto padrão de 10% e desconto próprio de 20% para o segundo, honorários de R$ 1.000,00 têm desconto de R$ 60,00 na parte do primeiro e de R$ 80,00 na do segundo. Em branco, vale o valor da regra.

Ao lado de cada um, a tela mostra o **valor efetivo** e de onde ele vem: "da regra" ou "deste pagador". Por exemplo, numa regra em reais, o pagador "Fictícia Holding Inc." com moeda USD fatura a sua parte em dólares ("USD (deste pagador)") e continua em português ("Português (da regra)"). Apagar a moeda dele volta a "BRL (da regra)". Quando algum pagador tem valores próprios, a seção de pagadores avisa quantos.

## Condição de vencimento

A **condição de vencimento** diz como a data de vencimento de cada fatura é calculada a partir da data de emissão:

1. **Dias após a emissão**, corridos ou só **dias úteis** do escritório (sem sábados, domingos e feriados do escritório).
2. Depois, a fatura vence:
   - **no próximo dia útil** da data calculada; ou
   - **em dias do mês** (por exemplo 15 e 30): no primeiro desses dias a partir da data calculada; se não sobrar nenhum no mês, no menor dia do mês seguinte. Um dia que o mês não tem vira o último dia do mês (dia 30 em fevereiro vira 28 ou 29). Marque **usar o próximo dia útil do mês** para que um dia que cair num fim de semana ou feriado passe para o próximo dia útil, ou para o dia útil anterior se o próximo já for no mês seguinte; ou
   - **em dias da semana** (por exemplo, sexta-feira): no primeiro desses dias a partir da data calculada; com **só na última semana do mês**, no último desses dias do mês; se ele já tiver passado da data calculada, no último do mês seguinte (nunca antes da data calculada).

Um vencimento achado por um dia do mês ou da semana que cair num sábado, domingo ou feriado do escritório faturador passa para o **próximo dia útil**, a menos que o escritório tenha desmarcado essa opção em Configurações › Faturas.

Exemplo: 10 dias após a emissão, depois dia 15 ou 30. Uma fatura emitida em 05/01 tem como referência 15/01 e vence em 15/01; uma emitida em 21/01 tem como referência 31/01, que já passou do dia 30, e vence em 15/02. O editor mostra quando venceria uma fatura emitida hoje, com os feriados do escritório do caso que a regra fatura (o caso em que ela é apresentada, senão o primeiro incluído); nas condições padrão do cliente e numa regra nova, com os feriados de todo o escritório e os nacionais.

A regra recebe a condição do **cliente** quando é criada (na ficha do cliente, **Condição de vencimento**); depois, mudar a do cliente não muda a regra. Cada **pagador** pode ter a sua, em **Valores próprios**: sem ela, vale a da regra. Sem condição na regra nem no pagador, a fatura vence tantos dias corridos depois da emissão, no próximo dia útil: os **dias do cliente** (na ficha do cliente, **Dias para vencer sem condição**) ou, sem eles, o **vencimento padrão do escritório** (Configurações › Faturas). A moeda da fatura escolhe: em reais, os dias em reais; em outra moeda, os dias em moeda estrangeira.

Na migração do SISJURI, uma regra que fatura vários casos de um agrupamento ficou com a condição do **caso principal** do agrupamento (sem condição própria, a do cliente).

## Honorário fixo e parcelas

Numa regra cujo tipo de honorário é **fixo – parcelado**, preencha as **condições do fixo**: a moeda, o **valor base** de cada parcela, a **periodicidade** (de quantos em quantos meses), a **referência inicial e final** e o **primeiro vencimento**. Sem elas, a regra fica incompleta.

**Gerar parcelas** mostra antes as parcelas que serão criadas (número, período de referência, vencimento e valor) e só as cria quando você confirma. Elas saem destas condições: a primeira vence no primeiro vencimento e as seguintes a cada tantos meses, enquanto o vencimento não passar da referência final. Cada parcela tem o seu **período de referência**: do primeiro dia do mês do vencimento anterior até o último dia do mês antes do seu vencimento (a da primeira parcela é sempre o mês anterior ao primeiro vencimento, qualquer que seja a periodicidade, como no SISJURI). Por exemplo, mensal com primeiro vencimento em 05/10/2026: a parcela que vence em 05/12/2026 é a de novembro de 2026. A referência final limita os vencimentos, não os períodos: com referência de dezembro a fevereiro e primeiro vencimento em 10/01, saem duas parcelas (de dezembro e de janeiro); para ter a de fevereiro, use referência final em março. As parcelas ficam no caso de menor número que a regra fatura.

- Só é possível gerar de novo depois de excluir as parcelas pendentes.
- Uma parcela **pendente** pode ser alterada (vencimento, valor) ou excluída.
- Com **Parcelas exigem aprovação**, cada parcela é aprovada na lista de parcelas.
- Enquanto houver parcelas pendentes, o tipo de honorário da regra não pode ser trocado.
- As parcelas fixas que se renovam sozinhas ficam registradas na regra; a renovação ainda não é feita.
- A parcela entra na pré-fatura quando o vencimento chega dentro da **antecedência** de Configurações › Honorário fixo (em reais ou em moeda estrangeira). Um cliente pode ter antecedência própria, na ficha do cliente; em branco vale a do escritório.

### Correção do valor

Com **Correção** por índice ou por câmbio, a pré-fatura corrige sozinha os valores fixos: cada parcela, o valor mínimo e a franquia em valor do misto. Ninguém digita o valor corrigido, e as condições da regra nunca mudam.

- **Por índice**: escolha o **índice de correção** (IPCA, IGP-M ou um do escritório, com os valores mês a mês em Cotações e índices), a **data-base** e a **periodicidade da correção**. O valor muda só nos meses de aniversário: a data-base mais a periodicidade (anual: 12 meses). Cada mês multiplica pelo índice do mês anterior (1 + índice ÷ 100), e o resultado é arredondado em centavos uma vez. Um índice negativo reduz o valor. Exemplo: R$ 10.000,00 com data-base em janeiro de 2026 e IPCA de 0,40% ao mês, correção anual: a parcela de dezembro de 2026 sai R$ 10.000,00; a de janeiro de 2027 sai R$ 10.490,70.
- **Por câmbio**: escolha as duas moedas; o valor é multiplicado pela cotação do fim do período de referência e dividido pela cotação da data-base (cada uma a do dia anterior). Um período que termina depois do dia em que a pré-fatura é gerada ainda não é corrigido.
- **Que mês vale?** Uma parcela é corrigida até o mês final do seu período de referência; o valor mínimo e a franquia, até o último mês do período cobrado.
- **Falta o índice de um mês**: a regra fica com a pendência **Índice de correção sem valor**, com o índice e os meses. O índice de um mês sai no mês seguinte; quando ele for informado (ou importado), gere a pré-fatura de novo. O LegalDesk nunca conta um mês sem valor como 0%.
- **Correção em menos de 12 meses**: a regra avisa e pode ser salva. A Lei 10.192/2001, art. 2º, § 1º, considera nula a correção monetária com periodicidade inferior a um ano em contratos no Brasil; confira o contrato.
- A pré-fatura mostra em cada linha corrigida o valor base, o fator e os meses usados, e a parcela fica com o valor que a pré-fatura cobrou. Cancelar a pré-fatura devolve a parcela sem esse valor.
- Sem correção, vale o valor corrigido da parcela quando há um (por exemplo, um trazido do sistema anterior), senão o valor base.

### Parcelas trazidas do SISJURI

As parcelas do SISJURI vieram para a regra que faturava os honorários do caso no mês de referência da parcela, com o mesmo valor, vencimento e período. As **pendentes** continuam pendentes; as **faturadas** vieram faturadas, com o número das faturas de cada pagador; as **baixadas** vieram baixadas. Nenhuma parcela é cobrada duas vezes: na dúvida, ela vem como faturada, com uma pendência de cadastro para conferir. A numeração é da regra (uma regra com vários casos numera as parcelas de todos eles pela data de vencimento). As condições de êxito não são parcelas e ficam guardadas para o honorário de êxito.

## Misto, valor mínimo e limites

No **misto**, além das condições do fixo, preencha o **excedente**: o **período de excedente** (de quantos em quantos meses as horas são somadas, contando da referência inicial do fixo) e a **franquia**, que é o que o fixo já inclui, em valor ou em horas. Em cada período, as horas que passarem da franquia são o excedente.

No **valor mínimo**, o mínimo é o **valor base** do fixo e o período é a **periodicidade** do fixo. Em **Cálculo**, uma regra nova usa _o maior entre as horas e o mínimo_. As regras trazidas do sistema anterior podem usar um dos outros dois cálculos que ele tinha: _excedente mais o mínimo com desconto_ (o desconto vale sobre o mínimo, mesmo quando as horas passam dele) ou _mínimo mais as horas além das incluídas_. Se o sistema anterior não dizia qual era, o campo fica em branco e a regra fica incompleta até alguém escolher. Quando mais de três períodos terminados ainda não foram cobrados (uma referência inicial no passado), a regra mostra quantos são e só os cobra depois de você usar **Cobrar os períodos**; ou mude a referência inicial.

Nos tipos **com limite**, preencha o **limite geral** (para a regra toda), o **limite por fatura** (para cada pré-fatura) ou os dois, na **moeda dos limites** (em branco, a moeda da regra). O **saldo inicial** é o que já tinha sido consumido do limite geral antes deste sistema. A tela mostra o **disponível do limite geral**, o que foi **consumido em pré-faturas** e o **saldo a faturar** do limite por fatura; esses valores não são digitados. Numa regra trazida do SISJURI, o disponível aparece como desconhecido até o consumo do limite no SISJURI ser migrado.

Quem não tem a permissão **Ver valores de faturamento** vê as condições sem os valores (base do fixo, franquia em valor, limites e saldos), não filtra nem ordena a lista por eles e exporta a lista sem essas colunas; ao salvar, os valores da regra ficam como estavam.

## Encerrar cobrança

Em **Encerrar cobrança**, marque o tipo de lançamento cuja cobrança está encerrada (honorários, tabelado, despesas ou êxito) e diga o motivo. Um tipo encerrado não é faturado: os lançamentos ficam pendentes de faturamento até você desmarcar, e com os honorários encerrados a regra não gera pré-fatura (nem horas, nem parcelas, nem valor mínimo ou excedente). O cabeçalho da regra mostra o que está encerrado e por quê, e a lista de regras filtra por **Encerrar cobrança**. Num escritório que usava o SISJURI, o encerramento de honorários e de despesas do caso foi trazido para a regra (o de despesas também encerra o tabelado, como o SISJURI fazia). Um caso filho que tinha a cobrança encerrada sozinho no SISJURI é faturado com o seu grupo, pela regra do grupo, e fica com uma pendência de cadastro para você conferir.

## Descontos

Cada regra tem a sua lista de **descontos**, na ordem em que você os quer. Para cada um:

- **Tipo:** um **percentual** (com duas casas; negativo é um acréscimo) ou um **valor fixo** na moeda da regra.
- **Casos:** todos os casos cobertos (padrão) ou alguns deles.
- **Base:** os honorários antes dos descontos (padrão) ou o valor depois dos descontos acima dele na lista.
- **Vigência:** de que mês até que mês vale; em branco, sempre.

O **desconto padrão** é o primeiro desconto em vigor no mês quando é um percentual sobre os honorários de todos os casos; um desconto cuja vigência terminou não conta. O **desconto do caso**, informado na linha de honorários do caso em _Casos e lançamentos cobertos_, substitui o desconto padrão para aquele caso.

**Por que a pré-fatura mostra o mesmo desconto duas vezes?** Quando uma pré-fatura cobre mais de um mês e os descontos em vigor mudam entre esses meses (um desconto que começa ou termina no meio do período, ou um desconto do caso que muda de um mês para outro), cada mês recebe os descontos em vigor nele: as horas de setembro têm o desconto de setembro, e as de outubro, o de outubro. Uma parcela de honorário fixo conta no seu mês de referência. Por isso o mesmo desconto pode aparecer uma vez por mês, cada linha com o seu mês e a sua base. Exemplo: desconto do caso de 10% até setembro e de 5% a partir de outubro, com R$ 400,00 de horas em cada mês: R$ 40,00 em 09/2026 e R$ 20,00 em 10/2026. Um desconto de valor fixo é dado uma vez na pré-fatura e repartido entre os meses em que vale, na proporção dos honorários de cada mês; o desconto próprio de um pagador também é calculado mês a mês sobre a parte dele, inclusive nos meses em que a regra não tem desconto. Quando os descontos são os mesmos em todos os meses, a pré-fatura mostra uma linha por desconto, como se fosse um mês só.

## Apresentação na fatura

Em **Apresentação na fatura**, registre se a regra deve ter **uma seção por caso** (padrão) ou mostrar os casos **como um só caso**, sob o número e o título de um caso da regra ou sob um título digitado, e se o caso de cada lançamento deve aparecer. Isso não muda o caso principal (pai) de nenhum caso.

## Casos e lançamentos cobertos

Cada linha da **abrangência** diz que tipo de lançamento de um caso a regra fatura, **a partir de que mês** e, se quiser, **até que mês**. Os tipos de lançamento são **honorários** (as horas e o que o tipo de honorário calcula a partir delas, como fixo, limite ou mínimo), **tabelado**, **despesas** e **êxito**.

- **Uma regra por caso, tipo e mês.** Duas regras podem faturar o mesmo caso (os honorários numa, as despesas noutra), mas nunca o mesmo tipo de lançamento no mesmo mês. Se uma linha se sobrepõe à de outra regra, o sistema recusa e diz qual regra e quais meses.
- **Cada lançamento vai para a regra do seu mês:** um lançamento de horas pelo dia trabalhado, uma despesa pela data.
- **Só casos do mesmo cliente** podem estar numa regra.
- **Sem regra, não é faturado.** Um lançamento cujo caso, tipo e mês nenhuma regra cobre pode ser lançado normalmente, mas não vai para nenhuma pré-fatura. O quadro Faturamento do caso mostra "Não coberto".

## Dois botões de salvar

**Salvar regra** salva os dados da regra e os pagadores. A abrangência é salva à parte, com **Salvar abrangência** e o motivo da mudança, porque mexe no que cada caso fatura. Enquanto a abrangência tem alterações não salvas, um aviso abaixo dela diz isso; se você clicar em **Salvar regra** nesse momento, o LegalDesk pergunta antes, porque essas alterações seriam descartadas.

## Trocar a regra de um tipo de lançamento

Na tela do caso, no quadro **Faturamento**, use **Trocar regra…** em um tipo de lançamento, escolha a nova regra (do mesmo cliente), o mês a partir do qual ela fatura e o motivo. A regra atual deixa de faturar esse tipo no mês anterior; os lançamentos de meses anteriores continuam com ela. As duas regras registram a troca no histórico.

Por exemplo, para faturar as despesas dos casos 0001 e 0002 numa regra "Despesas trimestrais" a partir de janeiro de 2027: uma despesa de 0001 de 20/12/2026 fica com a regra própria do caso; uma de 05/01/2027 vai para "Despesas trimestrais"; as horas de 0001 continuam na regra própria.

## Casos filhos

Um caso filho (com **caso principal**) é sempre faturado pelas regras do caso principal: cada tipo de lançamento do filho fica na regra que fatura o mesmo tipo no caso principal. Por isso, o LegalDesk recusa incluir um caso filho numa regra que não fatura o caso principal, ou trocar a regra de um tipo de lançamento do filho para uma regra diferente da do caso principal; a mensagem diz qual é a regra certa. No quadro **Faturamento** do caso filho, **Trocar regra…** fica desabilitado.

## Pronta para faturar

Uma regra está **pronta para faturar** quando cobre pelo menos um caso no mês atual, os percentuais dos pagadores somam 100%, tem [escritório faturador](#escritorio-faturador) e tem tudo o que o seu tipo de honorário exige. Uma regra **incompleta** pode ser salva; a tela lista o que falta, e ela não fatura enquanto estiver assim. No misto, a regra precisa também do período de excedente e da franquia; no valor mínimo, de como o mínimo é calculado; nos tipos com limite, do valor do limite.

Na lista, as abas **Prontas para faturar**, **Incompletas** e **Inativas** mostram quantas regras há em cada situação.

Percorra a lista com **Anterior** e **Próxima**, no rodapé; a posição (por exemplo "11–20 de 70") mostra onde você está, e **Por página** define quantas linhas cada página tem. Não há salto para um número de página: para chegar a uma regra, pesquise, filtre ou ordene pela coluna que você conhece.

## Gerar a pré-fatura de uma regra

Na tela da regra, **Gerar pré-fatura** gera a [pré-fatura](/prebills) só desta regra, para o período que você escolher. Se a regra já está num lote em andamento, a tela avisa. Uma regra incompleta não gera pré-fatura: ela fica com uma pendência que diz o que falta. Uma regra inativa não gera pré-fatura: ative-a antes.

## Nenhum lançamento fica sem regra

O escritório nunca deve perder faturamento porque um caso ficou sem regra. Por isso:

- **Ao lançar horas** num caso, tipo e mês que nenhuma regra cobre, o lançamento é salvo normalmente, mas a tela avisa que ele não será faturado até que uma regra o cubra, e uma **pendência de faturamento** é aberta na hora. O quadro **Faturamento** do caso lista esses meses.
- **Toda noite**, o sistema confere todos os casos e abre uma pendência para cada caso, tipo de lançamento e mês com lançamentos não faturados sem regra. Quando uma regra passa a cobri-los, ou eles são faturados, a pendência se resolve sozinha.
- Essas pendências ficam em [Pendências de faturamento](/billing-issues), com o caso, o mês e onde corrigir.
- Um caso sempre mantém ao menos uma linha de abrangência: ela pode ser encerrada, não apagada. Se um caso ficar sem regra por uma falha ao criá-lo, a conferência da noite cria a regra própria dele e abre uma pendência avisando.
- **Encerrar ou tirar abrangência** (salvar a abrangência ou inativar a regra) é recusado se deixaria sem regra lançamentos ainda não faturados; a mensagem diz quais casos e meses. Primeiro passe esses lançamentos para outra regra com **Trocar regra…** no caso, que faz as duas coisas numa ação só.

## Inativar uma regra

Use **Inativar**, informe o **último mês** que a regra fatura e o motivo. A abrangência termina nesse mês; lançamentos de meses seguintes precisam de outra regra. **Ativar** de novo não reabre a abrangência encerrada.

## Revisores da pré-fatura

Na pré-fatura, cada caso é revisado pelo fluxo do próprio caso: o revisor do caso, o sócio responsável e os outros revisores, só os que podem revisar pré-faturas. Quando ninguém do caso pode (nem do caso pai, para um caso filho), o caso vai para os **revisores da pré-fatura** desta regra, na ordem da lista. Eles **substituem** o fluxo do caso; não são uma revisão final depois dele. Sem ninguém aqui que possa revisar, o caso vai para o sócio responsável do cliente e, por último, para o revisor padrão do escritório (Configurações › Revisão de pré-faturas).

- Até 10 profissionais ativos cujo perfil tem **Revisar pré-faturas dos meus casos** ou **Revisar qualquer pré-fatura**; a busca só mostra esses.
- Mude a ordem com as setas e clique em **Salvar revisores**. A lista é salva à parte do resto da regra, e a mudança entra no histórico.
- Quem perder a permissão ou sair do escritório continua na lista com o aviso **Não pode revisar pré-faturas** e é pulado na geração: tire-o ou troque-o.
- Vale para as próximas pré-faturas; as que já estão em revisão mantêm o fluxo com que foram geradas.
- Numa regra inativa a lista só pode ser consultada, como a cobertura: reative a regra para mudá-la.

## Histórico

Toda alteração fica registrada na regra, com quem, quando, o motivo (quando pedido) e os valores antes e depois, uma alteração por linha e no idioma da tela: dados da regra ("Nome: … → …"), pagadores com seus percentuais e abrangência pelo código do caso, com o desconto do caso quando houver ("Honorários do caso 63/2: sem cobertura → a partir de 11/2026"). Alterações registradas antes deste formato aparecem como foram gravadas.

## Quem altera as regras

Quem tem a permissão **Cadastrar e alterar regras de faturamento** no perfil ativo: o Administrador, o Administrador de faturamento e o Faturista, de início. Veem as regras, o menu **Regras de faturamento**, o quadro **Faturamento** dos casos e a exportação só quem tem a permissão **Ver regras de faturamento** (nos perfis padrão: Administrador, Sócio revisor, Faturista, Administrador de faturamento e Administrador financeiro) ou pode alterar regras ou tipos de honorário: como o escritório fatura um cliente (pagadores e percentuais, tipo de honorário, observações) não aparece para advogados, estagiários ou secretárias. Quem cadastra casos também cria, sem precisar dessa permissão, a regra própria de cada caso novo. A busca de pagadores mostra o CPF completo só a quem pode exportar CPFs completos; aos demais, mascarado.

## Casos trazidos do sistema anterior

Os pagadores de cada caso migrado vieram para a regra própria do caso, exatamente como estavam. Se o sistema anterior tinha a mesma pessoa duas vezes como pagadora de um caso, as duas linhas foram mantidas, com uma **pendência de cadastro** no caso que cita as duas: confira os percentuais e deixe uma só antes de salvar a regra (o sistema não salva uma pessoa duas vezes).

## Tipos de honorário

Em [Administração › Tipos de honorário](/billing-arrangements/fee-types), o escritório dá nome aos tipos de honorário que usa, por exemplo "Hora", "Mensalidade fixa" ou "Partido mensal com excedente". Cada tipo tem:

- um **código** curto e único (por exemplo `HORA`), que não diferencia maiúsculas de minúsculas;
- um **nome** em português e, se quiser, em inglês e espanhol, para quem usa o LegalDesk nesses idiomas (sem eles, aparece o nome em português);
- um **método de cobrança**, escolhido na lista abaixo.

Todo escritório começa com um tipo para cada método (códigos `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` e `NCOBRAR`). Renomeie, inative ou crie outros à vontade. Não há exclusão: um tipo **inativo** não pode mais ser escolhido em novas regras, mas as regras que já o usam continuam com ele.

A regra própria de cada caso novo começa com o tipo **Hora** (`HORA`). Se você inativá-lo, as novas regras usam o primeiro tipo ativo com o método Hora; sem nenhum, a regra fica incompleta até alguém escolher o tipo.

O **método de cobrança** não muda depois de salvo, porque as regras com aquele tipo são cobradas por ele. Para usar outro método, crie outro tipo.

### Métodos de cobrança

Os métodos são definidos pela plataforma; o escritório não cria métodos novos, só dá nome a eles.

| Método                   | Como cobra                                                                                                                                             |
| ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Hora                     | As horas lançadas, pelos valores da tabela de honorários do caso.                                                                                      |
| Hora – limite geral      | As horas, até um limite total para a regra. O que passar do limite aparece na pré-fatura como "Excedente do limite do contrato".                       |
| Hora – limite por fatura | As horas, até um limite em cada pré-fatura. O que passar fica como saldo a faturar e é cobrado nas pré-faturas seguintes que ficarem abaixo do limite. |
| Fixo – parcelado         | Um valor fixo, em parcelas, sem depender das horas.                                                                                                    |
| Fixo e hora – misto      | Um valor fixo a cada período e, na frequência própria do excedente, as horas que passarem do valor incluído no período.                                |
| Valor mínimo             | Em cada período, o maior entre o valor das horas e um valor mínimo.                                                                                    |
| Não cobrar               | Nada é cobrado.                                                                                                                                        |

Por exemplo, no **Valor mínimo** de R$ 10.000,00 por mês: se as horas de janeiro valem R$ 8.000,00, a fatura é de R$ 10.000,00 (horas mais um "complemento ao valor mínimo" de R$ 2.000,00); se as de fevereiro valem R$ 13.500,00, a fatura é de R$ 13.500,00.

No **misto**, com R$ 10.000,00 por mês e excedente trimestral, se as horas do trimestre valem R$ 12.000,00 + R$ 7.000,00 + R$ 14.000,00 = R$ 33.000,00, o excedente cobrado no fim do trimestre é R$ 33.000,00 − R$ 30.000,00 = R$ 3.000,00: um mês abaixo do fixo compensa um mês acima.

### Quem cadastra

Quem tem a permissão **Cadastrar tipos de honorário** no perfil ativo: o Administrador e o Administrador de faturamento, de início. Veem a lista os mesmos que veem as regras.

### Ordenar e filtrar

Clique no título de uma coluna para ordenar (Shift+clique soma colunas). Em **Filtro avançado**, combine condições, por exemplo _Método de cobrança é Valor mínimo_ ou _Ativo é igual a Não_. A ordenação e os filtros ficam no endereço da página.
