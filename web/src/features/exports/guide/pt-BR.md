# Exportações

**Exportar**, em toda lista que tem esse botão (por exemplo Clientes, Casos, Timesheet, Profissionais, Regras de faturamento, Pré-faturas ou Pendências de cadastro), gera um arquivo CSV com as linhas que a lista mostra, com os mesmos filtros e a mesma ordenação. O arquivo abre direto no Excel.

## Listas pequenas e grandes

- **Até 10.000 linhas**, o arquivo baixa na hora, como um download comum do navegador.
- **Acima de 10.000 linhas**, o LegalDesk diz quantas linhas a lista tem e pergunta se você quer exportar em segundo plano. Se você confirmar, o arquivo é preparado enquanto você continua trabalhando, inclusive em outras telas ou com o navegador fechado. Um aviso no canto da tela mostra o progresso e, quando terminar, o sino avisa que o arquivo está pronto.
- **Acima de 1.000.000 de linhas**, a exportação é recusada: é o máximo que o Excel e o LibreOffice conseguem abrir. Use os filtros para reduzir a lista.

O arquivo traz as linhas como estavam no momento em que a exportação começou: o que alguém alterar enquanto ela é gerada não entra pela metade. O nome do arquivo diz a data e a hora desse momento, por exemplo `casos-2026-11-29-1432.csv`.

Cada pessoa pode ter até 3 exportações em andamento ao mesmo tempo.

## Em que idioma vem o arquivo

O arquivo vem no idioma em que você usa o LegalDesk: os títulos das colunas ("Código", "Nome", "Situação"), sim e não, e as situações ("Em andamento", "Pendente", "Aguardando revisão") saem em português, inglês ou espanhol, conforme o idioma escolhido no menu da sua conta. Já as datas (`2026-11-30`), os números (com ponto decimal) e os códigos saem sempre do mesmo jeito, e as colunas vêm sempre na mesma ordem, em qualquer idioma: assim, uma planilha ou um programa que leia o arquivo funciona para todos.

## Minhas exportações

Em **Minhas exportações** (no menu da sua conta) ficam todas as listas que você exportou:

- **Em andamento**: as que estão na fila ou sendo geradas, com o progresso e uma estimativa de quanto falta.
- **Prontas**: as que você pode baixar.
- **Todas**: inclusive as que falharam, foram canceladas ou expiraram.

Em **Ações** você pode **Baixar** o arquivo, **Cancelar** uma exportação que ainda não terminou (o arquivo não é gerado), **Excluir arquivo** antes do prazo (o registro continua) ou **Exportar de novo** a mesma lista com os mesmos filtros, com os dados de agora.

A coluna **Filtros** mostra os filtros que a lista tinha quando você exportou, do jeito que apareciam na tela: a aba, a pesquisa e cada filtro ("Situação: Ativo", "Nome contém “silva”"), no idioma em que você exportou. **Sem filtros** quer dizer a lista inteira. Exportações antigas mostram os filtros pelo nome do campo na lista.

## Por quanto tempo o arquivo fica disponível

O arquivo fica disponível por **7 dias** depois de pronto; o administrador pode mudar esse prazo de 1 a 30 dias em Configurações. Depois disso o arquivo é apagado e a exportação aparece como **Expirada**. Para ter o arquivo de novo, use **Exportar de novo**.

## Quem pode baixar

Só quem pediu a exportação pode baixar o arquivo, e só enquanto ainda puder ver aquela lista. Se a exportação tinha CPFs completos, também é preciso ainda ter a permissão de exportar CPFs completos. Se você perdeu a permissão, o LegalDesk avisa: "Você não tem mais permissão para baixar este arquivo."

O LegalDesk aplica na exportação exatamente as mesmas regras da tela: quem vê só as próprias horas exporta só as próprias horas, e o CPF sai mascarado para quem não tem a permissão de CPF completo. O aviso no sino e o e-mail (se você escolheu receber) dizem só o nome da lista e o número de linhas e levam para Minhas exportações; nunca trazem o arquivo.

## O registro das exportações

Toda exportação fica registrada: quem exportou, com qual perfil, qual lista, com quais filtros, quando, quantas linhas e se tinha CPF completo, e cada vez que o arquivo foi baixado. É o registro que a LGPD (Lei 13.709/2018, art. 37) pede de quem trata dados pessoais. Os registros são guardados por 5 anos.

Quem tem a permissão "Ver as exportações de todos os usuários" (o Administrador tem) vê esse registro em **Administração › Exportações**, pode filtrá-lo e exportá-lo, e pode cancelar uma exportação em andamento; quem pediu é avisado. Mesmo assim, não pode baixar os arquivos de outras pessoas.
