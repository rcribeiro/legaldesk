# Tabelas de apoio

Em **Administração › Tabelas de apoio** ficam as listas que os cadastros usam: **unidades do escritório**, **áreas jurídicas** e suas **subáreas**, **grupos jurídicos** e **grupos econômicos**. Cada tabela tem uma aba.

- **Unidade do escritório:** um local do escritório (uma filial), onde os casos são conduzidos e os profissionais trabalham.
- **Área jurídica:** a área do direito de um caso, como trabalhista ou tributário. Cada área pode ter **subáreas**.
- **Grupo jurídico:** a equipe a que um profissional pertence em um mês.
- **Grupo econômico:** os clientes que fazem parte do mesmo grupo de empresas.

## Cadastrar um item

1. Escolha a aba da tabela e clique em **Novo item**.
2. Informe o **nome** em português e, se quiser, a **sigla**. Para uma subárea, escolha antes a **área jurídica** a que ela pertence; ela não muda depois.
3. Se o escritório usa o LegalDesk em inglês ou espanhol, informe também o **nome em inglês** e o **nome em espanhol**. Quem usa o sistema nesses idiomas vê esse nome; sem ele, vê o nome em português.
4. Clique em **Salvar**: a página confirma e mostra o item na lista.

A sigla e o nome não se repetem na mesma tabela (maiúsculas e acentos não contam). Duas áreas diferentes podem ter subáreas com o mesmo nome.

## Localização da unidade

Cada **unidade do escritório** tem uma **localização**: o país e, no Brasil, o **município** (da lista do IBGE; a UF vem do município). A localização decide quais feriados valem para a unidade: os nacionais do país, os do estado, os do município, os de todo o escritório e os da própria unidade; sem município, só os nacionais e os de todo o escritório. Mudar a localização é recusado quando mudaria dias de um período já fechado pelo corte de timesheet.

Para informar, edite a unidade e escolha o país, a UF e o município em **Localização**. A coluna **Município** mostra onde cada unidade fica; o **Filtro avançado** filtra pelo país e pelo código IBGE do município. Ativar ou desativar a unidade não muda a localização.

Na migração, a localização vem da cidade da unidade no LegalDesk 12. Quando a cidade não corresponde a nenhum município do IBGE, a unidade fica sem município e aparece em **Pendências de cadastro** com a cidade de lá, até que um administrador escolha o município.

## Desativar em vez de excluir

Itens não são excluídos, porque clientes, casos e profissionais apontam para eles. No menu **Ações** de cada linha, **Desativar** tira o item das escolhas: ele não pode ser escolhido de novo, e os cadastros que já o usam o mantêm. **Reativar** o devolve.

## Buscar e filtrar

Busque pelo nome ou pela sigla, filtre por situação (ativo ou inativo) e, nas subáreas, pela área. O **Filtro avançado** combina condições sobre a sigla, os nomes e a situação. Clique nos títulos das colunas para ordenar. **Exportar** baixa a tabela com os filtros atuais em CSV. Percorra uma lista longa com **Anterior** e **Próxima**, no rodapé; a posição ("26–50 de 80") mostra onde você está.

## Quem pode

Todos os usuários veem as tabelas. Cadastrar e alterar itens exige um perfil que altere configurações (de fábrica, **Administrador**).

Na migração do LegalDesk 12, os itens vêm das suas tabelas de escritórios, áreas e subáreas jurídicas, grupos jurídicos e grupos de empresas, com a sigla (ou o código, quando não há sigla), o nome e a situação de lá. Itens com o mesmo nome continuam como estavam até que um administrador os renomeie; o relatório de migração mostra quantos são. Um item que o administrador alterou depois da migração mantém as alterações quando a migração roda de novo.
