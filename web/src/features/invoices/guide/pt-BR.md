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

### O PDF da fatura

Logo depois da emissão, a plataforma gera o PDF de cada fatura: a **carta de cobrança** e o **relatório da fatura** num arquivo só, no idioma do pagador. No quadro **Documentos** você acompanha a situação (**Gerando**, **Pronto** ou **PDF não gerado**) e usa **Baixar PDF**.

- Os valores do PDF são os da emissão: mudar o cadastro ou o modelo depois não altera os valores.
- **Gerar documento de novo** cria uma nova versão do PDF com o modelo atual. As versões anteriores continuam disponíveis em **Versões anteriores**.
- Se o PDF não for gerado, quem o pediu recebe uma notificação. Use **Gerar documento de novo**.
- Baixar o PDF exige ver valores de faturamento, porque o PDF mostra valores.
- Uma instalação sem o gerador de relatórios produz um **documento de teste**, marcado assim no quadro, que não deve ir ao cliente.

## Números e datas

Cada escritório de faturamento tem **uma numeração contínua de faturas**, em Administração › [Séries de faturas](/invoice-series): as faturas de uma pré-fatura recebem números seguidos, e um número nunca é reaproveitado. A emissão é sempre o dia em que a fatura foi emitida, e um número maior nunca tem data anterior à de um número menor da mesma série.

## Quem pode

| Ação                                   | Permissão                                                                                                 |
| -------------------------------------- | --------------------------------------------------------------------------------------------------------- |
| Ver todas as faturas                   | Ver faturas e minutas, Emitir faturas, Emitir minutas, Registrar aprovação de minutas ou Cancelar minutas |
| Encaminhar uma pré-fatura para faturar | Encaminhar pré-faturas                                                                                    |
| Emitir faturas                         | Emitir faturas                                                                                            |
| Ver valores e totais                   | Ver valores de faturamento                                                                                |
| Baixar o PDF                           | Ver valores de faturamento                                                                                |
| Gerar o PDF de novo                    | Emitir faturas                                                                                            |

Sem essas permissões, você vê as faturas das quais é o responsável pelo faturamento e, enquanto o seu perfil ativo revisa pré-faturas (Revisar pré-faturas dos meus casos ou Revisar qualquer pré-fatura), as faturas das pré-faturas que revisa. Você as abre pela página da pré-fatura; **Faturamento › Faturas** aparece no menu só com uma das permissões acima.
