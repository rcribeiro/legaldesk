# Minutas

A **minuta** é o documento que o cliente aprova antes de o escritório faturar. Cada minuta vem de uma [pré-fatura](/prebills) revisada e encaminhada para minuta: quem fatura emite as minutas e o LegalDesk cria **uma minuta por pagador** da pré-fatura, todas de uma vez. Ficam em **Faturamento › Minutas**.

## Lista de minutas

As abas separam as minutas por situação, cada uma com sua contagem: **Aguardando aprovação**, **Aprovadas**, **Faturadas**, **Canceladas** e **Todas**. Filtre por cliente, por data de emissão (de, até) ou por número (no cliente, digite parte do nome ou do código e escolha na lista; o ⓘ ao lado de **Número** explica o que digitar); os filtros aparecem como etiquetas e ficam no endereço da página. **Exportar** baixa todas as minutas da aba aberta, com os mesmos filtros.

Os valores só aparecem se o seu perfil pode ver valores de faturamento. Sem isso, as colunas de valor ficam ocultas.

## Página da minuta

A página mostra a minuta como foi emitida:

- **Destinatário**: nome, CPF/CNPJ, endereço, pedido de compra, contatos de faturamento e condição de pagamento do pagador **como estavam na emissão**. Mudar o cadastro da pessoa depois não altera uma minuta já emitida; cancele e emita de novo para usar os dados novos.
- **Valores**: honorários brutos, descontos e valor líquido, na moeda da pré-fatura e, para um pagador faturado em outra moeda, também nessa moeda, com as cotações congeladas na pré-fatura.
- **Casos**: a parte de cada caso nos valores deste pagador e os descontos aplicados a ele.
- **Histórico**: quem emitiu, aprovou, desfez uma aprovação ou cancelou, quando e por quê.

### O PDF da minuta

Logo depois da emissão, a plataforma gera o PDF de cada minuta: a **carta de cobrança** e o **relatório da fatura** num arquivo só, no idioma do pagador. No quadro **Documentos** você acompanha a situação (**Gerando**, **Pronto** ou **PDF não gerado**) e usa **Baixar PDF**.

- Os valores do PDF são os da emissão: mudar o cadastro ou o modelo depois não altera os valores.
- **Gerar documento de novo** cria uma nova versão do PDF com o modelo atual. As versões anteriores continuam disponíveis em **Versões anteriores**.
- Se o PDF não for gerado, quem o pediu recebe uma notificação. Use **Gerar documento de novo**.
- Baixar o PDF exige ver valores de faturamento, porque o PDF mostra valores.
- Uma instalação sem o gerador de relatórios produz um **documento de teste**, marcado assim no quadro, que não deve ir ao cliente.
- O PDF de uma minuta leva a marca **MINUTA** em todas as páginas.

## Números e datas

- **Número**: as minutas têm numeração própria, separada das faturas, com **uma sequência contínua por escritório de faturamento** (Administração › [Séries de faturas](/invoice-series)). As minutas de uma pré-fatura recebem números seguidos; um pagador com [escritório faturador próprio](/billing-arrangements) recebe o número da sequência desse escritório. Um número nunca é reaproveitado: a minuta cancelada guarda o seu número, e a minuta de valor zero é numerada e emitida como as outras.
- **Emissão**: sempre o dia da emissão, no fuso horário do escritório. Uma emissão que começa antes da meia-noite e recebe o número depois dela é datada do novo dia, com o vencimento recalculado a partir dele, e nenhuma minuta recebe data anterior à da última minuta numerada na mesma série: assim um número maior nunca tem data anterior à de um número menor.
- **Vencimento**: pela condição de pagamento do próprio pagador; se ele não tiver, pela da regra de faturamento; se nenhuma, pelos dias padrão (os do cliente, para moeda nacional ou estrangeira, senão os do escritório em Configurações). Os dias padrão sempre terminam num dia útil. Para condições por dia do mês ou dia da semana, a configuração **Levar o vencimento que cair em fim de semana ou feriado para o próximo dia útil** decide se essa data muda. Os dias úteis são os **do calendário do escritório de faturamento** (o próprio do pagador, quando ele tem um), com os seus feriados. Quem fatura pode mudar o vencimento de cada minuta ao emitir, nunca para antes da emissão.

## Aprovar uma minuta

Quando o cliente aprovar, abra a minuta e escolha **Registrar aprovação**. Você pode anotar quem aprovou no cliente e como (por exemplo, o e-mail). A minuta passa a **Aprovada**. Se foi registrada por engano, **Desfazer aprovação** a volta para **Aguardando aprovação**, com um motivo que fica no histórico.

Uma minuta nunca é aprovada sozinha: ela espera alguém registrar a aprovação do cliente.

## Emitir as faturas

Com as minutas aprovadas, abra uma delas e escolha **Emitir fatura**. As minutas da mesma pré-fatura viram faturas **juntas**, uma por minuta:

- cada fatura leva **os mesmos valores** da minuta e os dados do pagador como estavam nela;
- o número vem da série de **faturas** do escritório (diferente da sequência das minutas), e a data é a do dia da emissão;
- o vencimento é recalculado a partir da nova data, pela condição de pagamento em vigor na emissão (uma mudança feita depois da minuta vale para a fatura); as cotações são as da minuta;
- as minutas passam a **Faturada**, e a página de cada uma mostra **Ver fatura**.

Na lista de minutas, marque as minutas aguardando aprovação ou aprovadas (até 500 por vez) e escolha **Emitir faturas**: cada pré-fatura marcada tem as suas minutas emitidas juntas, em segundo plano.

Se o escritório exige a aprovação da minuta pelo cliente (configuração **Exigir aprovação da minuta pelo cliente**), todas as minutas da pré-fatura precisam estar **Aprovadas**; uma aprovação desfeita antes de a emissão terminar faz a emissão ser recusada, sem usar número, e a pré-fatura volta a **Minuta emitida**. Sem essa exigência, as minutas que aguardam aprovação também viram faturas. Uma pré-fatura tem no máximo uma fatura emitida por pagador.

### Emitir mesmo assim, sem a aprovação do cliente

Quando o escritório exige a aprovação e alguma minuta da pré-fatura ainda aguarda o cliente, **Emitir fatura** fica indisponível. Quem tem a permissão **Emitir faturas de minutas não aprovadas** (por padrão, o Administrador de faturamento e o Administrador, que tem todas as permissões) vê no lugar **Emitir mesmo assim**:

- a confirmação lista, por número e pagador, todas as minutas da pré-fatura que aguardam aprovação; confira antes de confirmar;
- as faturas saem com os mesmos valores das minutas, como numa emissão normal;
- fica registrado com o seu nome: o histórico da pré-fatura mostra **Faturas emitidas sem aprovação do cliente**, e o de cada uma dessas minutas, **Faturada sem aprovação do cliente**.

Se outra minuta perder a aprovação depois que você abriu a página, a emissão é recusada sem usar número: confira a lista atualizada e confirme de novo. A emissão também é recusada, sem usar número, se a permissão for retirada do seu perfil antes de terminar. **Emitir faturas** na lista de minutas nunca emite sem aprovação; para isso, abra uma minuta da pré-fatura. Com mais de 100 minutas aguardando aprovação na mesma pré-fatura, registre as aprovações antes de emitir.

## Cancelar minutas e ajustar

Se o cliente pedir mudanças, abra a pré-fatura e escolha **Cancelar minutas e ajustar**. **Todas** as minutas daquela pré-fatura são canceladas (os números ficam guardados) e a pré-fatura passa a **Em ajuste**, com a sua instrução. Depois, **Retornar à revisão** a reabre para ser ajustada, encaminhada de novo e ter novas minutas emitidas, com novos números.

## Quem pode

| Ação                                           | Permissão                                                |
| ---------------------------------------------- | -------------------------------------------------------- |
| Ver todas as minutas                           | Ver faturas e minutas, ou qualquer permissão de minutas  |
| Encaminhar uma pré-fatura para minuta          | Encaminhar pré-faturas                                   |
| Emitir minutas                                 | Emitir minutas                                           |
| Registrar ou desfazer uma aprovação            | Registrar aprovação de minutas                           |
| Emitir as faturas das minutas                  | Emitir faturas                                           |
| Emitir mesmo assim, sem a aprovação do cliente | Emitir faturas e Emitir faturas de minutas não aprovadas |
| Cancelar minutas e ajustar                     | Cancelar minutas                                         |
| Baixar o PDF da minuta                         | Ver valores de faturamento                               |
| Gerar o PDF da minuta de novo                  | Emitir minutas                                           |

Sem essas permissões, você vê as minutas das pré-faturas que revisa, ou das quais é o advogado responsável pelo faturamento.
