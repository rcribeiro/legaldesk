# Feriados do escritório

Em **Administração › Feriados do escritório**, os administradores cadastram os dias em que o escritório não trabalha. Com os sábados e domingos, os feriados definem os **dias úteis** do escritório: de segunda a sexta, menos os feriados. O **corte de timesheet** conta dias úteis na tolerância e no corte por dias úteis. Por exemplo, se 1º de janeiro é feriado numa sexta-feira e o corte mensal tem tolerância de 1 dia útil, dezembro fecha só na segunda-feira seguinte.

Alterar os feriados muda os dias úteis daqui para a frente: um período do corte que ainda não fechou pode fechar um dia antes ou depois. Para que períodos fechados nunca reabram, com o corte ligado **não é possível incluir, alterar nem excluir um feriado até o dia do último fechamento**, nem um feriado anual que reabriria dias fechados; a tela explica até que dia.

## Cadastrar um feriado

1. Clique em **Novo feriado**.
2. Informe a **data** e o **nome**, por exemplo _Aniversário da cidade_.
3. Marque **Repete todo ano** para um feriado de data fixa, como 25/12 ou 1º/05: ele vale em todos os anos, no mesmo dia e mês. Deixe desmarcado para um feriado de uma data só, como Carnaval, Corpus Christi ou uma ponte decidida pelo escritório.
4. Clique em **Salvar**: a tela confirma e mostra o feriado no ano dele.

Um feriado anual em 29/02 só conta nos anos bissextos. Não é possível cadastrar dois feriados no mesmo dia com a mesma abrangência: nem duas datas iguais, nem um feriado de data única no dia e mês de um feriado da mesma abrangência que se repete todo ano (por exemplo, outro feriado em 11/08/2026 quando o Dia do Advogado, 11/08, já se repete), nem um feriado que se repete todo ano num dia e mês em que já há, na mesma abrangência, um feriado de data única deste ano ou de anos seguintes (exclua-o antes). Feriados de data única de anos passados não impedem nada: são histórico. A tela diz qual feriado já ocupa o dia. Mudar só o nome de um feriado é sempre possível. Na migração, um feriado de data única no dia de um feriado anual é mantido e aparece no relatório da migração.

## Onde o feriado vale

Cada feriado tem uma **abrangência**:

- **Todo o escritório:** vale para todas as unidades (por exemplo, um recesso decidido pelo escritório).
- **Nacional:** vale para todas as unidades no Brasil. Os feriados nacionais são os da lei: 1º/01, 21/04, 01/05, 07/09, 12/10, 02/11, 15/11, 20/11 e 25/12 (Lei 662/1949 com a redação da Lei 10.607/2002; Lei 6.802/1980; Lei 14.759/2023, a partir de 2024).
- **Estadual:** vale para as unidades num estado, como o 9 de julho em São Paulo (Lei estadual 9.497/1997).
- **Municipal:** vale para as unidades num município. Pela Lei 9.093/1995, os municípios declaram até quatro feriados religiosos, a Sexta-feira da Paixão incluída.
- **Da unidade:** vale só para uma unidade.

Carnaval, Quarta-feira de Cinzas e Corpus Christi não são feriados por lei federal: cadastre-os como feriados de todo o escritório, estaduais ou municipais conforme o escritório folga nesses dias.

Cada unidade tem o seu calendário: os feriados de todo o escritório, os nacionais, os do estado e do município da unidade (a **localização** dela em Tabelas de apoio) e os dela. Em **Calendário da unidade**, escolha uma unidade para ver todos os feriados que valem para ela; as abas filtram por abrangência, com a quantidade de cada uma. Dois feriados de abrangências diferentes podem cair no mesmo dia (por exemplo, o Natal nacional e uma cópia antiga da unidade); o dia conta uma vez só.

Um feriado pode ser de **meio período**: informe as **horas sem expediente** (por exemplo, 4). O dia continua fechado para o corte de timesheet, mas a meta de horas do dia é a jornada menos essas horas. **Conta para prazos** registra que, mesmo sem expediente, o dia conta para prazos processuais. O **código** é opcional, para integração com outros sistemas.

## Consultar, alterar e excluir

A lista mostra um ano por vez, com o dia da semana de cada feriado; use as setas para mudar de ano. Os feriados que se repetem aparecem em todos os anos. No menu de **Ações** de cada linha, **Editar** abre o feriado no formulário e **Excluir** pede confirmação. Ao excluir um feriado, o dia volta a ser útil se cair de segunda a sexta.

## Importar os feriados de um ano

**Importar feriados** mostra, para o ano escolhido, o que pode ser incluído de uma vez:

- os **feriados nacionais** previstos em lei, já marcados;
- **Carnaval** (segunda e terça), **Quarta-feira de Cinzas**, **Sexta-feira da Paixão** e **Corpus Christi**, também marcados: só são feriados onde uma lei estadual ou municipal diz (a Sexta-feira da Paixão é feriado religioso municipal pela Lei 9.093/1995), mas a maioria dos escritórios não trabalha nesses dias; desmarque os que o escritório não observa;
- os feriados estaduais e municipais conhecidos dos locais das suas unidades, com a lei de cada um (por exemplo, o 9 de julho em São Paulo);
- as linhas de um **arquivo CSV**, se você enviar um (até 1 MB), com as colunas `date`, `name`, `scope`, `uf`, `municipality_code`, `office_code`, `every_year`, `hours_off` e `counts_for_deadlines`.

Clique em **Ver o que será importado**: cada linha diz se é **Nova**, se **Já está cadastrada** ou por que seria **Recusada** (por exemplo, um dia já fechado pelo corte). Depois clique em **Importar marcados**: cada feriado é salvo com as mesmas regras de um feriado digitado, e a tela diz quantos entraram. O LegalDesk não busca feriados na internet.

Todo ano, a partir de 1º de novembro, se os feriados nacionais do ano seguinte ainda não estiverem cadastrados, os administradores recebem um aviso com o link para importá-los. Em **Configurações › Feriados** é possível pedir que o LegalDesk os inclua sozinho.

## Quem pode

Todos os usuários consultam os feriados. Cadastrar, alterar e excluir exige um perfil com a permissão de alterar as configurações (por padrão, o **Administrador**).

Na migração do LegalDesk 12, os feriados vêm do cadastro de feriados: os sem ano repetem todo ano; os de uma unidade continuam sendo só daquela unidade, e os sem unidade valem para o escritório inteiro; a quantidade de horas vira as horas sem expediente de um feriado de meio período, e "conta prazo jurídico" e o código são mantidos.

O corte de timesheet e a meta de horas de cada profissional contam os feriados da unidade em que ele estava no mês: os de todo o escritório, os nacionais, os do estado e do município da unidade (veja a localização em Tabelas de apoio) e os da própria unidade.
