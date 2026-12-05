# Séries de faturas

Em **Administração › Séries de faturas**, o administrador de faturamento define de onde vem o número de cada fatura e de cada minuta. Cada **escritório faturador** tem a sua numeração, contínua e **sem lacunas**: as faturas recebem números seguidos, na ordem em que são emitidas, e nenhum número é usado duas vezes. Uma fatura cancelada guarda o seu número para sempre.

## Por que o número não pode voltar

O número da fatura é o controle do próprio escritório: o cliente, os sistemas de e-billing, o financeiro e a auditoria o usam para achar cada documento, e uma lacuna parece um documento que sumiu. Por isso o **próximo número só aumenta**. Se você precisar pular números, aumente o próximo número ou reserve uma faixa; nunca é possível diminuí-lo abaixo do último número já emitido.

O escritório de advocacia emite **fatura**, nunca duplicata: o Código de Ética e Disciplina da OAB não permite sacar duplicata por honorários, e a fatura não pode ser levada a protesto (Resolução 02/2015, art. 52; Lei 5.474/1968, art. 20). O número da fatura também não é o da **nota fiscal de serviço (NFS-e)**, que tem numeração própria, controlada pela prefeitura.

## Criar uma série

1. Clique em **Nova série**.
2. Escolha o **escritório faturador** e se a série numera **faturas** ou **minutas**.
3. Para faturas, escolha o **tipo de série**:
   - **Padrão:** numera todas as faturas do escritório. Todo escritório que fatura precisa dela.
   - **Moeda estrangeira**, **só despesas** e **com honorários** são opcionais: quando o escritório tem uma delas, as faturas daquele tipo usam essa série, e as outras continuam na padrão. **Com honorários** numera toda fatura que cobra honorários, também as que cobram despesas junto, como no SISJURI; **só despesas**, as que cobram apenas despesas. A moeda estrangeira vem antes: uma fatura em dólar vai para a série de moeda estrangeira, se o escritório a tem. Por exemplo, com uma série de moeda estrangeira, uma fatura em dólar recebe o número dessa série; uma fatura em reais, a da padrão.
4. Informe o **primeiro número**. Opcionalmente, o **último número permitido** (acima dele a série não emite, e a emissão é recusada até alguém aumentar o limite) e um **prefixo** de até 10 caracteres, como _SP-_, que sai na fatura e no arquivo LEDES antes do número.
5. Clique em **Salvar**: a tela confirma e mostra a série na lista.

Um escritório nunca repete um número de fatura, em nenhuma das suas séries. Por isso as séries de faturas de um escritório não podem ter números em comum: antes de criar uma série opcional, informe na padrão um **último número permitido** abaixo do primeiro número da nova. Uma série nova, ou um último número alterado, que teria números de outra série do escritório é recusado, e a tela diz com qual faixa.

As minutas têm uma série só por escritório, separada das faturas.

### A partir de uma pré-fatura

Quando uma pré-fatura não pode ser emitida porque o escritório não tem série ativa, o aviso dela traz **Criar a série deste escritório**. O link abre esta página mostrando só as séries daquele escritório, com uma etiqueta **Escritório: …**, e diz se ainda falta a série. Se falta, o formulário de nova série já vem com o escritório e o documento preenchidos: informe o primeiro número (continuando a numeração do sistema anterior, se for o caso) e salve. O × da etiqueta volta a mostrar todos os escritórios.

## Continuar a numeração do sistema anterior

Na migração, cada série começa logo depois do último número usado pelo sistema anterior naquele escritório, com as mesmas faixas reservadas e as mesmas numerações separadas (moeda estrangeira, despesas, honorários). Essas séries aparecem com o ícone de **trazida do sistema anterior**. Até a virada, cada nova carga só faz o próximo número avançar, nunca voltar, e mantém o último número permitido que você mudou.

Se uma faixa trazida do sistema anterior tiver números em comum com uma série criada aqui, as duas aparecem com a marca **Faixa sobreposta**. Antes de emitir faturas, informe, na série que começa antes, um **último número permitido** abaixo do primeiro número da outra.

## Faixas reservadas

Uma **faixa reservada** é um intervalo de números que a série pula, por exemplo números que o escritório usa em faturas feitas à mão. Se o próximo número cair numa faixa, a fatura recebe o primeiro número depois dela. Em **Ações › Faixas reservadas**, informe o número inicial e final e, se quiser, o motivo. Duas faixas da mesma série não podem se sobrepor. Uma faixa que a série ainda não alcançou pode ser removida; depois que a série passou por ela, ela fica, para que o histórico explique os números pulados.

## Editar, desativar e histórico

Em **Ações › Editar**, mude o próximo número (só para cima), o último número permitido e o prefixo. **Desativar** pede confirmação. Desativar uma série de **Moeda estrangeira**, **Só despesas** ou **Com honorários** faz essas faturas usarem a série **Padrão** do escritório até você reativá-la. Só sem uma série **Padrão** (ou de minutas) ativa o escritório deixa de emitir esses documentos, até você reativá-la ou criar outra. **Histórico** mostra cada alteração: quem, quando e o que mudou.
