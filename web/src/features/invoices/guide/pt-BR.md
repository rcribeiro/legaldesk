# Faturas

A **fatura** é o documento de cobrança do escritório. Cada fatura vem de uma [pré-fatura](/prebills) revisada e encaminhada para faturar: quem fatura emite as faturas e o LegalDesk cria **uma fatura por pagador** da pré-fatura, todas de uma vez, e a pré-fatura passa a **Faturada**. Ficam em **Faturamento › Faturas**.

## Lista de faturas

As abas separam as faturas por situação, cada uma com sua contagem: **Emitidas**, **Canceladas** e **Todas**. Acima da lista, os **totais da aba** somam as faturas da aba e dos filtros escolhidos, um total por moeda: o valor líquido e, abaixo, os honorários brutos e os descontos. Quando os filtros encontram mais de 50.000 faturas, **Todas** mostra "50.000+", as outras abas ficam sem contagem e a tela pede um filtro (por exemplo, pela data de emissão) antes de mostrar os totais.

Em **Filtro avançado**, filtre por número, tipo de série, escritório de faturamento, cliente, regra de faturamento, responsável pelo faturamento, emissão, vencimento, moeda, valores, situação ou número da pré-fatura. Os filtros aparecem como etiquetas e ficam no endereço da página. Clique em **Número**, **Emissão** ou **Vencimento** para ordenar; a lista começa pelas faturas mais recentes. **Exportar** baixa todas as faturas da aba aberta, com os mesmos filtros e a mesma ordem.

O nome do pagador não é um filtro: filtre pelo cliente. Os valores só aparecem se o seu perfil pode ver valores de faturamento; sem isso, as colunas de valor, os filtros de valor e os totais ficam ocultos.

## Página da fatura

A página mostra a fatura como foi emitida:

- **Cabeçalho**: número (com o prefixo da série), série e escritório de faturamento, situação, cliente, regra de faturamento e um link para a pré-fatura.
- **Destinatário**: nome, CPF/CNPJ, endereço, pedido de compra, contatos de faturamento e condição de pagamento do pagador **como estavam na emissão**. Mudar o cadastro depois não altera uma fatura já emitida.
- **Valores**: emissão, vencimento, honorários brutos, descontos e valor líquido, na moeda da pré-fatura e, para um pagador faturado em outra moeda, também nessa moeda, com a cotação usada.
- **Casos**: o valor deste pagador em cada caso e os descontos aplicados. Os lançamentos (horas e parcelas) estão na pré-fatura, pelo valor total, antes da divisão entre os pagadores.
- **Histórico**: quem emitiu ou cancelou, e quando.

## Números e datas

Cada escritório de faturamento tem **uma numeração contínua de faturas**, em Administração › [Séries de faturas](/invoice-series): as faturas de uma pré-fatura recebem números seguidos, e um número nunca é reaproveitado. A emissão é sempre o dia em que a fatura foi emitida, e um número maior nunca tem data anterior à de um número menor da mesma série.

## Reemitir e cancelar

Uma fatura emitida não é apagada nem editada: ela é **cancelada**, guarda o número, os valores e o motivo, e aparece na aba **Canceladas**. Na página da fatura há três ações, cada uma com um diálogo de confirmação. Os botões ficam desabilitados, com o motivo ao lado, quando o seu perfil não permite, quando a pré-fatura não está **Faturada** ou enquanto os lançamentos da pré-fatura ainda estão sendo atualizados por uma ação anterior (alguns minutos numa pré-fatura grande).

### Reemitir

Use quando só os dados de cobrança precisam mudar: o endereço, o pedido de compra, os contatos, os textos da fatura ou o vencimento. A fatura é cancelada e uma nova é emitida **com os mesmos valores**, o **próximo número da mesma série** e **emissão hoje**. A nova fatura leva o endereço, o pedido de compra e os contatos de faturamento atuais do pagador na regra de faturamento, e o nome e o CPF/CNPJ atuais da pessoa. Os textos que você escrever saem na nova fatura no lugar dos textos da pré-fatura. Antes de confirmar, o diálogo mostra a nova data de emissão, o vencimento calculado e o vencimento atual, e o nome e o CPF/CNPJ do pagador como estavam e como ficarão, quando mudaram (se a reemissão não for possível, por exemplo porque o pagador saiu da regra de faturamento, o diálogo diz por quê e o botão Reemitir fica desativado); o novo vencimento é o que você digitar ou, em branco, é calculado de novo pela condição de pagamento atual da regra de faturamento, a partir de hoje. A pré-fatura continua **Faturada** e os lançamentos não mudam. A página mostra **Substitui a fatura** na nova e **Substituída pela fatura** na antiga.

Por que um número novo? A numeração de faturas é contínua e nunca volta: um número usado, mesmo cancelado, não é emitido de novo.

Reemitir não serve quando o pagador saiu da regra de faturamento ou passou a ser outra pessoa: outro devedor é outra fatura. Use **Cancelar e liberar lançamentos** e gere uma nova pré-fatura (Cancelar e corrigir mantém os pagadores da pré-fatura).

### Cancelar e corrigir

Use quando os valores precisam mudar. **Todas as faturas emitidas da pré-fatura** são canceladas (o diálogo diz quais), e a pré-fatura volta para **Em ajuste** com o que corrigir e os mesmos lançamentos, que deixam de estar faturados. Depois de ajustada, revisada e emitida de novo, cada fatura nova recebe um número novo e **substitui** a fatura cancelada do mesmo pagador. Parcelas de honorário fixo e períodos de mínimo voltam para a pré-fatura, e o que ela consumiu de um teto volta a ficar reservado para ela.

### Cancelar e liberar lançamentos

Use quando a cobrança não deve ser feita por esta pré-fatura. **Todas as faturas emitidas da pré-fatura** são canceladas, a pré-fatura também, e os lançamentos voltam a não faturados, livres para a próxima pré-fatura. Parcelas de honorário fixo voltam a pendentes (com o valor que tinham antes de uma correção nesta pré-fatura), períodos de mínimo voltam a abertos e o que a pré-fatura reservou de um teto, ou deixou de saldo para a próxima, é devolvido.

### Quando o cancelamento é recusado

- **Saldo usado por outras pré-faturas**: a pré-fatura deixou saldo de um teto por fatura para a próxima, e pré-faturas já faturadas usaram esse saldo, de modo que devolvê-lo deixaria o saldo negativo. Cancele-as primeiro; a mensagem diz quais são. Uma pré-fatura ainda em revisão que usou o saldo não impede **Cancelar e corrigir**, que mantém o saldo; já **Cancelar e liberar lançamentos** é recusado enquanto ela tiver esse saldo, e a mensagem a indica.
- **As faturas mudaram**: alguém reemitiu uma fatura da pré-fatura depois que você abriu a página. Recarregue e confira.
- **Lançamentos ainda em atualização**: aguarde alguns minutos e tente de novo.

## Quem pode

| Ação                                                | Permissão                                                                                                                                     |
| --------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| Ver todas as faturas                                | Ver faturas e minutas, Emitir faturas, Emitir minutas, Registrar aprovação de minutas, Cancelar minutas, Reemitir faturas ou Cancelar faturas |
| Encaminhar uma pré-fatura para faturar              | Encaminhar pré-faturas                                                                                                                        |
| Emitir faturas                                      | Emitir faturas                                                                                                                                |
| Reemitir faturas                                    | Reemitir faturas                                                                                                                              |
| Cancelar e corrigir, Cancelar e liberar lançamentos | Cancelar faturas                                                                                                                              |
| Ver valores e totais                                | Ver valores de faturamento                                                                                                                    |

Sem essas permissões, você vê as faturas das quais é o responsável pelo faturamento e, enquanto o seu perfil ativo revisa pré-faturas (Revisar pré-faturas dos meus casos ou Revisar qualquer pré-fatura), as faturas das pré-faturas que revisa. Você as abre pela página da pré-fatura; **Faturamento › Faturas** aparece no menu só com uma das permissões acima.
