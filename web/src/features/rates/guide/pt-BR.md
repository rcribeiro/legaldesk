# Tabelas de honorários

Uma **tabela de honorários** dá o **valor-hora de cada categoria** de profissional, numa moeda, a partir de um mês. Cada caso fatura as horas pela tabela informada nos seus **honorários**. As tabelas ficam em [Faturamento › Tabelas de honorários](/rates/tables).

## Quem vê e quem altera

Valores de hora são informação reservada do escritório. Só vê tabelas, os honorários dos casos e a tabela padrão dos clientes quem tem a permissão **Consultar tabelas e exceções de honorários**; só altera quem tem **Cadastrar e alterar tabelas e exceções de honorários**. Nos perfis que vêm com o sistema, consultam o Sócio revisor, o Faturista e o Administrador de faturamento, e alteram o Faturista e o Administrador de faturamento. Advogados, estagiários, paralegais e secretárias não veem valores de hora.

## Criar uma tabela

Informe a **sigla** (até 10 caracteres, única no escritório), o **nome**, a **moeda** (escolhida entre as moedas ativas do escritório pelo código ISO ou pelo nome, como BRL ou dólar; quem administra Cotações e índices ativa outras) e o mês a partir do qual os valores valem. **A moeda não muda depois**: todos os valores da tabela e as exceções sobre ela ficam nessa moeda. Para cobrar em outra moeda, crie outra tabela. Numa tabela trazida do SISJURI, a moeda vem pelas moedas migradas (o "R" vira BRL); uma moeda antiga sem código ISO não é trocada por outra: a carga guarda a moeda padrão do escritório só para não perder a tabela, com uma pendência de cadastro, e os casos que usam a tabela não são faturados. Na tabela, escolha a moeda certa (ou mantenha a mostrada) e clique em **Confirmar moeda**: é a única vez que a moeda de uma tabela muda. Informar o código ISO dessa moeda em Cotações e índices e rodar a carga de novo também resolve.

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

## Exceções de honorários

Uma **exceção de honorários** muda o valor-hora de uma **categoria** ou de um **profissional**, a partir de um mês e, se quiser, até um mês. Ela fica em [Faturamento › Exceções de honorários](/rates/rules), no quadro **Honorários** do caso ou no do cliente. Vale:

- **numa tabela de honorários**: o valor-hora próprio de um profissional naquela tabela (por exemplo, um sócio que cobra 650,00 numa tabela em que a categoria dele vale 600,00). Numa tabela a exceção é sempre de profissional: o valor da categoria é a própria tabela;
- **num cliente**: em todos os casos do cliente. Uma redução de 10% para o cliente inteiro é **uma** exceção, não uma por caso;
- **num caso**: naquele caso e nos casos vinculados que herdam as exceções dele.

**Ajustes:** **somar percentual** (−10% reduz 10%), **somar valor** (pode ser negativo), **valor-hora fixo** e, só para profissional, **usar o valor da categoria** (ignora o valor-hora próprio do profissional na tabela). Prefira percentual ou valor a somar: um valor fixo não acompanha o reajuste anual da tabela.

**Somar ou substituir.** Um percentual ou valor pode **somar às exceções anteriores** (aplica sobre o valor já ajustado) ou **substituir** (aplica sobre o valor da tabela ou do valor-hora único, ignorando as exceções anteriores do mesmo tipo). Por exemplo, com a tabela a 400,00, uma exceção do cliente de −10% e uma do caso de +50,00: somando, 410,00; substituindo, 450,00. No sistema anterior era o campo "Cumulativa?".

**Categoria na fatura.** Numa exceção de profissional você pode escolher a categoria impressa na pré-fatura e na fatura. Ela não muda o valor-hora.

**Sem sobreposição.** Duas exceções do mesmo lugar e da mesma categoria ou profissional não valem no mesmo mês; encerre a anterior antes de criar a nova. Uma exceção numa moeda diferente da tabela do caso não vale naquele caso.

**Encerrar e excluir.** Uma exceção que já começou é **encerrada** no último mês em que vale; ela continua no histórico. Só exceções que ainda não começaram podem ser excluídas.

Percorra a lista com **Anterior** e **Próxima**, no rodapé; a posição (por exemplo "11–20 de 70") mostra onde você está, e **Por página** define quantas linhas cada página tem. Não há salto para um número de página: para chegar a uma exceção, filtre ou ordene pela coluna que você conhece.

## Como o valor-hora é calculado

Para as horas de um profissional num caso e num mês, o valor-hora sai destes passos, nesta ordem:

1. o valor da **categoria** do profissional naquele mês na tabela do caso, ou o **valor-hora próprio** dele naquela tabela, se houver;
2. o **valor-hora único** do caso, se houver, substitui esse valor (um caso vinculado sem valor-hora próprio usa o do caso principal);
3. as exceções de **categoria**: primeiro a do cliente, depois a do caso principal (quando o caso herda) e por fim a do caso;
4. as exceções do **profissional**, na mesma ordem;
5. o **valor-hora máximo** do caso limita o resultado, que nunca fica negativo.

O **valor do lançamento** é o valor-hora vezes o **tempo revisado** (em minutos ÷ 60), arredondado como o escritório escolheu em Configurações › Valor das horas. Lançamentos não cobráveis valem zero. O valor-hora nunca é arredondado.

**Explicar valor.** No quadro Honorários do caso, **Explicar valor** mostra, para um profissional e um mês, cada passo acima com a tabela, a exceção ou o valor-hora do caso que o produziu, o valor antes e depois, e a categoria impressa na fatura. Quem pode ver valores de faturamento usa esse botão.

## Histórico

Toda alteração de uma tabela, de uma vigência, dos honorários de um caso ou da tabela padrão de um cliente fica registrada, com quem, quando e os valores antes e depois.
