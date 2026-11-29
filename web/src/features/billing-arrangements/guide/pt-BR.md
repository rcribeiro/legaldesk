# Regras de faturamento

Uma **regra de faturamento** é o acordo com o cliente sobre como parte do trabalho dele é cobrada: o tipo de honorário, a moeda, quem paga e em que percentual, quem recebe a fatura. Cada regra tem um **tipo de honorário**, que diz como ela é calculada.

## Tipos de honorário

Em [Administração › Tipos de honorário](/billing-arrangements/fee-types), o escritório dá nome aos tipos de honorário que usa, por exemplo "Hora", "Mensalidade fixa" ou "Partido mensal com excedente". Cada tipo tem:

- um **código** curto e único (por exemplo `HORA`), que não diferencia maiúsculas de minúsculas;
- um **nome** em português e, se quiser, em inglês e espanhol, para quem usa o LegalDesk nesses idiomas (sem eles, aparece o nome em português);
- um **método de cobrança**, escolhido na lista abaixo.

Todo escritório começa com um tipo para cada método (códigos `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` e `NCOBRAR`). Renomeie, inative ou crie outros à vontade. Não há exclusão: um tipo **inativo** não pode mais ser escolhido em novas regras, mas as regras que já o usam continuam com ele.

O **método de cobrança** não muda depois de salvo, porque as regras com aquele tipo são cobradas por ele. Para usar outro método, crie outro tipo.

## Métodos de cobrança

Os métodos são definidos pela plataforma; o escritório não cria métodos novos, só dá nome a eles.

| Método                   | Como cobra                                                                                                                    |
| ------------------------ | ----------------------------------------------------------------------------------------------------------------------------- |
| Hora                     | As horas lançadas, pelos valores da tabela de honorários do caso.                                                             |
| Hora – limite geral      | As horas, até um limite total para a regra. O que passar do limite aparece na fatura como "Valor acima do limite contratual". |
| Hora – limite por fatura | As horas, até um limite em cada fatura.                                                                                       |
| Fixo – parcelado         | Um valor fixo, em parcelas, sem depender das horas.                                                                           |
| Fixo e hora – misto      | Um valor fixo a cada período e, na frequência própria do excedente, as horas que passarem do valor incluído no período.       |
| Valor mínimo             | Em cada período, o maior entre o valor das horas e um valor mínimo.                                                           |
| Não cobrar               | Nada é cobrado.                                                                                                               |

Por exemplo, no **Valor mínimo** de R$ 10.000,00 por mês: se as horas de janeiro valem R$ 8.000,00, a fatura é de R$ 10.000,00 (horas mais um "complemento ao valor mínimo" de R$ 2.000,00); se as de fevereiro valem R$ 13.500,00, a fatura é de R$ 13.500,00.

No **misto**, com R$ 10.000,00 por mês e excedente trimestral, se as horas do trimestre valem R$ 12.000,00 + R$ 7.000,00 + R$ 14.000,00 = R$ 33.000,00, o excedente cobrado no fim do trimestre é R$ 33.000,00 − R$ 30.000,00 = R$ 3.000,00: um mês abaixo do fixo compensa um mês acima.

## Quem cadastra

Quem tem a permissão **Cadastrar tipos de honorário** no perfil ativo: o Administrador e o Administrador de faturamento, de início. Todos os usuários veem a lista, para escolher o tipo nas regras.

## Ordenar e filtrar

Clique no título de uma coluna para ordenar (Shift+clique soma colunas). Em **Filtro avançado**, combine condições, por exemplo _Método de cobrança é Valor mínimo_ ou _Ativo é igual a Não_. A ordenação e os filtros ficam no endereço da página.
