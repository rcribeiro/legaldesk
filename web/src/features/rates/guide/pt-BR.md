# Tabelas de honorários

Uma **tabela de honorários** dá o **valor-hora de cada categoria** de profissional, numa moeda, a partir de um mês. Cada caso fatura as horas pela tabela informada nos seus **honorários**. As tabelas ficam em [Faturamento › Tabelas de honorários](/rates/tables).

## Quem vê e quem altera

Valores de hora são informação reservada do escritório. Só vê tabelas, os honorários dos casos e a tabela padrão dos clientes quem tem a permissão **Consultar tabelas e exceções de honorários**; só altera quem tem **Cadastrar e alterar tabelas e exceções de honorários**. Nos perfis que vêm com o sistema, consultam o Sócio revisor, o Faturista e o Administrador de faturamento, e alteram o Faturista e o Administrador de faturamento. Advogados, estagiários, paralegais e secretárias não veem valores de hora.

## Criar uma tabela

Informe a **sigla** (até 10 caracteres, única no escritório), o **nome**, a **moeda** (o código de três letras, como BRL ou USD) e o mês a partir do qual os valores valem. **A moeda não muda depois**: todos os valores da tabela e as exceções sobre ela ficam nessa moeda. Para cobrar em outra moeda, crie outra tabela.

Uma tabela **inativa** não pode ser escolhida para novos casos nem como padrão de um cliente; os casos que já a usam continuam com ela.

## Vigências: os valores mês a mês

Os valores de uma tabela mudam por **vigência**: cada vigência vale a partir do seu mês até o mês anterior à próxima. Por exemplo, com uma vigência de 01/2026 (Advogado 400,00) e outra de 01/2027 (Advogado 450,00), as horas de novembro de 2026 valem 400,00 e as de março de 2027, 450,00.

- **Nova vigência** começa com os valores da vigência anterior; altere só o que muda.
- Uma categoria **em branco** não tem valor naquela vigência: as horas de profissionais dessa categoria ficam com **valor zero**.
- Os valores aceitam até 4 casas decimais e nunca são arredondados.
- **Excluir uma vigência** faz a anterior valer também naqueles meses. A tabela sempre tem ao menos uma vigência.
- Mudar uma vigência passada é permitido: **horas já faturadas nunca mudam de valor**.

A categoria de cada profissional num mês vem do cadastro do profissional (o período daquele mês), não da tabela.

## Honorários do caso

No quadro **Honorários** do caso ficam, mês a mês, a **tabela de honorários** do caso e, se houver, um **valor-hora do caso**:

- **Pela tabela**: o valor da categoria na tabela.
- **Valor-hora único**: todas as horas do caso valem este valor, em vez do da tabela.
- **Valor-hora máximo**: o valor da tabela, limitado a este. Por exemplo, com máximo 380,00, um advogado de 400,00 sai a 380,00 e um estagiário de 150,00 continua 150,00.

O valor-hora máximo limita o **valor da hora**; ele não é o limite de valor de uma regra de faturamento, que limita o total faturado.

Cada linha vale a partir do seu mês até a próxima, e duas linhas não podem começar no mesmo mês. Um caso com **caso principal** pode **herdar as exceções de honorários** dele; casos migrados não herdam, como no sistema anterior. Um caso sem tabela fica com as horas sem valor até que uma seja informada.

## Tabela padrão do cliente

No cadastro do cliente, a **tabela de honorários padrão** é **copiada** para os casos novos dele, a partir do mês de abertura. Mudá-la depois não altera os casos que já existem: altere os honorários de cada caso.

## Histórico

Toda alteração de uma tabela, de uma vigência, dos honorários de um caso ou da tabela padrão de um cliente fica registrada, com quem, quando e os valores antes e depois.
