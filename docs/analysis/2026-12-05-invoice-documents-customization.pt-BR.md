# Documentos da fatura: o que o escritório pode personalizar (carta de cobrança e relatório da fatura)

Pesquisa para a pergunta do dono do produto em 2026-12-05: *"O Tenant Admin e o Administrador de faturamento vão poder personalizar a carta de cobrança e o relatório da fatura, como fazemos no SISJURI com Crystal Reports e no LD12 com Telerik?"* Alimenta o `docs/specs/invoices.md` §3.8 (PR #354: Invoice Print Model, Modelos de fatura, Telerik Web Report Designer embutido). Somente leitura: código legado, definições de relatório e DDL; nenhuma linha de dados, nenhum login legado. Versão em inglês (fonte): [invoice-documents-customization](2026-12-05-invoice-documents-customization.md).

Abreviações das evidências legadas:

- `SJ` = SISJURI v11 (`/mnt/e/Projetos/sisjuriv11`); `UF` = `SJ/BCSFaturamento/Units/uFaturamento.pas`; `REL` = `SJ/Repositorio/Compartilhado/Units/uAuxiliarRelatorio.pas`; `FILA` = `SJ/BCSFaturamento/Frames/EmissaoFaturaFilaImpFA.dfm` (opções da fila de impressão).
- `LD` = LegalDesk 12 (`/mnt/e/Projetos/_trunk/LegalDesk`); `CARTA`, `TS` = o `definition.xml` dentro de `LD/Analise Gerencial/Oracle/Relatórios/Faturamento/Faturamento Carta de Cobrança.trdp` e `…/Faturamento TimeSheet.trdp` (um `.trdp` é um zip); `FAT` = `LD/WebAPI/Controllers/OData/BackOfficeFaturaViewsController.cs`; `RWD` = `LD/WebAPI/Controllers/ReportWebDesignerController.cs`; `REGRA`, `PAG` = `LD/Model/Models/BackOfficeRegraFaturamento.cs`, `BackOfficeRegraFaturamentoPagador.cs`.

## 1. Resposta curta

**Sim, e com mais segurança do que hoje.** Nenhum dos dois sistemas legados deixa o Administrador de faturamento personalizar os documentos sem um técnico:

- **SISJURI**: os documentos são arquivos do Crystal Reports ao lado do executável. Um layout próprio do escritório é uma cópia do `.rpt` com um sufixo numérico, feita por um técnico no designer desktop do Crystal; o escritório só escolhe o código por Caso (relatório) e por Cliente (carta) e marca algumas caixas na hora de imprimir.
- **LegalDesk 12**: um administrador (`ADMIN`) pode editar os `.trdp` no designer web do Telerik, mas os arquivos rodam o próprio SQL, ficam numa pasta compartilhada, salvar grava direto sobre o arquivo que toda fatura usa, e só falam português ou inglês. O fluxo da Fatura usa uma única carta fixa para todos.

A plataforma pode dar a todo escritório **configurações sem designer** (logo, papel timbrado, seções, textos em três idiomas, idioma por Cliente ou Pagador, nome do arquivo) e reservar o **designer** para mudanças completas de layout, com permissão própria, rascunho e publicação, campos legais que não podem ser removidos e a versão do modelo fixada em cada Fatura emitida. Recomendação: **Opção B** (§6): configurações e o modelo de idiomas no M5; o designer como passo seguinte, com a equipe da Legal Desk subindo layouts sob medida enquanto isso.

## 2. O que os sistemas legados deixam o escritório personalizar hoje

| Aspecto | SISJURI v11 (Crystal Reports) | LegalDesk 12 (Telerik Reporting) |
| --- | --- | --- |
| Documentos | Arquivos separados: relatório da fatura por tipo (`FaturamentoTimeSheet`, `FaturamentoFixo`, `FaturamentoAdicional`, UF:1883-1901), carta de cobrança (`FaturamentoCartaCobranca`), carta unificada para fatura rateada (`FaturamentoCartaCobrancaRateio`, UF:2160-2163, `fnCartaCobUnificada` UF:4024), recibo, um boleto por banco (`BCSFaturamento/Reports/Boleto*.rpt`) | `.trdp` separados: carta (`Faturamento Carta de Cobrança`), relatório de horas (`Faturamento TimeSheet`), honorário fixo (`Faturamento Fixo`), com sub-relatórios (despesas, resumo por advogado, declaração de COFINS) |
| Quem edita o layout | Um técnico, fora do produto, no designer desktop do Crystal; arquivos procurados ao lado do `.exe` ou em `Relatorios\` (`fnVerificaPastas`, REL:233-240) | Usuários `ADMIN` no designer web embutido (RWD:29-31), sobre a pasta da preferência `DB_DIRETORIO_RELATORIOS` (RWD:37); salvar sobrescreve o arquivo em uso |
| Layouts próprios do escritório | Uma cópia chamada `<relatório><código>.rpt`, usada quando o código passa de 10 (relatório) ou de 1 (carta) (`fnSelecionaRelatorio`, REL:204-230) | Editar o arquivo compartilhado; nada por escritório ou por Cliente no fluxo da Fatura |
| Escolha por Cliente / Caso / Pagador | Código do relatório por Caso (`RCR.PASTA.COD_REL`, copiado para `FATPASTA.TIPO_RELAT`); código da carta por Cliente (`RCR.CLIENTE.COD_RELCARTACOB`) (`fnRetornaTipoRelat`, UF:2609-2680) | Os campos existem (`ID_TIPOCARTACOB`, `ID_TIPORELATORIO` na regra de faturamento, REGRA:85-97; `ID_TIPORELATORIO` por Pagador, PAG:117), mas o fluxo da Fatura sempre gera `Faturamento_Carta_Cobranca_Fatura` (FAT:35) |
| Idioma | Idioma do relatório e da carta por Caso (`IDIOMA`, `IDIOMA_CARTA_COB`, `BCSCadastro/DMs/CasoDM.pas:33`) e por Cliente (`CLICIDIOMRELAT`); nenhum arquivo por idioma, o idioma chega ao relatório como dado | Idioma do relatório e da carta por Cliente (`ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`, `LD/Model/Models/Cliente.cs:157-170`), por regra (`ID_IDIOMA`, REGRA:77) e por Pagador (PAG:125, :141). Os modelos conhecem **só português e "qualquer outro = inglês"**: `IIf(Fields.IDIOMA = "P", "Prezados Senhores,", "Gentlemen,")` (CARTA:187; 37 expressões assim na carta, 21 no TS). Sem espanhol. Os cadastros têm tradução (`CAD_IDIOMA_CATEGORIA`, `_SERVICO`, `_DESPESA`, `_DESCRICAO_PARCELAS`) |
| Opções sem designer | Caixas na impressão (FILA:593-678): não mostrar despesas, incluir nome do sócio (assinatura), usar a Redação do Caso, exibir logotipo, adicionar dados para depósito na carta, boleto contra apresentação, recibo, boleto, relatório de conferência; vias por Caso (`QTDVIACARTA`, `QTDVIARELAT`, padrão das preferências, UF:362-363) | Parâmetros do relatório cujo padrão o admin define uma vez por relatório (`SIS_RELAT_PARAMETROS.ValorPadrao`, `LD/Rule/Helpers/PCOHelper.cs:203-222`): carta: exibir logo (CARTA:952), assinatura (:964), agrupamento e mínimo da retenção PIS/COFINS/CSLL (:941), anexar declaração de COFINS (:240); relatório: usar redação, resumo geral, imprimir despesas, formato do tempo horas/UT (TS:1018). Por regra: despesas discriminadas (`IMPRIMIR_DESPESAS_DISCRIM`, REGRA:220), redação (`REDACAO`, REGRA:274) |
| Seções dos documentos | Não legível (`.rpt` compactado); parâmetros passados: escritório, fatura, usuário, data de emissão, imprimir despesas, Cliente, redação, minutas, logo (UF:1915-1957); carta: sócio, dados de depósito, contra apresentação (UF:2170-2230) | Carta: destinatário (endereço internacional e "NIF" fora do português), frase de abertura conforme honorários/despesas e depósito/boleto, totais, ISS, IRRF, PIS, COFINS, CSLL com alíquotas, base IBS/CBS, gross-up de despesas tributáveis, vencimento, dados bancários (`BANCO_*`, `CONTA_*`), instruções de pagamento (CARTA:816), assinatura. Relatório: horas por Caso, resumo por advogado (TS:644), despesas (TS:870), saldo do limite anterior/utilizado/final (TS:704), atividades não cobráveis marcadas |
| Fonte de dados | O `.rpt` lê o banco com o login do usuário (UF:1904-1907) | O `.trdp` traz a própria connection string Oracle e o SQL (`SqlDataSource`, CARTA:5, TS:5); o gerador troca a conexão na execução |
| Saída e entrega | Impressora, tela, PDF, Word, Excel, RTF ou *PDF Único* (carta + relatório + recibo + boleto num arquivo) (lista de resultado em FILA; UF:1251-1260); nome `<relatório><fatura>-<escritório>.pdf` (UF:2040) | PDF guardado no GED quando a preferência `ANEXO_AUTOMATICO_GED_FATURA` está ligada (FAT:85, `PCOHelper.cs:87`); *Enviar ao cliente*: o usuário escolhe documentos do GED, digita assunto e corpo, cada documento um anexo (FAT:116-153); por Pagador "envia fatura por e-mail" e endereço (`ENVIA_FATURA_EMAIL`, `EMAIL_ENVIO`, PAG:69, :107) |

O que os escritórios de fato usam: carta e relatório próprios (logo, timbre, redação), idioma por Cliente, mostrar ou esconder despesas e a redação, assinatura do sócio, dados bancários e um único PDF para enviar.

## 3. Idioma como dimensão de primeira classe

### 3.1 Idioma do documento por Cliente ou Pagador

Os dois legados têm, com **idiomas separados para carta e relatório** (SJ: `IDIOMA`, `IDIOMA_CARTA_COB` por Caso; LD: `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA` por Cliente e Pagador, ver §2). A plataforma já tem os dois: `invoiceLanguage` e `coverLetterLanguage` no Acordo de faturamento, copiados do Cliente, com exceção por Pagador e valor efetivo (`docs/specs/billing-arrangements.md` linhas 18, 79, 94). Padrão: o Idioma principal do Tenant. Idiomas: pt-BR, en, es. **Manter os dois idiomas** (uma subsidiária brasileira pode querer a carta em português e o detalhe de horas em inglês para o jurídico da matriz).

### 3.2 Rótulos e textos em três idiomas, e o fallback

- **Rótulos** ("Honorários", "Vencimento", "Total a pagar") vêm dos recursos da plataforma nos três idiomas, revisados como o resto da interface (`docs/terminology.md`). O Tenant pode trocar qualquer rótulo por idioma ("Honorários" → "Honorários advocatícios").
- **Blocos de texto** (abertura, fechamento, instruções de pagamento, assinatura) são do Tenant, um por idioma.
- **Nomes de cadastro** impressos (Tipos de atividade, Categorias, Tipos de honorário, descrições de desconto) são Nomes por idioma (ADR-0056).
- **Fallback:** rótulos nunca caem para outro idioma (a plataforma traz os três). Um Nome por idioma cai para o Idioma principal, como o ADR-0056 já diz. Um **bloco de texto** que falta no idioma do documento **não** imprime português calado numa carta em inglês: publicar as configurações falha quando um idioma usado por um Acordo ou Pagador ativo não tem o texto (`document-text-missing`, com o bloco e o idioma); se o idioma de um Pagador mudar depois, a emissão avisa e imprime o texto do Idioma principal, e a prévia aponta.

### 3.3 Formatação

Datas e números seguem o **idioma do documento**; valores ficam na **moeda da Fatura** (o Print Model já entrega valores arredondados e a moeda, §3.8.2):

| | pt-BR | en | es |
| --- | --- | --- | --- |
| Data (padrão: por extenso, sem ambiguidade) | 5 de dezembro de 2026 | December 5, 2026 | 5 de diciembre de 2026 |
| Data (curta, configuração) | 05/12/2026 | 12/05/2026 (EUA) | 05/12/2026 |
| Valor em BRL | R$ 1.234,56 | BRL 1,234.56 | BRL 1.234,56 |
| Valor em USD | US$ 1.234,56 | USD 1,234.56 | USD 1.234,56 |
| Horas | 12,50 h | 12.50 h | 12,50 h |

Recomendações: data por extenso como padrão (12/05 é 12 de maio para um brasileiro e 5 de dezembro para um americano); código ISO da moeda sempre que o símbolo for ambíguo ("$"); `en` segue o padrão dos EUA, com uma configuração do Tenant para dia-mês-ano quando o escritório fatura clientes do Reino Unido ou da Europa. O modelo define a cultura do relatório a partir de `Meta.Language`; nunca formata com a cultura do servidor (o LegalDesk 12 lê parâmetros com cultura pt-BR fixa, `LDTelerikReporting/trunk/CLAUDE.md`, "Tipos de parâmetro").

### 3.4 Um modelo para todos os idiomas, ou um por idioma?

| | Um layout, rótulos dos recursos (recomendado) | Um arquivo por idioma (spec do PR #354 hoje, §3.8.3) |
| --- | --- | --- |
| Manutenção | Uma mudança vale para os três idiomas | Toda mudança de layout feita três vezes; os arquivos divergem |
| Ativar espanhol num Tenant | Grátis (rótulos já vêm) | Mais três arquivos por modelo |
| Layouts que precisam diferir por idioma (palavras mais longas, A4 vs Letter, endereço no padrão americano) | O layout cresce com o texto; um arquivo de **exceção** por idioma permitido no nível designer, para o caso raro | Natural |
| Precedente legado | LegalDesk 12 (um arquivo, `IIf` por rótulo, CARTA:187) e SISJURI (um arquivo, idioma como dado) | Nenhum |
| Bilíngue (3.5) | Possível: o resolvedor devolve "pt / en" | Precisa de um quarto arquivo |

Recomendação: **um layout por parte**, com rótulos e textos ligados a grupos `Labels` e `Texts` do Print Model já resolvidos no idioma do documento (sem `IIf` nos modelos); arquivo de exceção por idioma só no nível designer. Isso muda a regra de um arquivo por idioma do §3.8.3 e a checagem `template-missing-file`.

### 3.5 Documentos bilíngues (pt-BR + en lado a lado)

Comum para grupos estrangeiros com entidade brasileira, e útil quando o documento pode ir a um tribunal brasileiro: documento em língua estrangeira só é juntado aos autos com versão para o português por tradutor juramentado (CPC, Lei 13.105/2015, art. 192, parágrafo único). Com rótulos vindos dos recursos, a opção de idioma *bilíngue* ("pt-BR / en": "Honorários / Fees") é barata para rótulos; os blocos de texto saem nas duas versões, o que dobra o tamanho. **Vale, mas depois** (esforço M): construir o resolvedor de rótulos aceitando um par de idiomas e ligar a opção quando um escritório piloto pedir.

### 3.6 Campos legais brasileiros ficam em português

- **A NFS-e** é o documento fiscal; é emitida pelo sistema municipal ou nacional de NFS-e no layout dele, em português, e a plataforma nunca a traduz (M6).
- **Legado:** o LegalDesk 12 traduz os rótulos de tributos nas cartas em inglês ("Withholding Income Tax", "COFINS Tax", "Service Tax") e imprime "NIF:" em vez de CNPJ/CPF para destinatários estrangeiros (expressões de endereço e documento na CARTA); o SISJURI não é legível no `.rpt`.
- **Proposta:** em qualquer idioma, os termos legais brasileiros mantêm o nome em português com uma explicação no idioma do documento: "CNPJ", "NFS-e nº", "IRRF (withholding income tax)", "ISS (municipal service tax)", "CSLL". O bloco de identificação do emissor (razão social, CNPJ, inscrição municipal) sai como registrado. O documento fiscal estrangeiro do destinatário mantém o próprio rótulo ("Tax ID", "NIF", "RUT"). *A confirmar com o Domain Expert:* quais campos a lei exige na fatura ou na carta (não na NFS-e); candidatos: a natureza e o valor dos serviços quando se emite duplicata de serviço (Lei 5.474/1968, art. 20) e as retenções informadas no pedido de pagamento (`docs/rules/brazilian-tax-legislation.md` §§1-2).

## 4. Cardápio de personalizações

Esforço: **S** até 3 dias, **M** até 2 semanas, **L** mais (construído por agentes, revisado). "MVP" é o M5 (primeiras Faturas emitidas); "depois" é após o Cutover do primeiro piloto, salvo se um piloto precisar.

### 4.1 Nível 1: configurações, sem designer (Administrador de faturamento ou Tenant Admin, `invoice-templates.manage`)

Guardadas como **Configurações do documento** na configuração do Tenant (ADR-0019, ADR-0044: rascunho, publicação, versões, rollback, três idiomas), por Modelo de fatura, lidas pelos layouts prontos através do Print Model. Um layout pronto mais estas configurações é o que a maioria dos escritórios precisa.

| # | Personalização | Valor para o escritório | Esforço | Rec. |
| --- | --- | --- | --- | --- |
| S1 | **Logo** (PNG/SVG, por Tenant, opcional por escritório de faturamento) | A marca em todo documento; SJ e LD têm "exibir logo" (FILA:650, CARTA:952) | S | MVP |
| S2 | **Papel timbrado por escritório de faturamento**: razão social, CNPJ, endereço, telefone, site, do Escritório (§7 O10), com uma linha livre de rodapé | Escritórios com várias unidades faturam pela entidade certa | M (campos do Escritório) | MVP |
| S3 | **Cor de destaque** de uma paleta checada (contraste), fonte do título entre 3 fontes embutidas | Cara do escritório sem perder legibilidade | S (cor) / S (fontes) | Cor no MVP, fontes depois |
| S4 | **Detalhe de horas sim ou não** por modelo, com exceção por Acordo | Honorário fixo sem horas; os demais precisam (SJ `FaturamentoFixo` vs `TimeSheet`) | S | MVP |
| S5 | **Agrupamento e ordem** das horas: Caso e data (padrão), Profissional, Tipo de atividade | O cliente pergunta "quem trabalhou quanto" ou "em quê" | M | MVP: Caso/data e Profissional; Atividade depois |
| S6 | **Colunas**: horas, valor-hora, valor, nome do Profissional ou Categoria (faturado como), horas trabalhadas vs faturadas | Uns nunca mostram valor-hora; alguns clientes exigem (e-billing) | S | MVP |
| S7 | **Formato do tempo**: horas decimais, hh:mm ou UT com a nota "1 UT = 6 min" (TS FormatoTempo, TS:1018) | Paridade com o LD12; há clientes que leem UT | S | MVP |
| S8 | **Resumo por Profissional** (horas, valor-hora, valor) e **por Categoria** | O *Resumo por Advogado* do LD12 (TS:644); a primeira pergunta do cliente | M | MVP (Profissional), Categoria depois |
| S9 | **Despesas**: ocultas, só total ou discriminadas (SJ "não aparecer despesas", FILA:593; LD `IMPRIMIR_DESPESAS_DISCRIM`, REGRA:220) | Exigência comum de clientes | S quando despesas forem faturadas (M5b) | Com o M5b |
| S10 | **Mostrar lançamentos não cobráveis** marcados com "*" (TS: "atividades não cobráveis") | Transparência para quem quer ver o trabalho baixado | S | Depois |
| S11 | **Bloco de saldo do limite** (anterior, utilizado, próximo) (TS:704) | Clientes com teto de honorários | M (precisa do saldo do teto no modelo) | Depois |
| S12 | **Saldo anterior / faturas em aberto** na carta | Cobrança | M (precisa do Contas a Receber) | Depois |
| S13 | **Bloco de retenções** (IRRF, CSLL…, alíquotas, líquido a pagar) | Obrigatório onde há retenção; a carta do LD12 tem | Vem com o M6 | Com o M6 |
| S14 | **Instruções de pagamento**: conta bancária do Acordo ou do Escritório, chave PIX em texto | O cliente sabe como pagar; SJ "Adicionar depósito" (FILA:669) | S | MVP |
| S15 | **QR Code PIX / boleto** | Pagamento mais rápido | L (integração com banco ou PSP) | Depois |
| S16 | **Blocos de texto com campos de mesclagem** em pt-BR/en/es: saudação, abertura (variantes só honorários / só despesas / ambos, como a frase de abertura da CARTA), fechamento, instruções de pagamento, assinatura (sócio escolhido por Acordo ou o sócio responsável; SJ "Incluir nome sócio", FILA:596; LD `Assinatura`, CARTA:964) | A redação do escritório sem designer; substitui as frases fixas do LD12 | M | MVP |
| S17 | **Redação** do Acordo sim ou não (SJ FILA:615, LD REGRA:274) | Já está no modelo (`Texts`) | S | MVP |
| S18 | **Modelo e idioma por Cliente, Acordo ou Pagador** (já no §3.8.3 "Choice") | Clientes diferentes, documentos diferentes | S | MVP |
| S19 | **Carta e relatório: um PDF ou arquivos separados** (SJ *PDF Único*); ordem carta → fatura → detalhe de horas | O contas a pagar de uns aceita um arquivo só; outros querem separados | S | MVP |
| S20 | **Padrão do nome do arquivo** com marcadores: `{prefixo}{número}`, código do Cliente, parte, idioma, data de emissão | Regras do contas a pagar do cliente ("NF-1234_ACME.pdf") | S | MVP |
| S21 | **Assunto e corpo do e-mail** por idioma com campos de mesclagem; quais partes vão anexas | Enviar sem digitar (o LD12 digita toda vez, FAT:116) | M | Com o passo de envio |
| S22 | **Tamanho do papel** A4 ou Carta (EUA) por modelo | Clientes americanos imprimem em Letter | S (os layouts prontos têm de caber nos dois) | Depois |
| S23 | **Carta unificada** para vários Pagadores de uma Pré-fatura (SJ `FaturamentoCartaCobrancaRateio`) | Rara; faturamento rateado | M | Não, salvo pedido do Domain Expert |
| S24 | Número de vias (SJ `QTDVIA*`) | Era do papel | – | Não |

### 4.2 Nível 2: designer (Tenant Admin, ou Administrador de faturamento com permissão)

| # | Personalização | Valor | Esforço | Rec. |
| --- | --- | --- | --- | --- |
| D1 | **Edição completa do layout** no Telerik Web Report Designer embutido, só sobre o Print Model, versões rascunho → publicada → aposentada (spec §3.8.3, §3.8.6) | Escritórios com layout próprio (clientes do SJ e do LD têm) | L | Passo seguinte ao M5 (Opção B) |
| D2 | **Subir um `.trdp`** feito no designer desktop pela equipe da Legal Desk, com as mesmas checagens | Atende a necessidade do D1 nos primeiros pilotos sem o designer web | S (sobre as checagens) | MVP |
| D3 | **Arquivo de exceção por idioma** para uma parte (§3.4) | Layouts raros que mudam por idioma | S sobre o D1 | Com o D1 |
| D4 | **Copiar um modelo pronto** como ponto de partida | Ninguém começa da página em branco | S | Com o D1 |

### 4.3 Proteções

| # | Proteção | Por quê | Esforço | Rec. |
| --- | --- | --- | --- | --- |
| G1 | **Blocos legais travados**: identificação do emissor, número da Fatura, datas de emissão e vencimento, destinatário e documento, totais, retenções (se houver), referência da NFS-e; os layouts prontos não os escondem, modelos do designer têm de ligá-los (checagem na publicação `template-required-field-missing`) | Um documento personalizado nunca perde o que a lei ou o contas a pagar do cliente exige | M | MVP (lista confirmada pelo Domain Expert) |
| G2 | **Prévia** com a amostra sintética em cada idioma, e com uma Fatura recente do próprio Tenant (§7 O9 b) | Ver o resultado antes de publicar | S / M | Sintética no MVP; Fatura própria no MVP para configurações, depois para o designer |
| G3 | **Versão fixada por Fatura emitida**: o PDF guardado é a reimpressão; *Gerar documento de novo* usa por padrão a versão **fixada** do modelo e das configurações, a atual só se escolhida | Reimpressões batem com o que o cliente recebeu; hoje o §3.8.4 regenera com a versão atual | S | MVP (mudança na spec) |
| G4 | **Quem edita**: configurações com `invoice-templates.manage` (Administrador de faturamento, Tenant Admin); designer e upload com `invoice-templates.design` separada (Tenant Admin por padrão) | Trocar uma frase não deveria exigir direito de layout; o LD12 só tinha `ADMIN` (RWD:30) | S | MVP |
| G5 | **Dados só do Print Model**: sem SQL, URLs ou código nos modelos (spec §3.8.3) | Os pacotes do LD12 trazem a própria connection string e SQL (CARTA:5): credencial dentro de arquivo e um desvio do isolamento entre Tenants | na spec | MVP |
| G6 | **Rascunho e publicação, auditoria, rollback** para configurações (versões da configuração) e modelos | O LD12 salva sobre o arquivo em uso (spec §7 O8) | na spec / grátis para configurações | MVP |
| G7 | **Checagem de textos completos** por idioma em uso (§3.2) | Nenhum parágrafo em português numa carta em inglês | S | MVP |

## 5. O que muda na spec (PR #354)

1. Acrescentar as **Configurações do documento** (Nível 1) ao §3.8.3 como configuração por Modelo de fatura, e os grupos do Print Model de que precisam: `Labels` e `Texts` resolvidos no idioma do documento, `Settings` (seções, agrupamento, colunas, formato do tempo), `Payment`.
2. Trocar "um `.trdp` por parte e idioma" por **um por parte**, com exceção opcional por idioma (§3.4).
3. Fixar a versão do modelo e das configurações ao regenerar (G3), separar `invoice-templates.design` de `.manage` (G4), acrescentar a checagem de campos travados (G1) e a de textos completos (G7).
4. Formatação pelo idioma do documento e a regra do código de moeda (§3.3), na documentação do Print Model.

## 6. Opções empacotadas

| | A. Só configurações | **B. Configurações agora, designer em seguida (recomendada)** | C. Tudo no M5 (PR #354 como está) |
| --- | --- | --- | --- |
| M5 | Layouts prontos; itens MVP do Nível 1; modelo de idiomas §3; G1-G7 | O mesmo que A, mais D2 (upload pela equipe da Legal Desk) | A + B + o designer web embutido (D1, D3, D4) |
| Depois | Layouts sob medida só pela equipe da Legal Desk, para sempre | Designer web (D1, D3, D4) como passo seguinte ao M5, antes do segundo piloto | Itens "depois" do Nível 1 |
| Autonomia do escritório | Redação, seções, idioma, marca; sem layout | O mesmo agora; layout completo depois | Completa desde o primeiro dia |
| Risco às datas do M5 | Menor | Baixo | Alto: sessão, armazenamento, sandbox e CSP do designer são esforço L e ficam no marco crítico da emissão |
| Paridade com o LD12 | Abaixo (admins do LD12 desenham) | Abaixo por algumas semanas, depois acima | Acima |

**Recomendação: B.** Quase tudo o que os escritórios mudam no SISJURI e no LegalDesk 12 (logo, timbre, redação, seções, idioma, assinatura, dados bancários, um PDF só) vira configuração que qualquer Administrador de faturamento muda com segurança, em três idiomas, o que nenhum dos legados oferece. Os poucos escritórios com layout próprio o recebem via D2 no Cutover, e o designer web vem quando a emissão estiver estável, com as proteções já no lugar.

## 7. Perguntas

- **Dono do produto:** Opção A, B ou C; um layout com rótulos (recomendado) ou um arquivo por idioma; documentos bilíngues depois (recomendado) ou agora; datas em `en` no padrão dos EUA por padrão.
- **Domain Expert:** os campos legais travados (G1); se os escritórios ainda precisam do anexo de declaração de COFINS (CARTA:240) depois da mudança de retenção de 2027 (`docs/rules/brazilian-tax-legislation.md` §2); se a carta unificada para vários Pagadores (S23) é usada.
