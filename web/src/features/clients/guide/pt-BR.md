# Clientes

Cadastre as pessoas e empresas que o escritório representa e fatura. Cada cliente tem um código, uma etapa (Suspect, Prospect ou Efetivo) e uma situação (Em andamento ou Encerrado).

## Cadastrar um cliente

Só perfis com a permissão **Cadastrar e alterar clientes** cadastram e alteram clientes; nos perfis que já vêm prontos, o Faturista, o Administrador de faturamento e o Administrador. Os demais consultam os clientes, e **Novo cliente** não aparece para eles.

1. Em **Clientes**, clique em **Novo cliente**.
2. Escolha o **tipo de pessoa** e informe o **CNPJ/CPF**: somente números. A partir de julho de 2026 o CNPJ também pode ter letras. Com um CNPJ, **Buscar dados** preenche a empresa com o cadastro da Receita Federal; com CPF não há consulta pública, então preencha os dados à mão.
3. Preencha a **razão social** (ou o nome, para pessoa física) e os demais dados.
4. Informe o **endereço principal** e clique em **Salvar**. O código é gerado automaticamente.

### Município do endereço

Num endereço no Brasil, escolha a **UF** e comece a digitar o **município**: escolha o município na lista (maiúsculas e acentos não importam). O município é obrigatório, porque notas fiscais e impostos identificam o local pelo código do IBGE. Com **Buscar dados**, o município vem preenchido do cadastro da Receita Federal. Para um endereço no exterior, escolha o **país** e digite a cidade e o estado ou região.

Um endereço trazido do sistema anterior cuja cidade não foi reconhecida aparece com a pendência **Município não reconhecido**: escolha o município na lista e salve.

Se o CNPJ/CPF já existir, o sistema avisa. Para cadastrar uma **filial** da mesma empresa, use a pessoa já cadastrada.

## E-mails, telefones e redes sociais

Uma pessoa pode ter vários **e-mails**, **telefones** e **redes sociais**, e também vários endereços. Cada um pode ter um **rótulo** curto, como "Financeiro" ou "Pessoal", para saber para que serve.

- **Principal:** em cada tipo, um deles é o principal. É o e-mail e o telefone que o cliente usa, e os filtros **E-mail** e **Telefone** da lista procuram por eles. No filtro de telefone, digite o número como quiser: só os dígitos contam.
- **Os dados são da pessoa, não do cliente.** Se a mesma pessoa também é profissional do escritório, o e-mail principal é o mesmo nas duas telas: corrigi-lo aqui corrige lá.
- **Remover arquiva.** Um e-mail, telefone ou rede social já salvo não é apagado: ao clicar em **Arquivar**, ele some da tela, mas fica guardado. Clique em **Mostrar arquivados** e em **Restaurar** para trazê-lo de volta. Um item novo, ainda não salvo, é simplesmente removido. As mudanças valem quando você clica em **Salvar**.
- **Sem repetição:** a mesma pessoa não pode ter o mesmo e-mail duas vezes (maiúsculas não importam), nem o mesmo telefone digitado de outro jeito: "(11) 98765-4321" e "11 987654321" são o mesmo número. Um telefone tem pelo menos 8 dígitos.
- **Telefone:** informe o tipo (**Celular**, **Fixo**, **Fax** ou **Outro**) e marque **WhatsApp** quando o número atende por ele.
- **Redes sociais:** cole o endereço do perfil e a rede é reconhecida sozinha (LinkedIn, Instagram, Facebook, X, YouTube, TikTok); qualquer outro endereço da web vira **Site**. Para um @usuário, escolha a rede. Só endereços que começam com http:// ou https:// são aceitos como endereço de perfil.

O **endereço principal** também pode ter um rótulo. Endereços seguem a mesma regra: um endereço removido é arquivado, nunca apagado.

O e-mail, o telefone e a rede social **principais** saem na exportação da lista só para perfis com a permissão **Exportar e-mail, telefone e rede social na lista de clientes** (o Administrador e o Administrador de faturamento já vêm com ela). Sem ela, o arquivo não tem essas colunas, porque são dados pessoais (LGPD, Lei 13.709/2018, art. 6º, III: só o necessário para a finalidade). Uma exportação feita em segundo plano confere a permissão de novo ao começar e ao baixar o arquivo. Os meios de contato arquivados aparecem para todos que veem o cliente.

## Sócio responsável e grupo econômico

- **Sócio responsável:** o profissional que responde pelo cliente e pelo seu faturamento. Pode ser um sócio ativo, ou um profissional ativo marcado como **revisor**, como no LegalDesk 12. Os casos novos do cliente começam com esse sócio, e você pode trocá-lo no caso.
- **Grupo econômico:** o grupo de empresas a que o cliente pertence. O administrador do escritório mantém os grupos em **Administração › Tabelas de apoio**.

O cliente mantém o sócio e o grupo quando o profissional depois deixa o escritório ou deixa de ser sócio, ou quando o grupo é desativado; para escolhê-los de novo, eles precisam estar ativos. Os dois campos são opcionais; o escritório pode torná-los obrigatórios no layout da tela.

Na lista, filtre por **Sócio responsável** e **Grupo econômico** no **Filtro avançado**; a lista ordena pelo nome do grupo econômico. A exportação traz os dois.

## Encontrar um cliente

Busque por nome, nome fantasia, código ou CNPJ/CPF. Filtre pela situação.

## Encerrar ou reabrir

Abra o cliente e clique em **Encerrar** (ou **Reabrir**). O motivo é obrigatório e fica no histórico, com quem e quando. Um cliente com casos em andamento só pode ser encerrado depois que os casos forem encerrados.

## Campos do escritório

Os campos personalizados e o layout da tela são definidos pelo administrador do escritório em **Configuração**. Campos podem aparecer, ficar obrigatórios ou somente leitura conforme regras (por exemplo, só para pessoa jurídica).

## E-billing

Na tela de um cliente já salvo, a seção **E-billing** liga o faturamento eletrônico LEDES do cliente: marque **Utiliza e-billing**, escolha o **conjunto de códigos**, o **formato LEDES** e os **códigos obrigatórios** (tarefa e atividade, por padrão). A partir daí, quem lança horas nos casos do cliente escolhe esses códigos. A seção aparece para quem vê as regras de faturamento ou cadastra o e-billing; só perfis com a permissão **Cadastrar códigos de e-billing e o e-billing dos clientes** alteram a seção; mudá-la nunca altera horas já lançadas. Os códigos ficam em [Administração › Códigos de e-billing](/ebilling/code-sets).

## Antecedência das parcelas do fixo

Na tela de um cliente já salvo, **Antecedência das parcelas do fixo** diz quantos dias antes do vencimento as parcelas de honorário fixo do cliente entram na pré-fatura, em reais e em moeda estrangeira. Em branco vale a antecedência do escritório, de Configurações › Honorário fixo. Quem altera as regras de faturamento altera a antecedência; os valores próprios de cada cliente no SISJURI foram trazidos para cá.

## Condição de vencimento

Em **Condição de vencimento**, defina como o vencimento das faturas do cliente é calculado: dias após a emissão e, se quiser, dias do mês ou da semana. Ela é copiada para cada nova regra de faturamento do cliente; mudar aqui não muda as regras que já existem. Sem condição, vale o vencimento padrão do escritório. Veja o guia de Regras de faturamento para os detalhes.

Em **Dias para vencer sem condição**, informe, se o cliente tiver, quantos dias depois da emissão vencem as suas faturas sem condição de vencimento: **em reais** e **em moeda estrangeira**; a moeda da fatura escolhe qual vale. Em branco, vale o padrão do escritório (Configurações › Faturas). No escritório que usava o SISJURI, eles vieram das sugestões de vencimento próprias do cliente.

## Ordenar, filtrar e exportar

- **Ordenar:** clique no título de uma coluna para ordenar em ordem crescente; clique de novo para decrescente e mais uma vez para voltar à ordem padrão. Com **Shift+clique**, a coluna entra como critério seguinte (até três), e um número ao lado da seta mostra a ordem. Pelo teclado: Tab até o título e Enter (Shift+Enter para somar).
- **Filtro avançado:** clique em **Filtro avançado** e escolha o campo, o operador (por exemplo _contém_, _é a partir de_, _está entre_, _é_) e o valor. Com **Adicionar condição** você combina várias: a lista mostra só os registros que atendem a todas. Num campo com opções, marque mais de uma para aceitar qualquer uma delas. Depois clique em **Aplicar filtro**.
- Cada condição aparece como uma etiqueta acima da lista: clique no × para tirá-la, ou em **Limpar filtros** para tirar todas.
- A ordenação e os filtros ficam no endereço da página. Salve-o nos favoritos ou envie a um colega para abrir a mesma lista.
- Percorra a lista com **Anterior** e **Próxima**, no rodapé; a posição (por exemplo "11–20 de 70") mostra onde você está, e **Por página** define quantas linhas cada página tem. Não há salto para um número de página: para chegar a um registro, pesquise, filtre ou ordene pela coluna que você conhece.
- **Exportar** gera um arquivo CSV da lista, com os filtros e a ordenação atuais, que abre no Excel. Até 10.000 linhas o arquivo baixa na hora; acima disso, o LegalDesk pergunta se você quer exportar em segundo plano, prepara o arquivo enquanto você continua trabalhando e avisa no sino quando estiver pronto. Os arquivos ficam em [Minhas exportações](/exports). O máximo é 1.000.000 de linhas, o que uma planilha consegue abrir.

Por exemplo, os clientes abertos em 2024 na etapa Prospect: _Data de abertura está entre 01/01/2024 e 31/12/2024_ e _Etapa é Prospect_.

**CPF completo** é uma permissão (LGPD). Na tela, na lista, na ficha do cliente e na escolha de pessoas e pagadores, o CPF aparece mascarado (`***.456.789-**`) para quem não tem a permissão "Ver CPFs completos na tela" (nos perfis que já vêm prontos: Administrador, Faturista, Administrador de faturamento e Administrador financeiro, e todo perfil que cadastra clientes); sem ela, também não dá para buscar, filtrar ou ordenar por CPF. Ao salvar o cliente, um CPF mascarado mantém o CPF gravado. Na exportação, o CPF aparece mascarado para quem não tem a permissão "Exportar CPFs completos na lista de clientes" (Administrador, Faturista, Administrador de faturamento e Administrador financeiro, que emitem notas e cobranças). O CNPJ nunca é mascarado: é dado público da empresa. Quem tem a permissão de CPF completo exporta o CPF inteiro, e isso fica registrado na exportação.
