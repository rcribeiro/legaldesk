# Modelo de operação

Em **Administração › Modelo de operação**, os administradores do escritório escolhem **como o escritório fatura**. Um modelo ajusta, num passo só, as permissões dos **perfis que vêm prontos** (Sócio revisor, Advogado, Faturista e os demais) e algumas configurações de faturamento. Antes de aplicar, você vê cada alteração e escolhe quais aplicar; dá para trocar de modelo quando quiser.

## O que é um modelo de operação

Um modelo de operação é um ponto de partida para os perfis do escritório: quem gera as pré-faturas, quem as revisa, quem emite as minutas. Ele não cria regras escondidas: depois de aplicado, o LegalDesk funciona só pelas permissões de cada perfil e pelas configurações, exatamente como se você tivesse marcado as mesmas caixas em **Administração › Perfis**. Por isso dá para ajustar qualquer perfil à mão depois.

O cabeçalho da tela diz qual modelo está aplicado, em que versão, quando e por quem, e quantos **ajustes do escritório** foram feitos desde então. Enquanto nenhum modelo foi aplicado, os perfis seguem o padrão do LegalDesk, que é igual a **Faturamento centralizado**.

## Faturamento centralizado ou escritório enxuto?

|                                                                            | Faturamento centralizado                                                                                            | Escritório enxuto                                        |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------- |
| **Gera as pré-faturas**                                                    | Faturista e Administrador de faturamento                                                                            | Também o Sócio revisor e o Advogado                      |
| **Revisa as pré-faturas**                                                  | Cada sócio, gerente jurídico ou coordenador revisa os casos pelos quais responde; o faturamento revisa qualquer uma | O Sócio revisor e o Advogado revisam qualquer pré-fatura |
| **Encaminha e emite as minutas e as faturas**                              | Faturista e Administrador de faturamento                                                                            | Também o Sócio revisor e o Advogado                      |
| **Cadastra clientes e casos**                                              | Faturista e Administrador de faturamento                                                                            | Também o Sócio revisor e o Advogado                      |
| **Cancela pré-faturas, altera regras de faturamento e tabelas de valores** | Faturista e Administrador de faturamento                                                                            | Também o Sócio revisor (o Advogado não)                  |

**Faturamento centralizado** é para o escritório com uma equipe de faturamento: ela gera e emite, e cada sócio só revisa os seus casos. **Escritório enxuto** é para o escritório sem essa equipe, em que advogados e sócios fazem tudo; os atos que não têm volta ou valem para o escritório todo ficam só com o sócio, que também altera os tipos de honorário e revisa as horas de qualquer caso. Os dois modelos deixam as configurações de faturamento iguais.

Em cada cartão, **Quem faz o quê** mostra os perfis de cada passo e **Ver detalhes** abre a lista completa de permissões de cada perfil, com os mesmos nomes da tela de Perfis.

## Responder às perguntas

Não sabe qual modelo escolher? Clique em **Responder 5 perguntas** (aqui ou no aviso do Início). São cinco perguntas, uma por vez:

1. Quem gera as pré-faturas?
2. Quem revisa a pré-fatura de cada caso?
3. Toda pré-fatura precisa ser revisada antes da fatura?
4. Quem emite minutas e faturas?
5. Os advogados e sócios também vão registrar recebimentos e fazer a cobrança?

A primeira resposta escolhe o modelo; as outras ajustam o que cada perfil pode fazer. No fim, o LegalDesk mostra a sugestão (o modelo e cada ajuste, com o perfil e a permissão) e **Ver prévia** abre a mesma prévia de sempre: nada muda até você aplicar, e você pode desmarcar qualquer item.

Algumas respostas só passam a valer quando a função correspondente estiver disponível; a pergunta avisa quando é o caso. As mesmas respostas dão sempre a mesma sugestão.

Os ajustes vindos das respostas ficam marcados como **ajuste do escritório**: se depois você aplicar o modelo sem responder às perguntas, eles começam desmarcados e só são desfeitos se você marcar. Para mudar uma resposta, responda às perguntas de novo. O histórico mostra as respostas de cada aplicação.

## Escolher ou trocar o modelo

1. Clique em **Escolher este modelo** (ou **Aplicar de novo**, no modelo já aplicado).
2. A prévia mostra, para cada perfil que vem pronto, o que ele ganha (**+**) e o que perde (**−**), e depois as configurações, com o valor atual e o novo. O contador diz quantas alterações serão aplicadas.
3. Desmarque o que não quiser aplicar. Algumas alterações andam juntas: quem pode alterar algo precisa poder ver, então marcar uma permissão de alteração marca também a de visualização, e desmarcar uma visualização desmarca o que depende dela.
4. Clique em **Aplicar**. A tela confirma quantas permissões e configurações mudaram e quantos ajustes do escritório foram mantidos.

Se a prévia disser **Nada a mudar**, o escritório já segue o modelo. Se outra pessoa alterou um perfil ou as configurações enquanto a prévia estava aberta, nada é aplicado: a tela avisa e mostra a prévia atualizada para você conferir e aplicar de novo.

Cada aplicação fica no **Histórico**, com quem aplicou, quando, o que foi aplicado e o que foi mantido. No histórico de **Administração › Perfis**, as alterações feitas pelo modelo aparecem com "pelo modelo …".

## O que acontece com os ajustes do escritório

Um **ajuste do escritório** é algo que o escritório decidiu e o modelo não: uma permissão marcada ou desmarcada à mão num perfil que vem pronto, ou uma configuração que veio do sistema anterior na migração ("valor do sistema anterior"). Na prévia, um ajuste aparece marcado como **ajuste do escritório**, com a data e quem o fez, e **começa desmarcado**: o modelo nunca desfaz o que o escritório mudou, a não ser que você marque.

O modelo também nunca mexe:

- nos **perfis criados pelo escritório**;
- no perfil **Administrador**;
- nos perfis de cada usuário (quem tem qual perfil).

Se o escritório excluiu um perfil que vem pronto, a prévia avisa e o modelo não o recria; o resto é aplicado. Se, depois de aplicar, nenhum perfil além do Administrador puder fazer algum passo (gerar, revisar, encaminhar ou emitir), a prévia avisa antes.

Um perfil que vem pronto e que o escritório deixou gerenciar perfis é **privilegiado**: só quem atua com o perfil Administrador pode alterá-lo por um modelo. Para os demais, as alterações dele aparecem bloqueadas, com o motivo.

## Pré-fatura sem revisor separado no escritório enxuto

No escritório enxuto, quem fatura também revisa. Para revisar as pré-faturas dos próprios casos, o advogado precisa poder ser o sócio responsável pelo caso: em **Profissionais**, marque o profissional dele como **Sócio** ou **Revisor**. Mesmo revisando, ele altera a cobrança das próprias horas só nos casos de que é revisor, e nunca muda em nome de quem elas são cobradas.

## Quando o modelo ganha uma versão nova

O LegalDesk pode publicar uma versão nova de um modelo, por exemplo quando uma função nova chega. A tela mostra **Há uma versão nova deste modelo** com **Ver o que muda**, que abre a prévia da versão nova. **Nada muda até você aplicar.**

## Quem pode aplicar um modelo

É preciso ter as duas permissões **Gerenciar perfis e os perfis dos usuários** e **Configurar campos e telas**, porque um modelo altera perfis e configurações. Quem tem só uma delas vê o item no menu bloqueado, com o motivo.

Na primeira vez, o administrador vê em **Início** a pergunta "Como o escritório fatura?". **Escolher modelo** abre esta tela; **Decidir depois** esconde o aviso só para você.
