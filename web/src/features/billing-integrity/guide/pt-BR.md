# Integridade do faturamento

Em **Administração › Integridade do faturamento**, o administrador acompanha uma conferência que a plataforma faz sozinha, toda noite, depois das 2h (horário de Brasília). Ela compara os números do faturamento entre si: os totais das pré-faturas, a numeração das séries de faturas e minutas, os valores das faturas e minutas emitidas e os lançamentos de horas faturados. Se algo não bate, a divergência aparece nesta página.

## Nada a fazer no faturamento

Estas são verificações da própria plataforma. **Nenhum usuário causou estas divergências** e **nada nesta página altera o faturamento**: não há botões, e o trabalho da equipe de faturamento continua normalmente. Se aparecer uma divergência **aberta**, fale com o suporte informando o **código** da verificação (por exemplo `invoice-number-gap`) e o documento mostrado na linha.

## Abertas, a confirmar e resolvidas

- **A confirmar:** a divergência foi vista uma vez. Um documento pode estar sendo salvo no exato momento da conferência; por isso a plataforma espera a noite seguinte. Se ela não aparecer de novo, passa para **Resolvidas**.
- **Abertas:** a divergência foi vista em duas noites seguidas. É nesta aba que vale falar com o suporte.
- **Resolvidas:** a conferência deixou de encontrar a divergência; a linha mostra quando.

Acima das abas, a **última verificação** diz quando rodou, quantos itens conferiu, quantas divergências encontrou e quantas resolveu. Uma pré-fatura cujos lançamentos ainda estavam sendo atualizados fica para a noite seguinte; se a mesma atualização ainda não tiver terminado, isso vira uma divergência. Se a verificação encontrar divergências demais de um mesmo tipo (mais de mil), ela guarda as primeiras e mostra quantas deixou de guardar: fale com o suporte. Antes da primeira noite, a página avisa que a verificação ainda não rodou.

## O que cada verificação confere

| Verificação                                | Código                       | O que significa                                                                                                                         |
| ------------------------------------------ | ---------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| Totais da pré-fatura × casos               | `prebill-totals-sections`    | Os totais da pré-fatura não batem com a soma dos seus casos.                                                                            |
| Totais da pré-fatura × pagadores           | `prebill-totals-payors`      | Os valores dos pagadores não somam os totais da pré-fatura.                                                                             |
| Números pulados na série                   | `invoice-number-gap`         | Faltam números numa série de faturas ou minutas, sem faixa reservada nem alteração do administrador que explique.                       |
| Último número emitido da série             | `invoice-highest-issued`     | Há documento com número acima do último emitido da série, ou o próximo número não está acima dele.                                      |
| Fatura em duplicidade                      | `invoice-live-duplicate`     | Duas faturas emitidas para a mesma pré-fatura e o mesmo pagador.                                                                        |
| Valores da emissão                         | `issuance-amounts`           | Os valores de uma fatura ou minuta diferem dos registrados na sua emissão.                                                              |
| Fatura × minuta                            | `draft-invoice-mismatch`     | Uma fatura emitida a partir de minutas aprovadas não confere com a sua minuta.                                                          |
| Lançamentos não marcados como faturados    | `entries-not-billed`         | Lançamentos de horas de uma pré-fatura já faturada não estão marcados como Faturados por uma das suas faturas nem com write-off (W.O.). |
| Lançamentos faturados por fatura cancelada | `entries-billed-by-canceled` | Lançamentos de horas continuam marcados como Faturados por uma fatura cancelada que não foi reemitida.                                  |
| Lançamentos ainda em atualização           | `entries-still-marking`      | A marcação dos lançamentos de horas de uma pré-fatura faturada não terminou desde a verificação anterior.                               |

## Ler uma divergência

Cada linha mostra a verificação, o documento (pré-fatura, fatura, minuta ou série, com o número; a pré-fatura, a fatura e a série abrem num clique), quando foi vista pela primeira e pela última vez e quantas vezes. Em **Ver detalhes** aparecem os valores comparados lado a lado, com a linha que diverge destacada, ou os números que faltam na série, ou os lançamentos envolvidos. São esses detalhes que o suporte vai pedir.
