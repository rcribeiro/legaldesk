# Grupos de trabalho

Um **grupo de trabalho** reúne profissionais do escritório para dizer quem lança, altera, exclui e vê as horas de quem. Cada profissional do grupo é **Responsável** ou **Integrante**: os responsáveis agem pelos integrantes (e, se o grupo permitir, uns pelos outros); os integrantes não agem por ninguém. Um profissional pode estar em vários grupos. Por exemplo, a secretária é responsável e o sócio é integrante: ela lança as horas dele.

Os grupos ficam em [Administração › Grupos de trabalho](/work-groups). Todos os usuários consultam os grupos; incluir e alterar exige um perfil com a permissão **Cadastrar grupos de trabalho** (por padrão, só o **Administrador**).

## Criar um grupo

1. Clique em **Novo grupo**.
2. Informe o **nome**. Não pode haver dois grupos com o mesmo nome (maiúsculas e minúsculas não contam).
3. Marque os **módulos** para que o grupo serve: Timesheet (horas), Despesas, Agenda, Controle de prazos, Agendamento de férias, RH e Equipe jurídica (indicadores). Marque ao menos um.
4. Em **Direitos sobre a equipe**, marque o que os responsáveis podem fazer nos lançamentos dos integrantes: **Incluir**, **Alterar** e **Excluir**. Os responsáveis sempre **veem** os lançamentos dos integrantes.
5. Em **Direitos dos responsáveis**, marque **Visualizar responsáveis** para que os responsáveis vejam os lançamentos uns dos outros e, se quiser, o que um pode fazer nos lançamentos do outro. Sem Visualizar responsáveis, um responsável não age por outro.
6. Em **Integrantes**, busque o profissional por nome ou sigla e escolha a **função** (Responsável ou Integrante). Só profissionais ativos podem ser adicionados.
7. Clique em **Salvar**: a tela confirma e volta para a lista.

## Os direitos valem só nos módulos do grupo

Os direitos de um responsável sobre os integrantes valem **somente nos módulos marcados no grupo**. Um grupo feito só para a agenda não deixa o responsável lançar, alterar nem excluir as horas dos integrantes; para isso, o grupo precisa ter o módulo Timesheet. No LegalDesk 12, os direitos sobre os integrantes valiam em qualquer grupo, mesmo nos que não eram de timesheet; aqui não, para que ninguém ganhe acesso às horas de outra pessoa sem que o escritório tenha decidido isso.

## O que os grupos mudam no Timesheet

Num grupo ativo usado para **Timesheet (horas)**, cada responsável vê as horas dos integrantes, dos dias em que ambos estavam no grupo, e as lança, altera ou exclui conforme os direitos do grupo; no Timesheet, ele escolhe entre si e a sua equipe e usa o filtro **Minha equipe**. Os responsáveis também **desbloqueiam** os dias fechados dos integrantes quando podem alterar as horas deles (não os de outros responsáveis, nem os de quem é responsável por eles). **Ver as horas de todos os profissionais** continua valendo para qualquer profissional, com ou sem grupo; **Lançar e corrigir horas de outros profissionais** lança para qualquer um, mas mostra só as horas que a própria pessoa lançou: para uma secretária ver todas as horas do sócio que assessora, coloque-a como responsável num grupo em que ele é integrante. Veja o guia do [Timesheet](/time-entries).

**O grupo diz de quem; o perfil diz o quê.** Liderar um grupo deixa o responsável **ver** as horas da equipe. Para **aprovar**, **recusar**, **lançar ou corrigir** e **desbloquear** essas horas, o perfil ativo dele também precisa da permissão correspondente (veja **Quem aprova as horas da equipe** no guia de [Perfis](/profiles)); nos perfis que já vêm prontos, Sócio revisor, Gerente jurídico e Coordenador as têm, e Advogado não. A tela do grupo avisa quando um responsável não tem perfil que permita aprovar, e o Relatório de migração lista esses responsáveis.

Por enquanto, os grupos valem no Timesheet; marcar os outros módulos registra para que o grupo serve.

## Alterar, inativar e remover

Abra o grupo na lista e altere o que precisar; uma única ação **Salvar** grava tudo. Para tirar alguém do grupo, use o botão de remover na linha do profissional: ao salvar, a tela pede confirmação. Um profissional que foi inativado depois de entrar no grupo continua na lista, em cinza. A coluna **Desde** mostra o dia em que cada um entrou no grupo. Tirar alguém do grupo encerra a participação naquele dia (o próprio dia já não conta), e mudar a função de alguém encerra a participação antiga e começa uma nova no mesmo dia; quem sai e volta começa de novo. Nada disso se perde: fica no histórico.

Grupos não são excluídos: desmarque **Ativo** para **inativar**. Um grupo inativo não dá direito nenhum aos responsáveis, na hora; a tela pede confirmação antes. Para voltar a usá-lo, marque Ativo de novo.

## Responsável e integrante ao mesmo tempo

Um profissional pode ser **responsável e integrante do mesmo grupo**: adicione-o duas vezes, uma em cada função. Ele lidera os integrantes do grupo, como qualquer responsável, e, como integrante, é liderado pelos **outros** responsáveis, que veem, lançam e revisam as horas dele com os direitos sobre a equipe, mesmo sem **Visualizar responsáveis**. É o caso, por exemplo, de um advogado sênior que coordena os juniores e cujas horas o sócio do mesmo grupo revisa. Como no LegalDesk 12, isso não vale nos grupos de **Equipe jurídica (indicadores)**: neles cada profissional entra uma vez só e não pode estar em outra equipe jurídica.

**Revisão entre responsáveis:** um responsável revisa as horas de outro responsável do grupo quando o grupo marca **Visualizar responsáveis** e dá **Alterar** em **Direitos dos responsáveis**. Ninguém revisa as próprias horas. Quando as funções e os direitos do grupo deixam dois profissionais revisarem as horas um do outro (por exemplo, dois que são responsáveis e integrantes), a tela do grupo avisa, e o **Relatório de migração** aponta os grupos trazidos do LegalDesk 12 nessa situação: o LegalDesk 12 permitia, e isso foi mantido.

## Datas de entrada e saída

Cada participação tem um **primeiro dia** (coluna **Desde**) e, quando termina, um dia de **saída**. Essas datas decidem **quem vê, lança e revisa as horas de quais dias**: um responsável só age nas horas de um integrante dos dias em que **os dois** estavam no grupo. As horas de um dia antes de o responsável entrar, ou depois de ele (ou o integrante) sair, não são dele.

- **Ao adicionar** alguém, o primeiro dia é hoje. Você pode escolher um dia **no passado**: por exemplo, para que um novo responsável revise os meses que ainda estão abertos, coloque como primeiro dia o início desses meses. Não pode ser depois de hoje. Lembre que o responsável ganha esses dias: vê e altera as horas, revisa e desfaz revisões de outros responsáveis e encerra desbloqueios antigos; por isso, para um primeiro dia de mais de três meses atrás, a tela pede confirmação.
- **Para corrigir** quando alguém entrou, mude o **Desde** de uma participação atual e salve.
- **Para encerrar** uma participação num dia já passado, preencha **Saída em** e salve: a partir desse dia o grupo deixa de valer para o profissional (o próprio dia já não conta). A saída não pode ser depois de hoje; para quem sai hoje, basta remover o profissional.
- **Ao mudar a função**, a nova função começa hoje (ou no dia que você escolher em **Desde**) e a anterior termina nesse mesmo dia.
- Um profissional tem **uma participação por vez em cada função** do grupo: as datas não podem se sobrepor a outra participação dele na mesma função, atual ou encerrada. Uma participação como responsável e outra como integrante podem existir ao mesmo tempo (veja acima).

As participações encerradas aparecem em **Participações encerradas**, com o período de cada uma, e toda mudança de data fica no histórico, por exemplo `members: +BF (Leader) from 2026-10-01` ou `members: BF (Member) from 2026-11-02 → 2026-10-01`.

## Histórico

Cada grupo guarda o seu **Histórico**: quem alterou, quando e o quê, uma alteração por linha e no idioma da tela, por exemplo "Integrantes: +BF (Integrante), −CF" (entrou BF como integrante, saiu CF) ou "Grupo inativado". Os profissionais aparecem pela sigla. O histórico não pode ser alterado; linhas gravadas antes desta forma, e as da migração, aparecem como foram registradas.

## Na tela do profissional

A página de cada profissional mostra a seção **Grupos de trabalho**: os grupos de que ele faz parte, a função em cada um e os módulos. Clique no nome para abrir o grupo.

## Buscar, filtrar e exportar

Busque pelo nome e use as abas **Ativos**, **Inativos** e **Todos**. Em **Mais filtros**, filtre por módulo; no **Filtro avançado**, combine condições como "Despesas é sim" ou "Integrantes maior que 10". Clique no título de uma coluna para ordenar. **Exportar** baixa a lista como está na tela, em CSV.

## Migração do LegalDesk 12

Os grupos de trabalho e seus integrantes vêm do LegalDesk 12 como estão: o "R" vira Responsável e o "I", Integrante. Os indicadores "Oportunidades" e "Assuntos jurídicos" do LegalDesk 12 não eram usados em nenhuma tela e não são trazidos como módulos. Grupos cujos responsáveis tinham direitos sobre os integrantes sem o grupo ser de timesheet ou despesas aparecem no **Relatório de migração**: no LegalDesk esses direitos só valem nos módulos do grupo, então confira se o grupo precisa do módulo Timesheet. Um integrante cujo profissional não veio na migração, ou com função desconhecida, vira uma **pendência de cadastro** do grupo; ela se resolve quando você confere os integrantes e salva o grupo. Até a virada, o LegalDesk 12 continua valendo: **cada nova carga substitui o que foi alterado aqui** nos grupos trazidos de lá (nome, módulos, direitos, integrantes e Ativo), e um grupo excluído lá é inativado aqui. Faça as mudanças no LegalDesk 12 até a virada, ou repita-as aqui depois dela. Como no LegalDesk 12, quem veio de lá como integrante vale para todas as horas trazidas, de qualquer data. O **Relatório de migração** também aponta os grupos só de despesas cujos responsáveis tinham direitos sobre os integrantes (no LegalDesk 12 isso valia também para as horas; aqui não, a não ser que o grupo tenha o módulo Timesheet) e os grupos em que um profissional aparecia mais de uma vez (ele fica uma vez só, como Responsável se uma das linhas era).
