# Cotações e índices

Em **Administração › Cotações e índices** ficam as **cotações** (quanto vale uma moeda em outra, num dia), os **índices de correção** (IPCA, IGP-M e os do escritório, mês a mês) e as **moedas** do escritório. Todos os usuários podem consultar; quem tem permissão para cadastrar cotações e índices (no padrão, **Faturista**, **Administrador de faturamento** e **Administrador financeiro**) informa e importa.

## Cotações

Uma cotação diz quanto vale **1 unidade da moeda de origem** na **moeda de destino** num dia: por exemplo, USD → BRL 5,1234 em 09/03/2027 quer dizer que 1 dólar valia R$ 5,1234.

O LegalDesk importa do Banco Central a **PTAX de fechamento** (cotação de venda) das moedas **ativas** que têm **código ISO**, contra o real, várias vezes ao dia. A PTAX só existe em dias úteis. O botão **Importar agora** busca as cotações e os índices que faltam na hora. Se o Banco Central não responder, a página diz quais fontes falharam; tente mais tarde ou informe a cotação.

Para informar uma cotação, clique em **Informar cotação**, escolha as moedas, a data e o valor (até 10 casas decimais). Se já houver uma cotação informada pelo escritório para o mesmo par e dia, ela é substituída. Só cotações informadas pelo escritório podem ser excluídas; as importadas e as trazidas do sistema anterior ficam como registro.

**Qual cotação vale para uma data.** A regra é a dos sistemas anteriores: vale a cotação do **dia anterior** à data. Se não houver cotação nesse dia (um fim de semana ou feriado), vale a mais recente dos **5 dias úteis** anteriores. Se houver uma cotação do par direto (USD → BRL), ela vale; se só houver o inverso (BRL → USD), usa-se 1 dividido por ele, sem arredondar. Quando o mesmo dia tem a PTAX e uma cotação informada pelo escritório, vale a do escritório. Sem nenhuma cotação nesses dias, o LegalDesk não inventa um valor: o que precisava dela não é calculado e aparece uma pendência. O SISJURI exigia a cotação do dia exato (quem cobrava numa segunda-feira precisava cadastrar a de domingo); o LegalDesk procura nos dias úteis anteriores porque a PTAX não sai em fins de semana e feriados. Os 5 dias úteis e a preferência pela cotação do escritório são o padrão: o administrador do escritório pode mudá-los em [Configurações](/settings), na seção Cotações (com 0 dias, vale só o dia exato, como no SISJURI).

## Índices de correção

Escolha o índice e o ano para ver os valores de cada mês. O IPCA, o INPC (IBGE), o IGP-M e o IGP-DI (FGV) são importados do Banco Central (SGS) nos últimos 24 meses; quando o Banco Central revisa um mês já importado, o valor é atualizado e a mudança fica no histórico. Um valor informado pelo escritório nunca é sobrescrito pela importação.

Para informar ou corrigir o valor de um mês, digite-o na linha do mês e clique em **Salvar**. Só os valores informados pelo escritório podem ser excluídos; os importados e os do sistema anterior ficam como registro. Para criar um índice do escritório (por exemplo, a tabela prática de um tribunal), clique em **Novo índice** e escolha o **tipo**:

- **Variação mensal (%)**: o valor é a variação do mês, como o IPCA.
- **Acumulado decrescente (Selic)**: o valor é um acumulado que diminui mês a mês, como a tabela da Selic da Receita Federal; a variação do mês é a diferença entre o mês anterior e o mês.
- **Acumulado crescente**: um acumulado que aumenta; a variação é a diferença entre o mês e o anterior.
- **Fator (tabela)**: um número-índice; a variação é o fator do mês dividido pelo do mês anterior, menos 1.

A correção monetária de valores fixos em contratos tem periodicidade mínima de um ano (Lei 10.192/2001, art. 2º, § 1º). Quando o contrato não fixa índice, o Código Civil manda usar o IPCA na atualização de dívidas em atraso (art. 389, parágrafo único, na redação da Lei 14.905/2024); isso vale para cobranças vencidas, não para o reajuste combinado do honorário fixo.

## Moedas

A lista mostra as moedas do escritório, com o **código** usado nos cadastros, o **código ISO**, o nome, o símbolo e as casas decimais. Só as moedas ativas com código ISO recebem a PTAX. Para incluir uma moeda, clique em **Nova moeda**.
