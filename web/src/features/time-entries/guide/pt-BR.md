# Lançamento de horas (Timesheet)

Um **lançamento de horas** registra o tempo que um profissional trabalhou em um caso, num dia: o **caso**, o **tipo de atividade**, a **data**, o **tempo** e a **descrição** do que foi feito (o texto que o cliente verá na fatura). Os lançamentos formam o **Timesheet**, em **Tempo › Timesheet**, e mais tarde serão faturados.

## A tela do Timesheet

O Timesheet mostra os seus lançamentos, uma semana por vez. Nesta tela você:

- [lança horas](#lancar-horas-rapidamente) com **Lançar horas** e mede o tempo com os [cronômetros](#cronometros);
- vê a semana em [lista](#a-semana) ou em [grade](#grade-semanal), ou o [mês](#calendario-mensal);
- [edita, duplica, copia e exclui](#editar-duplicar-e-excluir) lançamentos pelo menu **Ações** de cada linha, ou copia a semana anterior;
- [ordena, filtra e exporta](#ordenar-filtrar-e-exportar) a lista;
- acompanha o [corte de timesheet](#corte-de-timesheet), no aviso acima da lista, e a [revisão](#revisao-de-horas) de cada lançamento, na coluna **Revisão**.

## Lançar horas rapidamente

1. Em **Timesheet**, clique em **Lançar horas** (ou use **Novo › Lançamento de horas**, ou **Lançar horas** no menu **Ações** de um caso ou na tela do caso, que já traz o caso escolhido).
2. Escolha o **caso** entre os recentes e favoritos, ou digite o código, o CNPJ do cliente ou palavras do título ou do cliente (veja [Encontrar o caso](#encontrar-o-caso)).
3. Escolha o **tipo de atividade**.
4. Confira a **data** (hoje, por padrão) e informe o **tempo** (veja [Como informar o tempo](#como-informar-o-tempo)).
5. Escreva a **descrição**. Se quiser, clique em **Adicionar observação interna** para uma anotação que o cliente não vê.
6. **Cobrável** aparece só para consulta: o lançamento novo é cobrável, e quem decide se ele será cobrado do cliente são os revisores do caso (o sócio responsável, o revisor do caso e os outros revisores), na revisão das horas do caso, não no formulário. O mesmo vale para o profissional em nome de quem as horas são cobradas: é quem trabalhou, salvo se um revisor do caso mudar.
7. Clique em **Salvar lançamento**.

A tela confirma na hora (por exemplo, "Lançamento salvo: 1:30 em 100/0001 · Consultoria") e limpa o formulário, mantendo o profissional e a data, para você lançar o próximo em seguida.

## Cronômetros

O **cronômetro** na barra do topo mede o tempo de uma tarefa enquanto você trabalha. Abra-o para iniciar um novo cronômetro (com um título, se quiser), pausar ou retomar um, salvá-lo como lançamento ou excluí-lo. Você pode ter até 20 cronômetros; só um roda por vez, então iniciar um pausa o que estava rodando.

Os cronômetros ficam guardados no LegalDesk, não no navegador: um cronômetro continua contando se você fechar a aba ou o notebook, e você vê os mesmos cronômetros em outro computador ou no celular.

- **Atalhos:** **Alt+Shift+T** inicia ou pausa o seu último cronômetro (ou inicia um novo), e **Alt+Shift+S** o salva como lançamento.
- **Salvar como lançamento** abre o formulário preenchido com o caso, a atividade, a descrição e o tempo do cronômetro. Minuto iniciado conta, e o tempo é arredondado para cima na unidade de tempo do escritório, como em qualquer lançamento. O lançamento passa por todas as regras de um lançamento novo; salvo, o cronômetro some. Se não puder ser salvo, o cronômetro continua.
- **Um cronômetro que passou da meia-noite** lança o tempo no dia em que começou; o formulário avisa, e você pode mudar a data.
- **Tempo fora:** se um cronômetro está rodando e você volta depois de alguns minutos sem usar o LegalDesk neste navegador (10, de início), ele pergunta o que fazer com esse tempo: manter, descartar ou mover para um novo cronômetro pausado.
- Um cronômetro rodando há mais de 10 horas mostra um aviso, caso tenha ficado ligado por engano; o LegalDesk nunca para um cronômetro sozinho.

## Encontrar o caso

Ao clicar no campo **Caso**, antes de digitar, aparecem até três grupos com até 10 casos cada:

- **Recentes**: os casos em que o profissional lançou horas nos últimos 60 dias, do mais recente para o mais antigo.
- **Favoritos**: os casos que ele marcou com a estrela (☆). Clique na estrela de qualquer caso da lista para marcar ou desmarcar; cada profissional tem até 100 favoritos. A estrela só aparece quando as horas são de um profissional cadastrado.
- **Meus casos**: os casos em que ele é sócio responsável, revisor, solicitante ou originador.

Os grupos são **do profissional cujas horas você está lançando**: uma secretária que lança para um sócio vê os recentes e favoritos do sócio, não os dela.

No mesmo campo você pode digitar:

| Você digita                                 | Encontra                                                                                |
| ------------------------------------------- | --------------------------------------------------------------------------------------- |
| `1023/7`, `1023-7` ou `1023.7`              | o caso 7 do cliente 1023, em primeiro lugar                                             |
| `1023/`                                     | os casos do cliente 1023 (o cliente fica como filtro no campo)                          |
| um CNPJ (com ou sem pontuação) ou só a raiz | os casos dos clientes com esse CNPJ; a raiz traz todas as filiais                       |
| um CPF (com ou sem pontuação)               | os casos dos clientes com esse CPF                                                      |
| palavras, como `avila trab`                 | casos em que cada palavra começa uma palavra do título, do número ou do nome do cliente |

Acentos e maiúsculas não importam, e palavras como "de", "da" e "e" são ignoradas. A busca encontra o **começo** das palavras: `trab` encontra "Trabalhista", mas `balhista` não. Os recentes e favoritos aparecem primeiro, depois os casos em andamento e os que têm as palavras no título.

Se aparecer **Muitos resultados**, digite mais uma palavra ou escolha um dos clientes em **Clientes encontrados** (**Ver casos de …**). Para tirar o filtro de cliente, clique no **×** ao lado dele ou apague com Backspace.

Casos com **lançamentos bloqueados** ou **encerrados** antes da data do lançamento aparecem na lista, mas não podem ser escolhidos, e a lista diz o motivo. Casos inativos não aparecem. A busca pelo número do processo chegará com o módulo de Processos.

Use as setas para percorrer a lista, **Enter** para escolher e **Esc** para fechar.

## Como informar o tempo

| Você digita       | Significa                                                   |
| ----------------- | ----------------------------------------------------------- |
| `1:30` ou `01:30` | 1 hora e 30 minutos                                         |
| `1,5` ou `1.5`    | 1 hora e meia                                               |
| `1h30`, `1h`      | horas, com ou sem minutos                                   |
| `90m` ou `90min`  | 90 minutos                                                  |
| `2`               | 2 horas (um número sozinho são horas, como no LegalDesk 12) |

O tempo é **arredondado para cima** em múltiplos da **unidade de tempo** do escritório, **10 minutos** por padrão: `1:01` vira `1:10` (com 6 minutos, vira `1:06`). O administrador define a unidade em **Administração › Configurações**. O formulário mostra o valor arredondado ao lado do campo antes de salvar (por exemplo, "= 1:10").

## Sugestões de descrição

Enquanto você digita a descrição de um lançamento novo, o LegalDesk sugere as descrições que **você** escreveu no mesmo caso nos últimos 180 dias e que começam com o que foi digitado (sem diferenciar maiúsculas e acentos), da mais recente para a mais antiga; a sugestão aparece abaixo do campo. **Tab** aceita, **Alt+↓** mostra a próxima e **Esc** as esconde. Só as suas descrições são sugeridas, nunca as de colegas.

Ao escolher um **tipo de atividade** com **descrição padrão** (definida pelos administradores em Tipos de atividade), ela preenche uma descrição vazia, ou substitui a descrição padrão do tipo anterior, se você não a alterou.

## Regras

- **Sem datas futuras:** só se lançam horas de hoje ou de dias anteriores. A exceção são os casos do **cliente de tempo complementar** (o cliente interno do escritório, definido em **Administração › Configurações**), que aceitam datas futuras, por exemplo para férias programadas; o formulário avisa quando o caso escolhido é dele.
- **Até 24 horas por dia** para cada profissional, somando todos os lançamentos do dia. Cada lançamento tem mais de zero e no máximo 24 horas.
- **Limite de horas por dia da categoria:** se a categoria do profissional tem um limite (por exemplo, 6 horas para estagiários), a soma do dia não pode passar dele. Vale a categoria do profissional **no mês do lançamento**, não a de hoje. Perfis com a exceção **Pode exceder o limite diário da categoria** (Administrador e Faturista, de início) não estão sujeitos a ele; ao limite de 24 horas, ninguém escapa. Editar um lançamento sem aumentar o tempo do dia é sempre aceito.
- **Casos com lançamentos bloqueados** não recebem horas: aparecem na busca, mas não podem ser escolhidos, e o motivo é mostrado. Peça a quem cuida do caso para desbloquear.
- **Casos encerrados** aceitam horas somente até a data de encerramento; o formulário avisa e limita a data. Perfis com a exceção **Pode lançar em caso encerrado** (Administrador e Faturista, de início) não estão sujeitos a isso. Um caso encerrado sem data de encerramento continua aceitando horas, como no LegalDesk 12. Por isso, **Duplicar para hoje** fica indisponível em lançamentos de um caso encerrado antes de hoje.
- A **descrição** é obrigatória (até 4.000 caracteres); a observação interna tem até 2.000.
- O **tipo de atividade** precisa estar ativo.
- **Caso sem regra de faturamento:** se nenhuma regra de faturamento cobre os honorários do caso no mês do lançamento, ele é salvo mesmo assim, mas a tela avisa que não será faturado até que uma regra o cubra, e o faturamento recebe uma pendência (veja o guia de Regras de faturamento).

## Corte de timesheet

O escritório pode fechar os dias passados para lançamentos (em **Administração › Configurações**, **Corte de timesheet**). Quando um dia está fechado, **ninguém lança, altera, move ou exclui** horas dele: um lançamento de um dia fechado não pode ser editado nem excluído, e um lançamento aberto não pode ser movido para um dia fechado. No **Timesheet**, um aviso mostra até que dia os lançamentos estão fechados e quando fecha o próximo período, por exemplo: _O período de 01/11 a 30/11 fecha em 02/12 às 12:00._ O formulário não aceita datas fechadas, e **Editar** e **Excluir** ficam indisponíveis nesses lançamentos, com o motivo **período fechado**.

Os tipos de corte, que podem estar ligados juntos (um dia fica fechado quando qualquer um deles o fechou):

| Corte              | Quando o período fecha                                                                                                                                                                           |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Mensal**         | Cada mês, depois do último dia mais a tolerância. Com 2 dias úteis às 12:00, novembro fecha em 02/12 às 12:00.                                                                                   |
| **Quinzenal**      | Os dias 1 a 15 e 16 ao fim do mês, cada quinzena com a tolerância.                                                                                                                               |
| **No dia**         | Períodos que terminam num dia do mês, por exemplo 25: de 26/10 a 25/11. Em meses mais curtos, no último dia.                                                                                     |
| **Semanal**        | Semanas que começam no dia escolhido; com segunda-feira, de segunda a domingo. A semana fecha no dia escolhido (com tolerância 0), por exemplo na segunda às 12:00, ou tantos dias úteis depois. |
| **Por dias úteis** | Um dia fecha quando fica esse número de dias úteis no passado: com 3, numa quarta-feira já não se lança a sexta-feira anterior.                                                                  |

A **tolerância** é contada em **dias úteis** (de segunda a sexta, menos os feriados do escritório) depois do último dia do período, até o horário informado; sem horário, até o fim do dia. Com tolerância 0, o período fecha no fim do seu último dia (o aviso mostra, por exemplo, _30/11, fim do dia_). Por isso, um feriado na tolerância adia o fechamento: se 1º de janeiro é feriado numa sexta-feira, a segunda quinzena de dezembro com 1 dia útil de tolerância fecha só na segunda-feira, 04/01.

**Cada unidade tem seus dias úteis.** Os dias de um profissional são contados no calendário da **unidade do escritório** em que ele estava naquele mês (a unidade do seu período no cadastro de profissionais): os feriados de todo o escritório, os nacionais, os do estado e do município da unidade e os da própria unidade. Assim, o mesmo período pode fechar num dia em São Paulo e em outro no Rio de Janeiro, e um feriado estadual de São Paulo só adia o corte de quem é de lá. Quem não tem unidade no mês usa os feriados de todo o escritório e os nacionais. O aviso do Timesheet diz qual calendário vale para você ou, enquanto você lança para outro profissional, para ele. A tolerância de lançamentos recusados, os desbloqueios e as janelas de reclassificação seguem a mesma regra.

Perfis com a exceção **Pode lançar em período fechado** (Administrador e Faturista, por padrão) não são afetados; o aviso diz isso a eles. A revisão das horas pelos revisores do caso (tempo revisado, cobrável, descrição, profissional revisado) também não depende do corte: ela não muda o que o profissional lançou. Para lançar ou reclassificar num período fechado sem essa exceção, peça um **desbloqueio** ou uma **janela de reclassificação** (abaixo).

## Desbloqueios e reclassificações

Em **Tempo › Desbloqueios e reclassificações**, quem tem as permissões **Desbloquear períodos fechados do timesheet** ou **Abrir janelas de reclassificação de horas** (Sócio revisor, Faturista e Administrador, por padrão) abre exceções ao corte, sempre com **prazo** e **motivo**:

- **Desbloqueio de período:** reabre os dias escolhidos (por exemplo, novembro inteiro) de **um profissional** até a data e hora informadas, no máximo 30 dias à frente (no horário do escritório). Só dias já fechados podem ser escolhidos, até 92 dias por desbloqueio, e ninguém desbloqueia os próprios dias sem a permissão **Desbloquear os próprios períodos fechados** (por padrão, só o Administrador). Enquanto valer, ele lança, altera e exclui horas nesses dias como se estivessem abertos; o Timesheet deixa de marcá-los como fechados, e o aviso do corte diz quais dias estão desbloqueados e até quando.
- **Janela de reclassificação:** permite **mover** lançamentos de dias fechados para outro **caso** ou **tipo de atividade**, ou corrigir a **descrição**, a **observação** e o **faturável**, até o prazo. A **data**, o **tempo** e o profissional **nunca** mudam, e nada pode ser excluído por ela. Pode valer para todos ou só para os usuários informados (nomes de acesso separados por vírgula; cada um precisa já ter entrado no LegalDesk), e ser limitada a um cliente, um caso, um profissional e um intervalo de datas dos lançamentos.

Os **responsáveis** de um grupo de trabalho usado para Timesheet também desbloqueiam os dias dos **integrantes** do grupo, mesmo sem a permissão, quando o grupo lhes dá o direito de **alterar** as horas deles e o perfil deles tem **Desbloquear períodos fechados dos integrantes da equipe** (Sócio revisor, Gerente jurídico e Coordenador, por padrão); nunca os de outros responsáveis, nem os de quem é responsável por eles em outro grupo; o link **Desbloquear dias da equipe**, no fim do Timesheet, leva até aqui.

Cada lista mostra as exceções em abas: **Em vigor** e **Encerrados**. **Encerrar** termina uma exceção antes do prazo, com confirmação na própria linha; ela continua na lista, com quem a encerrou e quando. Cada lançamento salvo por meio de um desbloqueio, de uma janela ou da exceção **Pode lançar em período fechado** fica registrado com quem salvou, quando, qual exceção e o motivo.

## Revisão de horas

Os lançamentos passam por uma **revisão**: cada um fica **Pendente**, **Aprovado** ou **Recusado**, e o Timesheet mostra essa situação na coluna **Revisão**. Todo lançamento novo começa pendente.

**Quem revisa:** os **responsáveis** de um grupo de trabalho ativo usado para Timesheet revisam as horas dos **integrantes** do grupo, nos dias em que os dois estavam no grupo (quem entrou hoje como responsável não revisa dias anteriores). Um responsável revisa outro responsável só quando o grupo marca **Visualizar responsáveis** e dá **Alterar** nos direitos dos responsáveis, ou quando esse outro também é **integrante** do grupo (veja o guia de [Grupos de trabalho](/work-groups)); integrantes não revisam ninguém. Perfis com a permissão **Aprovar e recusar as horas de qualquer profissional, inclusive as próprias (e ver as horas de todos)** (o Sócio revisor e o Administrador, por padrão) revisam e veem as horas de todos. Para revisar como responsável, seu perfil também precisa das permissões **Aprovar horas da equipe** e **Recusar horas da equipe** (Sócio revisor, Gerente jurídico e Coordenador, por padrão): liderar o grupo diz de quem são as horas, o perfil diz o que você pode fazer. Sem elas você vê as horas da equipe, mas os botões aparecem desabilitados com o motivo. Sem essa permissão, **ninguém aprova as próprias horas**.

Em [Tempo › Revisão de horas](/time-entries/review) você vê os lançamentos que pode revisar num **período** (de no máximo um ano; a tela abre do primeiro dia do mês passado até hoje), filtra por profissional e por caso, e alterna entre **Pendentes**, **Recusados** e **Aprovados**, cada aba com a sua quantidade. Marque os lançamentos (ou todos os da página) e use **Aprovar** ou **Recusar**; no menu **Ações** de cada linha há também **Desfazer** e o **Histórico** da revisão. Se algum lançamento não puder ser revisado (por exemplo, porque o profissional o alterou nesse meio-tempo), a tela diz quantos e por quê, e os demais são revisados.

- **Aprovar** bloqueia o registro do lançamento: o profissional não o altera nem o exclui. Para corrigir, o revisor usa **Desfazer**, e o lançamento volta a pendente. Aprovar não trava o faturamento: os revisores do caso ainda podem ajustar o tempo revisado, se é cobrável e a descrição que o cliente lê.
- **Recusar** pede pelo menos um **motivo** da lista do escritório e, se quiser, uma observação. O profissional é avisado no sino e por e-mail (ele pode desligar o e-mail em **Preferências › Notificações**).
- A revisão **não depende do corte de timesheet**: aprovar, recusar e desfazer valem também em períodos fechados, porque não mudam o que foi lançado.
- Lançamentos **faturados**, em **write-off**, **revisados pelo faturamento** ou em **pré-fatura** não mudam de revisão.

**Lançamento recusado:** no Timesheet ele mostra os motivos, a observação e o prazo **Corrigir até**. Dentro desse prazo você (ou quem lança por você) pode corrigir ou excluir o lançamento **mesmo que o dia já esteja fechado pelo corte**; o prazo abre só o dia do próprio lançamento, sem permitir movê-lo para outro dia fechado. Esse prazo é do profissional (e de quem lança por ele), não de quem recusou: o revisor não usa o prazo para alterar ou excluir o lançamento num dia fechado. Ao salvar, o lançamento **volta para revisão** (pendente, marcado como **Reenviado**), com a **Justificativa** que você escrever, se quiser. Passado o prazo, valem as regras do corte, como para qualquer lançamento.

**Respostas do profissional:** o profissional que discorda de uma recusa responde salvando o lançamento com uma **Justificativa**; isso o reenvia, e ele volta a ficar pendente para você aprovar ou recusar de novo. O botão **Com resposta** (também em **Mais filtros**) mostra só os pendentes reenviados com uma resposta, e diz quantos há no período. A resposta aparece na linha do lançamento, com o motivo da recusa anterior. Recusas que no sistema anterior tinham uma justificativa aguardando a sua decisão chegaram assim: pendentes, com a justificativa como resposta.

O prazo é de **2 dias úteis** depois do dia da recusa, por padrão (o escritório muda em **Administração › Configurações**, **Prazo para corrigir recusados**; com 0, vale até o fim do dia da recusa). Conta em dias úteis do escritório: uma recusa numa quinta-feira, com 2 dias úteis, pode ser corrigida até o fim da segunda-feira seguinte.

## Quem lança para quem

Cada usuário lança horas para o **seu próprio profissional** e vê os seus lançamentos (e os da sua equipe, se você é responsável num grupo de trabalho; veja abaixo). Para isso, o administrador precisa informar o usuário de acesso no cadastro do profissional; sem isso, a tela explica que você ainda não pode lançar horas.

O que mais você pode fazer depende do seu **perfil ativo** (no canto superior direito; veja o guia de Perfis):

- **Lançar e corrigir horas de outros profissionais** (Secretariado, Faturista, Administrador): você busca o profissional por nome ou sigla no formulário e filtra o Timesheet por profissional (por padrão, o próprio). Ao lançar para alguém, o formulário considera os dias fechados e os desbloqueios **desse profissional**. Além das suas horas e das da sua equipe, você vê **as horas que você mesmo lançou** para outros; as demais horas de um sócio, por exemplo, só aparecem para quem tem **Ver as horas de todos os profissionais** ou é responsável por ele num grupo de trabalho. Nas horas trazidas do LegalDesk 12, conta quem as incluiu lá, pelo nome de usuário.
- **Ver as horas de todos os profissionais** (Sócio revisor, Faturista, Administrador): você filtra o Timesheet por profissional.

### Grupos de trabalho: a sua equipe

Sem essas permissões, os [grupos de trabalho](/work-groups) dizem por quem mais você lança e vê horas. Se você é **responsável** num grupo ativo usado para **Timesheet (horas)**:

- nos dias em que você e o integrante estavam no grupo, você **vê** as horas dele (e as dos outros responsáveis, se o grupo tiver **Visualizar responsáveis**);
- você **lança**, **altera** ou **exclui** as horas deles conforme os direitos marcados no grupo: por exemplo, um grupo com Incluir e Alterar deixa você lançar e corrigir as horas do integrante, mas não excluí-las;
- no formulário, o campo **Profissional** busca entre você e a sua equipe; no Timesheet, **Minha equipe** mostra as suas horas e as da equipe juntas, e o filtro por profissional busca entre eles.

Os direitos valem só em grupos usados para Timesheet: um grupo só de agenda não dá acesso às horas. Integrantes não lançam por ninguém. Para lançar você precisa, além do grupo, das permissões **Lançar as próprias horas** e **Lançar e alterar as horas da equipe** no seu perfil (Sócio revisor, Gerente jurídico, Coordenador e Secretariado, por padrão). Um grupo inativado deixa de valer na hora, e um responsável inativo deixa de agir pela equipe. Quem entra hoje como responsável não ganha acesso às horas de dias anteriores; quando um integrante sai do grupo, o responsável continua com as horas dele até a véspera da saída (o dia da saída já não conta).

O Início segue a mesma regra: os seus indicadores de horas contam as horas que o Timesheet mostra a você.

## A semana

O Timesheet mostra uma semana por vez, de segunda a domingo. Use **Semana anterior**, **Esta semana** e **Próxima semana**. Cada dia mostra o total de horas lançadas (hoje fica destacado); clique em um dia para ver só os lançamentos dele, e clique de novo para voltar à semana. Acima da lista aparecem o **total da semana**, também em horas decimais (por exemplo, 1:30 = 1,50 h, sempre com duas casas, arredondadas a partir do total em minutos), e, para quem pode vê-lo, o **tempo cobrável**.

## Grade semanal

**Grade** (ao lado de **Lista**, quando você vê a semana de um profissional) mostra a semana como uma tabela: uma linha por caso (seus **casos favoritos** primeiro, com estrela, depois os casos com horas na semana, depois os que você adicionar em **Adicionar caso**) e uma coluna por dia, com o total do dia e a meta de horas do dia no topo. Cada célula é o tempo lançado naquele caso e dia.

- Digite o tempo numa célula vazia (1:30, 1,5, 90m) e tecle **Enter**: abaixo da grade, escolha o **tipo de atividade** e escreva a **descrição**, e salve. O tempo é arredondado para cima na unidade de tempo do escritório, como em qualquer lançamento.
- Numa célula com um lançamento, digitar outro tempo altera o tempo desse lançamento. Numa célula com vários lançamentos, **Enter** os lista, com um link para editá-los na lista.
- Quando o caso tem e-billing, o lançamento novo pede também os **códigos de e-billing**. O tipo de atividade começa com o último que você usou.
- As **setas** movem entre as células, **Ctrl+D** copia os lançamentos da célula para o dia seguinte, **Esc** desfaz o que foi digitado.
- Não é possível digitar numa célula de dia futuro ou fechado, de caso com lançamentos bloqueados, de lançamento bloqueado, ou de dia com vários lançamentos no caso (edite-os na lista); o motivo aparece abaixo da grade quando a célula está selecionada. Enquanto a semana carrega, ou quando ela tem mais lançamentos do que a grade mostra, nada pode ser digitado.

## Calendário mensal

**Mês** (ao lado de **Lista** e **Grade**) mostra o mês de um profissional como um calendário. Cada dia mostra o tempo lançado e uma barra com quanto da **meta de horas** do dia ele cobre (as horas por dia do cadastro do profissional, menos as horas de folga de um feriado de meio expediente): vermelha abaixo de 26%, amarela abaixo de 76%, verde até 100%, azul acima. Fins de semana e feriados não têm meta; um feriado mostra o nome. Um ícone indica a revisão do dia: aprovado, pendente ou com lançamento recusado. Clique num dia para abrir o Timesheet nele; as setas vão ao mês anterior ou ao próximo.

## Tempo trabalhado e tempo revisado

Cada lançamento tem dois tempos:

- o **tempo trabalhado**, que o profissional lançou. Só ele (ou quem lança por ele) o altera; os limites do dia (24 horas e o limite diário da categoria) e as metas de horas contam este tempo;
- o **tempo revisado**, que é o que será cobrado do cliente. Ele **acompanha o tempo trabalhado**: quando o profissional corrige o tempo, o tempo revisado muda junto.

Quando um revisor define o tempo revisado (por exemplo, no LegalDesk 12, antes da migração), ele **fica como foi definido**, mesmo que o tempo trabalhado ou a data mudem depois (se o lançamento for **movido para outro caso**, ele volta a acompanhar o tempo trabalhado, porque a decisão era sobre a cobrança do caso anterior), e pode ser **maior** que o tempo trabalhado (o escritório pode cobrar um mínimo, por exemplo): a lista mostra _acima do trabalhado_. O tempo revisado vai de zero a 24 horas e não é arredondado de novo se a unidade de tempo do escritório mudar.

O **tempo cobrável** acima da lista é a soma do tempo revisado dos lançamentos cobráveis; o indicador **Horas não faturadas** do Início também soma o tempo revisado. **Como as horas são faturadas** depende do perfil. Quem tem a permissão **Ver como as horas são faturadas** (Sócio revisor, Faturista e Administrador de faturamento, por padrão) vê o tempo revisado, o profissional revisado, a situação de faturamento (faturado, em write-off, em pré-fatura), o total cobrável, e filtra, ordena e exporta por eles. Com **Ver o tempo revisado das próprias horas**, o profissional vê só o tempo revisado dos próprios lançamentos; o escritório decide em que perfis marcá-la. Os demais veem o tempo trabalhado e se o lançamento é **cobrável**; um lançamento que não pode mais ser alterado aparece como bloqueado, sem dizer por qual etapa do faturamento. Filtrar ou ordenar por esses dados sem a permissão não é aceito, e a exportação não traz essas colunas. Ninguém altera o tempo revisado no formulário do lançamento.

**Todo o período:** o widget **Horas não faturadas** do Início abre o Timesheet com todas as datas, e não uma semana. O título diz **Todo o período**, o **Total** é o da lista inteira com os filtros, e os dias da semana não aparecem. **Esta semana** volta à visão por semana.

## Editar, duplicar e excluir

No menu **Ações** de cada lançamento:

- **Editar** abre o lançamento no formulário.
- **Duplicar para hoje** cria uma cópia com a data de hoje: útil para trabalhos que se repetem. A cópia é um lançamento novo: seu tempo é arredondado na unidade de tempo atual do escritório. Editar um lançamento sem redigitar o tempo nunca muda o tempo salvo.
- **Copiar para outros dias…** copia o lançamento para **uma data** ou o **repete** em vários dias: escolha o primeiro e o último dia (até 62 dias de cada vez) e, se quiser, só alguns dias da semana (toda segunda-feira, por exemplo). Só os **dias úteis** do calendário do seu escritório recebem cópia: fins de semana e feriados do escritório ficam de fora (dias de meio expediente contam), a não ser que você marque **Incluir fins de semana e feriados**, para um plantão por exemplo. O dia do lançamento original não é copiado de novo.
- **Excluir** pede confirmação na própria linha.

- **Copiar para outros casos…** copia o lançamento, no mesmo dia, para vários casos de uma vez (até 50), como uma reunião que serviu a vários casos. Cada linha pode ter seu tempo e sua descrição; **Dividir o tempo igualmente** reparte o tempo do lançamento entre as cópias, cada parte arredondada para cima na unidade de tempo (o total pode aumentar um pouco); o lançamento original continua com o seu tempo. Cada cópia leva os **códigos de e-billing** do seu caso: para um caso de outro cliente, o formulário os pede quando esse caso exige; para um caso do mesmo cliente, os códigos do lançamento são mantidos. As linhas copiadas saem da lista; as outras ficam com o motivo, para corrigir e copiar de novo.

**Copiar semana anterior** (acima da lista, na visão da semana) copia cada lançamento da semana anterior para o mesmo dia da semana que você está vendo, para você ou para o profissional que você está vendo, se puder lançar as horas dele.

Cada cópia é um lançamento novo e passa por todas as regras de um lançamento novo (dias futuros, corte, casos encerrados ou bloqueados, 24 horas e o limite diário). Cada dia é salvo por si: os que passam são criados, e o quadro de resultado lista os que não foram, com o motivo, para você escolher outra data e **Tentar de novo**. Por exemplo, um dia que é feriado na semana de destino volta com "não é dia útil". Dias futuros não são copiados: o quadro diz quantos ficaram de fora, e a janela de cópia só aceita datas até hoje. As cópias mostram o selo **Copiado** e podem ser encontradas pelo filtro **Copiado**; a exportação tem a coluna **Copiado**.

Lançamentos **faturados**, em **write-off**, **revisados** ou em **pré-fatura** aparecem com o selo **Bloqueado** e não podem ser editados nem excluídos (o menu mostra o motivo). Isso vale também para os lançamentos trazidos do sistema anterior nessas situações. Lançamentos migrados sem descrição precisam de uma antes de serem salvos de novo.

## Códigos de e-billing

Quando o caso é de um cliente que **utiliza e-billing**, o **Lançar horas** mostra a seção **E-billing**, com **Fase**, **Tarefa** e **Atividade**: digite parte do código ou do nome e escolha na lista. Escolher a tarefa preenche a fase. Os códigos que o cliente exige são obrigatórios, e precisam estar ativos no conjunto de códigos do cliente. Eles são copiados para o lançamento e não mudam depois, mesmo que o conjunto mude. A coluna **E-billing** do Timesheet mostra a tarefa e a atividade. Os conjuntos de códigos são cadastrados pelo administrador de faturamento.

## Tipos de atividade (administradores)

Em [Administração › Tipos de atividade](/time-entries/activity-types), cadastre os tipos que classificam cada lançamento (por exemplo, Consultoria, Audiência, Reunião). Edite o nome na própria lista. Um tipo **inativo** não pode mais ser escolhido, mas os lançamentos que já o usam o mantêm. Não há exclusão. Sem nenhum tipo ativo, ninguém consegue lançar horas. Um tipo pode ter uma **descrição padrão**, que preenche a descrição vazia de um lançamento novo quando o tipo é escolhido. Marque **Zera o tempo revisado** num tipo que nunca se cobra (cortesia, tempo interno): quando um revisor dá esse tipo a um lançamento na pré-fatura, o tempo revisado vira 0 e o lançamento fica sem valor, como no LegalDesk 12. O tempo trabalhado não muda, e o tempo revisado desse lançamento só volta a ser alterado depois de trocar o tipo.

Marque **Não ajustar ao editar total** num tipo cujo tempo o cliente acompanha e espera ver como foi (por exemplo, reuniões com o cliente; no LegalDesk 12, "Participação do cliente"). Quando um revisor edita o total de um caso, de um profissional ou da pré-fatura, os lançamentos desse tipo mantêm o tempo e a diferença é distribuída pelos outros lançamentos. A lista mostra o selo _Não ajusta no total_ e o filtro avançado encontra esses tipos.

## Férias

Em [Tempo › Férias](/time-entries/vacations), agende as férias uma vez, do primeiro ao último dia (até 62 dias). Cada **dia útil** do calendário do seu escritório no período vira um lançamento no **caso de férias** do escritório, com as horas por dia do seu cadastro (um feriado de meio expediente dá só as horas restantes), ou com o tempo por dia que você informar. Fins de semana e feriados não recebem nada; um dia que já tem horas no cliente interno do escritório fica como está. Os lançamentos **não são cobráveis**: tempo de férias nunca é cobrado de um cliente, e alterar ou cancelar as férias não muda isso. No resto, são como quaisquer outros: contam para a sua meta de horas (então não há lembrete de horas faltando nesses dias), passam pela revisão e podem ser em datas futuras.

**Alterar datas** exclui os lançamentos dos dias que saem das férias e cria os dos dias que entram; **Cancelar férias** exclui todos. Um lançamento que não pode mais mudar (aprovado, em período fechado, faturado) fica, e a página o lista. O administrador define o caso de férias e o tipo de atividade em Configurações. Salvar de novo cria os dias que ainda não têm lançamento (por exemplo, um dia recusado antes); um dia cujo lançamento você excluiu de propósito não volta. Duas férias do mesmo profissional não podem ter dias em comum.

**Férias de outro profissional:** quem lança horas por outros escolhe qualquer profissional no campo **Profissional**; o líder de um grupo de trabalho com a finalidade férias (ou lançamento de horas) que tenha a permissão de editar as horas da equipe escolhe os membros do grupo. Vazio, a página mostra as suas férias.

**Sem cadastro de profissional:** as férias são de um profissional. Quem não tem cadastro e não lança horas por outros vê na página que precisa de um: peça a um administrador que crie o seu em Tempo › Profissionais. Quem lança horas por outros escolhe o profissional no campo **Profissional**; até escolher, **Agendar férias** fica desativado.

## Motivos de recusa (administradores)

Em [Administração › Motivos de recusa](/time-entries/rejection-reasons), quem pode alterar a configuração do escritório cadastra os motivos que os revisores escolhem ao recusar horas (por exemplo, _Descrição insuficiente_ ou _Caso errado_). Edite o nome na própria lista. Um motivo **inativo** não aparece mais para os revisores, mas continua nas recusas já feitas. Não há exclusão. Sem nenhum motivo ativo, não é possível recusar horas.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- Percorra a lista com **Anterior** e **Próxima**, no rodapé; a posição (por exemplo "51–100 de 230") mostra onde você está, e **Por página** define quantos lançamentos cada página tem. Não há salto para um número de página: para chegar a um lançamento, restrinja as datas, filtre ou ordene pela coluna que você conhece.
- **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, os lançamentos cobráveis da semana com mais de duas horas: _Cobrável é igual a Sim_ e _Tempo trabalhado (minutos) é maior que 120_. Os totais da semana acompanham os filtros. A lista de tipos de atividade também ordena e filtra assim.

Quem vê como as horas são faturadas também filtra, ordena e exporta pelo **tempo produtivo** (quando o escritório o exibe) e por **Acumulado até**: a data em que um lançamento deixado para uma pré-fatura seguinte volta a ser faturado.

No filtro **Caso**, digite o código, o CNPJ do cliente ou palavras do título ou do cliente, como no campo Caso do formulário, e marque os casos que quer ver.

## Revisão por caso

Em **Tempo › Revisão por caso**, o sócio responsável, o revisor do caso e os outros revisores de um caso decidem **o que será cobrado** das horas lançadas nele. A tela lista os casos em que você tem um desses papéis e que têm lançamentos no período, com o tempo trabalhado, o tempo revisado e quantos lançamentos faltam revisar.

**Dois tempos.** Todo lançamento tem o **tempo trabalhado**, que só o profissional (ou quem lança por ele) altera, e o **tempo revisado**, o que será cobrado do cliente. O tempo revisado acompanha o trabalhado até um revisor mudá-lo: ele pode cortá-lo ou aumentá-lo (por exemplo, para cobrar um mínimo), arredondado para cima pela fração de tempo do escritório. **Voltar a seguir o tempo trabalhado** desfaz o ajuste. O tempo trabalhado nunca muda por causa da revisão.

**Duas revisões.** A **aprovação** (Revisão de horas) diz se o lançamento está certo: caso, atividade, data, tempo e descrição. A **revisão por caso** diz o que cobrar: tempo revisado, se é cobrável e a descrição que o cliente lê. Uma não espera a outra: um lançamento aprovado ainda pode ter o tempo revisado ajustado e ser marcado como revisado, e o revisor do caso também pode aprovar ou recusar.

**O que trava o quê.** Um lançamento **revisado** fica com o tempo revisado, o cobrável e a descrição travados; use **Desfazer revisão** para mudá-los. Se o profissional alterar o lançamento (qualquer coisa além da observação interna), ele volta para **A revisar**, porque o revisor viu outros fatos. Lançamentos faturados, baixados ou em pré-fatura não mudam. A revisão por caso não depende do corte de timesheet: ela não muda o que o profissional lançou.

**Suas próprias horas.** Você revisa as próprias horas só nos casos que revisa (como sócio responsável, revisor do caso ou outro revisor), mesmo sem ser sócio. Ninguém muda em nome de quem as próprias horas são cobradas.

**Marcar todos como revisados** revisa de uma vez, depois de confirmar a quantidade, todos os lançamentos a revisar do caso no período (até 2.000; escolha um período menor se houver mais). Se o escritório exigir, cortar o tempo revisado abaixo do trabalhado pede uma **justificativa**, que fica no histórico do lançamento.

Na lista de casos, escolha o período (a tela abre no último mês) e, se quiser, um **cliente**. Quando você revisa muitos casos e o período passa de 31 dias, a tela pede um cliente ou um período menor antes de listar.

As abas **A revisar**, **Revisados** e **Todos** mostram os casos com lançamentos nessa situação no período; o número de cada aba conta lançamentos, não casos (quando você revisa muitos casos, as abas aparecem sem número até você escolher um cliente). Marque **Só os meus casos como sócio responsável** para deixar de fora os casos em que você é revisor do caso ou outro revisor. Ao abrir os lançamentos de um caso, as mesmas abas separam os lançamentos a revisar dos revisados.

Nos lançamentos de um caso você também **aprova**, **recusa** (com os motivos) e **desfaz a aprovação**, como na Revisão de horas, e, em **Ações**, **altera o profissional revisado** (em nome de quem as horas serão cobradas), se o seu perfil permite. A linha passa a mostrar, abaixo das iniciais de quem lançou, o símbolo ⇄ e as iniciais do profissional revisado. Ninguém aprova as próprias horas sem a permissão de aprovar as horas de todos.

Também nos lançamentos do caso, se o seu perfil permite: **Transferir para outro caso** leva os selecionados para outro caso (que aceite lançamentos; o tempo revisado volta a acompanhar o tempo trabalhado e os revisados voltam para a revisar); **Editar data** muda o dia de um lançamento; e **Lançar horas neste caso** registra horas de qualquer profissional ativo neste caso. Lançamentos aprovados não mudam de caso nem de data (desfaça a aprovação antes), e as duas mudanças seguem o corte de timesheet: num período fechado, a transferência passa com um desbloqueio ou uma janela de reclassificação que cubra o lançamento, e a mudança de data só com um desbloqueio (a janela não move lançamentos de dia).

**Tempo produtivo.** Se o escritório liga **Exibir o tempo produtivo** (Administração › Configurações), a lista mostra também o **tempo produtivo**, o que conta nos relatórios de produtividade. Ele acompanha o tempo trabalhado até um revisor mudá-lo: clique nele, digite o tempo (arredondado para cima pela fração de tempo do escritório) e salve, ou use **Voltar a seguir o tempo trabalhado**. Ele vai de zero até o tempo trabalhado, nunca acima, como no LegalDesk 12; e não muda o valor cobrado, que vem do tempo revisado. Se o profissional diminuir depois o tempo trabalhado para menos do que o tempo produtivo definido, o tempo produtivo volta a acompanhar o trabalhado. Como o tempo revisado, ele fica travado num lançamento revisado.

As ações dependem das permissões do seu perfil (**Revisar horas por caso**, **Editar tempo revisado**, **Editar tempo produtivo**, **Editar descrição na revisão**, **Definir se as horas são cobráveis**); as que ele não permite aparecem desabilitadas com o motivo.

## Lançamentos vinculados

Quando outro profissional participou do mesmo trabalho (uma audiência, uma reunião), vincule o lançamento a ele: no menu **Ações** do lançamento, **Vincular a colegas…**, escolha os colegas e confirme. Só profissionais ativos que já usam o sistema recebem vínculos; você não vincula a si mesmo, e cada lançamento vai a até 20 colegas.

Cada colega recebe um aviso no sino e responde em [Tempo › Lançamentos vinculados](/time-entries/shared):

- **Aceitar** cria o lançamento dele, com o mesmo caso, tipo de atividade, dia, tempo e descrição, e passa por todas as regras de um lançamento novo. Nada conta como hora dele antes de aceitar. Dá para aceitar até 50 de uma vez.
- **Alterar e aceitar** deixa mudar o tempo ou a descrição antes; assim o lançamento dele não acompanha mais o seu.
- **Recusar** guarda a resposta, com um motivo se ele quiser; você vê a situação de cada vínculo no próprio lançamento.

As abas separam os vínculos que você recebeu: **Pendentes** (esperando a sua resposta), **Aceitos**, **Recusados** e **Desfeitos**: o colega desfez o vínculo ou excluiu o lançamento dele antes da sua resposta, ou você excluiu o lançamento que tinha aceitado. Cada aba mostra quantos há.

Enquanto o lançamento do colega estiver pendente de revisão e ele não o tiver alterado, mudanças no tempo ou na descrição do seu chegam ao dele (cada uma se você deixou marcada ao vincular). Depois que ele alterar o lançamento, ou que ele for aprovado ou recusado na revisão, cada um segue por si. Excluir o seu lançamento desfaz os vínculos ainda pendentes; os já aceitos ficam. Os lançamentos aceitos são cobráveis, como um lançamento novo.

Os vínculos chegam a profissionais: a página e o item do menu aparecem só para quem tem cadastro de profissional. Sem ele, a página diz que é preciso pedir o cadastro a um administrador.

## Termos de substituição

Na descrição de um lançamento novo, digite uma abreviação do escritório (como "pi") e tecle **Tab** ou **F9**: ela vira o texto completo. Digite a sigla de um profissional e tecle **F8**: ela vira o nome do profissional. Abaixo do campo, o LegalDesk diz o que o Tab vai escrever; maiúsculas e acentos não importam. Uma abreviação sem termo é avisada e nada muda.

## Termos de substituição (administradores)

Em [Administração › Termos de substituição](/time-entries/narrative-shortcuts), cadastre a abreviação (uma palavra) e o texto completo. Só um termo **ativo** pode usar uma abreviação; um termo **inativo** não se expande mais. Nada é excluído.
