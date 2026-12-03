# Unificar cadastros

O sistema anterior permitia vários cadastros de pessoa com o mesmo CPF/CNPJ (por exemplo, a mesma empresa como cliente e como pagadora). Na migração, **todos são trazidos**, cada um com a pendência **Possível duplicidade**. Esta tela une esses cadastros em um só, quando você quiser — antes ou depois da virada.

## Como unificar

1. Em **Pendências de cadastro**, abra o menu **Ações** de uma possível duplicidade e escolha **Unificar cadastros** (ou use o botão no aviso do cliente).
2. A tela mostra lado a lado os cadastros com o mesmo CPF/CNPJ: o código no sistema anterior, os clientes de cada um e em quantas regras de faturamento é pagador.
3. Marque **Manter este** no cadastro que fica. Desmarque **Incluir na unificação** se algum não for a mesma pessoa.
4. Para cada campo (nome, nome fantasia, inscrições, e-mail, telefone), escolha qual valor fica.
5. Confira o resumo, marque **Entendo que a unificação não pode ser desfeita** e clique em **Unificar**.

## O que acontece

- Os **clientes** dos cadastros unificados passam a ser clientes do cadastro mantido.
- Nas **regras de faturamento** em que eles eram pagadores, o pagador passa a ser o cadastro mantido; se os dois pagavam a mesma regra, os percentuais são somados.
- **Todos os endereços** são mantidos, assim como **todos os e-mails, telefones e redes sociais**. O e-mail e o telefone escolhidos passam a ser os principais do cadastro mantido; se nenhum valor for escolhido, o principal do cadastro mantido continua. Um e-mail, telefone ou rede social que o cadastro mantido já tinha não fica repetido: o que veio do outro cadastro é arquivado.
- As pendências de possível duplicidade se resolvem. O histórico guarda o que veio de cada cadastro.
- A unificação **não pode ser desfeita**. Só quem tem a permissão **Unificar pessoas duplicadas** pode unificar: no padrão, o Administrador e o Administrador de faturamento.
