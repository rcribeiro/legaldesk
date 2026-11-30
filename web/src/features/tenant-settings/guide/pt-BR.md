# Configurações

Em **Administração › Configurações**, os **administradores do escritório** definem opções que valem para todo o escritório. Cada vez que você salva, o LegalDesk cria uma **nova versão da configuração**, com quem alterou e quando; uma versão anterior pode ser restaurada. Se outra pessoa salvou depois que você abriu a tela, o LegalDesk avisa e pede para recarregar, para que nenhuma alteração seja perdida sem ser vista.

## Lançamento de horas

| Campo                             | O que faz                                                                                                                                                                                                          |
| --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Unidade de tempo (minutos)**    | O tempo lançado é arredondado para cima em múltiplos deste valor: 10 (padrão), 6, 5, 1 ou outro de 1 a 60. Com 6, `0:07` vira `0:12`. Vale para lançamentos novos e para tempos alterados; os já salvos não mudam. |
| **Cliente de tempo complementar** | O cliente interno do escritório. Somente os casos dele aceitam lançamentos em **datas futuras**, por exemplo férias programadas. Em branco, nenhum caso aceita datas futuras.                                      |
| **Caso de férias**                | O caso do cliente de tempo complementar em que as férias são lançadas. Escolha antes o cliente.                                                                                                                    |

Para buscar o cliente, digite parte do nome, do código ou do CNPJ/CPF e escolha-o na lista; **Remover** deixa o campo em branco. Clique em **Salvar**: a tela confirma com o número da nova versão.

Na migração do LegalDesk 12, estes campos vêm das preferências _UT_QUANT_MINUTOS_, _CLIENTE_TEMPOCOMP_ e _CASO_FERIAS_. **Até a virada, cada pré-carga traz de novo os valores do sistema anterior**: o que for alterado aqui antes disso volta ao valor de lá.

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

Os dias úteis são de segunda a sexta, menos os **feriados do escritório** (Administração › Feriados do escritório). Clique em **Salvar corte**: a tela confirma com o número da nova versão. O corte vale a partir daí para todos os usuários, exceto os perfis com a exceção **Pode lançar em período fechado**.

Na migração do LegalDesk 12, o corte vem das preferências gerais _PERIODO_CORTE_MENSAL_, _PERIODO_CORTE_DATA_, _PERIODO_CORTE_SEMANAL_, _PERIODO_CORTE_N_DIAS_ e das tolerâncias (_dias/hh:mm_). As tolerâncias são trazidas como estão. O corte quinzenal é novo.

## Horas decimais

Onde o LegalDesk mostra horas decimais (por exemplo, no total da semana do Timesheet), elas são sempre calculadas a partir do **total em minutos**, com **duas casas decimais**, arredondando a metade para cima: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por isso, a soma de valores já arredondados pode diferir do total em centésimos.

## Exportações

**Dias que os arquivos exportados ficam disponíveis** (de 1 a 30; padrão 7): por quanto tempo depois de pronto o arquivo de uma exportação pode ser baixado em [Minhas exportações](/exports). Depois disso o arquivo é apagado e a exportação fica como Expirada; o registro de quem exportou o quê continua por 5 anos. Um prazo menor reduz o tempo em que cópias de dados pessoais ficam guardadas.
