# Configurações

Em **Administração › Configurações**, os **administradores do escritório** definem opções que valem para todo o escritório. Cada vez que você salva, o LegalDesk cria uma **nova versão da configuração**, com quem alterou e quando; uma versão anterior pode ser restaurada. Se outra pessoa salvou depois que você abriu a tela, o LegalDesk avisa e pede para recarregar, para que nenhuma alteração seja perdida sem ser vista.

## Lançamento de horas

| Campo                                               | O que faz                                                                                                                                                                                                                                                                                                      |
| --------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Unidade de tempo (minutos)**                      | O tempo lançado é arredondado para cima em múltiplos deste valor: 10 (padrão), 6, 5, 1 ou outro de 1 a 60. Com 6, `0:07` vira `0:12`. Vale para lançamentos novos e para tempos alterados; os já salvos não mudam.                                                                                             |
| **Cliente de tempo complementar**                   | O cliente interno do escritório. Somente os casos dele aceitam lançamentos em **datas futuras**, por exemplo férias programadas. Em branco, nenhum caso aceita datas futuras.                                                                                                                                  |
| **Caso de férias**                                  | O caso do cliente de tempo complementar em que as férias são lançadas. Escolha antes o cliente.                                                                                                                                                                                                                |
| **Tipo de atividade das férias**                    | O tipo de atividade dos lançamentos criados pelas férias agendadas.                                                                                                                                                                                                                                            |
| **Exigir justificativa para cortar tempo revisado** | Ligado, quem revisa as horas por caso precisa explicar por que deixa o tempo revisado abaixo do tempo trabalhado; a justificativa fica no histórico do lançamento. Desligado (padrão), não pede.                                                                                                               |
| **Exibir o tempo produtivo**                        | Ligado, o timesheet e a revisão por caso mostram o **tempo produtivo**: o tempo que conta nos relatórios de produtividade. Ele acompanha o tempo trabalhado até que um revisor o mude, nunca passa do tempo trabalhado e não muda o valor cobrado. Desligado (padrão), ele não aparece, mas continua guardado. |

Para buscar o cliente, digite parte do nome, do código ou do CNPJ/CPF e escolha-o na lista; **Remover** deixa o campo em branco. Clique em **Salvar**: a tela confirma com o número da nova versão.

Na migração do LegalDesk 12, estes campos vêm das preferências equivalentes de lá. **Até a virada, cada pré-carga traz de novo os valores do sistema anterior**: o que for alterado aqui antes disso volta ao valor de lá.

Mudar a unidade de tempo não altera lançamentos já salvos: o tempo de um lançamento só muda quando alguém digita outro tempo. Publicar outras alterações da configuração ou desfazer uma versão também não muda estas configurações, a não ser que se peça explicitamente; cada alteração fica registrada com o valor anterior e o novo. Se um cliente ou caso escolhido aqui deixar de ser válido, a tela mostra um aviso e a configuração fica sem efeito até ser revista.

## Corte de timesheet

Define quando os dias passados **fecham para lançamentos** (veja o guia do Timesheet). Ligue um ou mais tipos; um dia fica fechado quando qualquer um deles o fechou:

| Campo                                    | O que faz                                                                                                                                                                                                                                                                                                               |
| ---------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Corte mensal**                         | Cada mês fecha depois do seu último dia, mais a tolerância.                                                                                                                                                                                                                                                             |
| **Corte quinzenal**                      | Os dias 1 a 15 e 16 ao fim do mês fecham separadamente.                                                                                                                                                                                                                                                                 |
| **Corte no dia**                         | Os períodos terminam neste dia de cada mês (no último dia, se o mês for mais curto). **Desligado** não usa este corte.                                                                                                                                                                                                  |
| **Corte semanal**                        | A semana começa no dia escolhido e termina na véspera do próximo: com segunda-feira, de segunda a domingo. Ela fecha **no dia escolhido**, mais a tolerância: com 0 dias, no próprio dia (mesmo que seja fim de semana ou feriado), no horário informado ou à 00:00; com 1, no dia útil seguinte, como no LegalDesk 12. |
| **Corte por dias úteis**                 | Um dia fecha quando fica este número de dias úteis no passado (1 a 60). Em branco, desligado.                                                                                                                                                                                                                           |
| **Tolerância (dias úteis)** e **Até às** | Para cada corte ligado, exceto o por dias úteis: quantos dias úteis o período fica aberto depois do seu último dia (0 a 30) e até que horário do último desses dias. Sem horário, até o fim do dia. Com 0 dias, o período fecha no fim do seu último dia e o horário não conta.                                         |

Os dias úteis são de segunda a sexta, menos os **feriados do escritório** (Administração › Feriados do escritório) que valem para a unidade de cada profissional naquele mês; por isso o mesmo período pode fechar em dias diferentes em unidades diferentes. Clique em **Salvar corte**: a tela confirma com o número da nova versão. O corte vale a partir daí para todos os usuários, exceto os perfis com a exceção **Pode lançar em período fechado**.

**Prazo para corrigir recusados (dias úteis)**, de 0 a 30 (2 por padrão): quando um revisor recusa um lançamento, o profissional pode corrigi-lo ou excluí-lo até o fim desse dia útil depois da recusa, mesmo que o dia do lançamento já esteja fechado pelo corte; com 0, até o fim do dia da recusa. Veja **Revisão de horas** no guia do Timesheet.

Na migração do LegalDesk 12, o corte e as tolerâncias vêm das preferências gerais de corte de horas de lá, como estão. O corte quinzenal é novo.

## Lembretes de horas faltando

**Enviar lembretes de horas faltando e resumos para os responsáveis** (ligado de início) faz o LegalDesk avisar cada profissional, nos dias úteis, quando faltam horas nos dias que ele ainda pode lançar, e avisar os responsáveis dos grupos de trabalho sobre os integrantes. **Tolerância (minutos)**, de 0 a 120, ignora um dia que falte até isso. Cada usuário escolhe o horário e a frequência do resumo em Preferências › Notificações.

## Numeração

Define como os **casos** e os **clientes** recebem seu código.

| Campo                         | O que faz                                                                                                                                                                                                                                                                           |
| ----------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Numeração dos casos**       | **Por cliente** (padrão): cada cliente começa no caso 1. **Única para todo o escritório**: uma só sequência para todos os casos, qualquer que seja o cliente. Vale para os casos novos; os números existentes não mudam.                                                            |
| **Formato do código do caso** | Como o caso aparece em todas as telas, exportações e faturas: `{client}` é o código do cliente, `{number}` o número do caso e `{number:3}` o número com 3 dígitos (`007`). Separadores `/ - . _` e letras (um prefixo) também valem. A tela mostra um exemplo enquanto você digita. |
| **Permitir digitar o código** | Ao cadastrar um cliente ou caso aparece o campo do código; em branco, ele recebe o próximo da sequência. Um código digitado precisa estar livre.                                                                                                                                    |

Exemplos: `{client}/{number}` (padrão) escreve **1023/7**; `{client}-{number:3}` escreve **1023-007**; com a numeração única, `{number:6}` escreve **104234**. Com a numeração por cliente, o formato precisa ter `{client}`, e entre `{client}` e `{number}` precisa haver um separador, para que dois casos nunca tenham o mesmo código.

**A sequência só sobe.** O próximo número é o maior da sequência mais um; um número que ficou livre (por exemplo, depois de um número digitado mais alto) não volta a ser usado. Um número digitado acima da sequência a faz continuar dele: com o cliente 1023 no caso 7, digitar 15 cria o **1023/15**, e o próximo será o **1023/16**.

Ao mudar o formato, os códigos de todos os casos são **atualizados em segundo plano**; a tela mostra "Atualizando códigos: n de N" até terminar. Enquanto isso, e depois, o caso continua sendo encontrado pelo código do cliente e o número, com qualquer separador (`1023/7`, `1023-7`).

Na migração, a numeração vem da preferência de numeração de casos do sistema anterior (LegalDesk 12 ou SISJURI), os códigos migrados são mantidos como estão, a digitação do código fica permitida e cada sequência continua depois do maior número migrado.

## Horas decimais

Onde o LegalDesk mostra horas decimais (por exemplo, no total da semana do Timesheet), elas são sempre calculadas a partir do **total em minutos**, com **duas casas decimais**, arredondando a metade para cima: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por isso, a soma de valores já arredondados pode diferir do total em centésimos.

## Exportações

**Dias que os arquivos exportados ficam disponíveis** (de 1 a 30; padrão 7): por quanto tempo depois de pronto o arquivo de uma exportação pode ser baixado em [Minhas exportações](/exports). Depois disso o arquivo é apagado e a exportação fica como Expirada; o registro de quem exportou o quê continua por 5 anos. Um prazo menor reduz o tempo em que cópias de dados pessoais ficam guardadas.

## Cotações

**Quando o mesmo dia tem duas cotações** (padrão: vale a informada pelo escritório): se um dia tem a PTAX e uma cotação informada pelo escritório para o mesmo par de moedas, vale a escolhida aqui. **Dias úteis para trás sem cotação** (0 a 10; padrão 5): se o dia anterior à data de uma conversão não tem cotação (fim de semana ou feriado), vale a mais recente destes dias úteis anteriores; com 0, só vale o dia exato, como no SISJURI. **Importar a PTAX do Banco Central** (ligado por padrão): desligado, o escritório informa todas as cotações em [Cotações e índices](/indicators).

## Feriados

**Incluir sozinho os feriados nacionais do próximo ano** (desligado por padrão): todo ano, a partir de 1º de novembro, se os feriados nacionais do ano seguinte ainda não estiverem cadastrados, o LegalDesk os inclui conforme a lei (Lei 662/1949, Lei 6.802/1980 e Lei 14.759/2023) e avisa os administradores. Desligado, ele só avisa, com o link para importá-los em Feriados do escritório. Carnaval, Quarta-feira de Cinzas, Sexta-feira da Paixão e Corpus Christi nunca entram sozinhos, porque dependem de lei estadual ou municipal.

## Valor das horas

O valor de um lançamento é o **valor-hora vezes o tempo revisado**. Em **Arredondamento do valor de cada lançamento**, escolha entre arredondar **ao centavo em cada lançamento** (o padrão; por exemplo, 70 minutos a R$ 415,00 valem R$ 484,17) ou **não arredondar** e deixar o arredondamento para o total da pré-fatura (os mesmos 70 minutos valem R$ 484,1666…). Escritórios que vieram do SISJURI começam sem arredondar, como ele guardava o valor. O arredondamento é sempre o comercial: meio centavo arredonda para cima.

**Segurar pré-faturas até a revisão por caso** (desligado por padrão): ligado, uma regra de faturamento só gera pré-fatura quando todos os lançamentos cobráveis do período estiverem revisados por caso. Até lá, ela fica com a pendência de faturamento **Horas aguardando revisão por caso**, que diz quantos lançamentos de cada caso faltam. Desligado, a pré-fatura sai na hora, e cada linha mostra se o lançamento já foi revisado.

## Honorário fixo

- **Antecedência das parcelas** (em reais e em moeda estrangeira): uma parcela de honorário fixo entra na pré-fatura quando vence até tantos dias depois da data final do período faturado. Um cliente pode ter antecedência própria, na ficha do cliente.
- **Lançamentos do período da parcela vão com ela**: numa regra de honorário fixo, as horas faturáveis do período de referência de uma parcela faturada aparecem com ela a 0,00 e ficam faturadas; desmarcado, ficam pendentes de faturamento.

Num escritório que usava o SISJURI, os dois vieram das preferências do SISJURI (dias de antecedência do vencimento, nacional e internacional, e vínculo das horas à fatura do fixo).

## Limites

**Emitir pré-fatura com o limite esgotado** (desligado por padrão): numa regra por hora com limite geral que já foi todo faturado (ou está reservado em pré-faturas abertas), ligado, a pré-fatura sai zerada, com a linha **Excedente do limite do contrato** tirando os honorários, e as horas ficam faturadas; desligado, a regra fica com a pendência **Limite do contrato esgotado** e as horas continuam a faturar. Num escritório que usava o SISJURI, vem da preferência de emitir pré-fatura com o limite total excedido.

## Revisão de pré-faturas

O **revisor padrão de pré-faturas** revisa o caso de uma pré-fatura quando ninguém mais pode revisá-lo. Na geração, cada caso vai para o primeiro que pode revisar pré-faturas, nesta ordem: o revisor do caso, o sócio responsável e os outros revisores do caso; o caso pai (para um caso filho); os revisores da pré-fatura da regra de faturamento; o sócio responsável do cliente; e, por último, este revisor padrão. Só aparecem para escolha profissionais ativos com usuário cujo perfil tem **Revisar pré-faturas dos meus casos** ou **Revisar qualquer pré-fatura**.

**É obrigatório antes da primeira pré-fatura.** Enquanto não estiver definido, a geração de pré-faturas é recusada, com uma mensagem que traz aqui. Assim nenhum caso fica sem alguém que possa revisá-lo. Ele pode ser trocado, mas não removido. Se o revisor padrão perder a permissão ou sair do escritório, ele continua salvo e a tela mostra um aviso, mas ele passa a contar como não definido: a geração de pré-faturas é recusada até você escolher outro.

## Faturas

**Vencimento padrão** (em reais e em moeda estrangeira, padrão 30 dias): para um pagador sem condição de vencimento própria, da regra ou do cliente, a fatura vence tantos dias corridos depois da emissão, no próximo dia útil. Um cliente pode ter os seus próprios dias, em reais e em moeda estrangeira, no cartão **Condição de vencimento**; a moeda da fatura escolhe qual vale. No escritório que usava o SISJURI, os dois vêm das preferências de sugestão de vencimento, do escritório e de cada cliente.

**Levar o vencimento que cair em fim de semana ou feriado para o próximo dia útil** (marcado por padrão): quando a condição de vencimento acha um dia do mês ou dia da semana que é sábado, domingo ou feriado do escritório faturador, a fatura vence no próximo dia útil. Desmarque para manter a data achada, como o SISJURI fazia.

**Avisar ao emitir quando a cotação tiver mais de (dias)** (7 por padrão): a janela que emite as minutas avisa quando uma cotação congelada na pré-fatura é mais antiga que isso. O aviso nunca bloqueia a emissão; 0 o desliga.
