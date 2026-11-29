# Perfis

Um **perfil** reúne **permissões**: o que um usuário pode fazer no LegalDesk. Cada usuário pode ter **vários perfis** e escolhe com qual atua no **canto superior direito** da tela; só valem as permissões do **perfil ativo**. Quem não tem nenhum perfil atua com o **perfil padrão**.

## Trocar de perfil

1. Clique no nome do seu perfil, no canto superior direito.
2. Escolha outro perfil da lista. O LegalDesk confirma ("Agora você atua como Faturista") e volta ao Início com as novas permissões.

A troca fica gravada no histórico e vale também nas suas outras abas e dispositivos.

## Perfis que já vêm prontos

| Perfil                | O que pode fazer                                                                                                                          |
| --------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| **Administrador**     | Tudo, inclusive perfis, usuários e configuração, e não está sujeito às regras de lançamento de horas. Não pode ser alterado nem excluído. |
| **Sócio revisor**     | Cadastra clientes e casos, lança as próprias horas, vê as horas de todos e altera o profissional revisado.                                |
| **Advogado** (padrão) | Cadastra clientes e casos e lança as próprias horas.                                                                                      |
| **Paralegal**         | Cadastra clientes e casos e lança as próprias horas.                                                                                      |
| **Estagiário**        | Lança as próprias horas e consulta clientes e casos.                                                                                      |
| **Secretariado**      | Cadastra clientes e casos e lança horas para outros profissionais (por exemplo, para um sócio).                                           |
| **Faturista**         | Vê e corrige as horas de todos, altera o profissional revisado e tem as exceções às regras de lançamento.                                 |
| **Somente consulta**  | Consulta, sem alterar nada.                                                                                                               |

Advogado, Paralegal, Estagiário, Secretariado e Sócio revisor estão **sujeitos às regras** de lançamento de horas. Você pode renomear, alterar ou excluir qualquer perfil, menos o Administrador.

## Criar ou alterar um perfil

Em **Administração › Perfis**:

1. Clique em **Novo perfil**, ou em **Ações › Editar perfil** de um perfil existente. **Duplicar** começa um perfil novo com as permissões de outro.
2. Informe o **nome** (único) e, se quiser, uma **descrição**.
3. Marque **Perfil padrão** se ele deve valer para quem ainda não tem perfil. Só um perfil é o padrão.
4. Marque as **permissões**, agrupadas em Administração, Cadastros, Horas e **Exceções às regras de lançamento de horas**.
5. Clique em **Salvar**.

Um perfil que algum usuário tem não pode ser excluído: retire-o dos usuários primeiro (o menu diz quantos o têm).

## Exceções às regras de lançamento de horas

Quem tem estas permissões não está sujeito à regra correspondente. Dê-as a quem corrige lançamentos, como o faturista:

- **Pode lançar em caso encerrado**: lança horas depois da data de encerramento do caso.
- **Pode lançar em período fechado**: lança horas em período de corte já fechado (vale quando o período de corte estiver configurado).
- **Pode exceder o limite diário da categoria** (vale quando o limite diário estiver configurado).

**Alterar o profissional revisado** é uma permissão à parte: ninguém altera o profissional revisado das próprias horas, mesmo com ela.

## Dar perfis aos usuários

Na aba **Usuários** aparecem os usuários que já entraram no LegalDesk ou que receberam um perfil.

1. Busque pelo usuário, nome ou e-mail, ou filtre por perfil.
2. Em **Ações › Alterar perfis**, marque os perfis do usuário e clique em **Salvar**.
3. Para alguém que ainda não entrou, clique em **Dar perfil a um usuário** e informe o nome de usuário com que a pessoa entra.

Quem entra com o papel de administrador do escritório na conta de acesso sempre tem o perfil Administrador, para que o escritório nunca fique sem quem administre os perfis.

## Histórico

A aba **Histórico** mostra toda mudança de perfis e de perfis dos usuários, e toda troca de perfil ativo, com quem fez, quando e o que mudou (por exemplo, "+Pode lançar em caso encerrado").
