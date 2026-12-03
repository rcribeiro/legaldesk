-- SYNTHETIC LegalDesk 12 data for testing the migration tool (ADR-0015, ADR-0017).
-- Table shapes copied from "Instalação LegalDesk 01 - Estrutura Dados.sql" (CAD_PESSOA, CAD_PESSOAENDERECO,
-- CAD_CLIENTE, CAD_CLIENTEPAGADOR, CAD_CASO), without tablespaces. Every name, tax ID and address below is invented;
-- tax IDs have valid check digits. Never put real customer data in this file.
ALTER SESSION SET CONTAINER = FREEPDB1;

CREATE USER ldesk IDENTIFIED BY "local-dev-only" QUOTA UNLIMITED ON users;
GRANT CREATE SESSION, CREATE TABLE TO ldesk;

CREATE TABLE ldesk.cad_pessoa (
  id_pessoa VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL,
  nome VARCHAR2(255) NOT NULL, nome_fantasia VARCHAR2(200), tipo VARCHAR2(1) DEFAULT 'J' NOT NULL,
  estrangeiro VARCHAR2(1) DEFAULT 'N', cnpjcpf VARCHAR2(14), inscricao_estadual VARCHAR2(30), inscricao_municipal VARCHAR2(30),
  dbm VARCHAR2(1) DEFAULT 'N' NOT NULL, manutencao_dbm VARCHAR2(1) DEFAULT 'N' NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50) NOT NULL, origem_alteracao VARCHAR2(10), email VARCHAR2(200), telefone VARCHAR2(60), rede_social VARCHAR2(100),
  virtual VARCHAR2(1) DEFAULT 'N' NOT NULL);

CREATE TABLE ldesk.cad_pessoaendereco (
  id_pessoaendereco VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_pessoa VARCHAR2(50) NOT NULL,
  logradouro VARCHAR2(300), numero VARCHAR2(10), complemento VARCHAR2(60), bairro VARCHAR2(60), cep VARCHAR2(10),
  id_pais VARCHAR2(50), id_estado VARCHAR2(50), id_cidade VARCHAR2(50), endereco_internacional VARCHAR2(4000),
  telefone VARCHAR2(60), celular VARCHAR2(60), fax VARCHAR2(60), email VARCHAR2(255), observacao VARCHAR2(4000),
  id_classificacaobairro VARCHAR2(50), id_tipologradouro VARCHAR2(50),
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50) NOT NULL, origem_alteracao VARCHAR2(10));

CREATE TABLE ldesk.cad_cliente (
  id_cliente VARCHAR2(50) NOT NULL PRIMARY KEY, id_pessoa VARCHAR2(50) NOT NULL, id_licenca INTEGER DEFAULT 1 NOT NULL,
  codigo VARCHAR2(50) NOT NULL, loja VARCHAR2(50), tipo_cliente VARCHAR2(1) DEFAULT 'E' NOT NULL,
  situacao_cadastro VARCHAR2(1) DEFAULT 'D' NOT NULL, situacao VARCHAR2(1) DEFAULT 'A' NOT NULL,
  data_abertura TIMESTAMP WITH TIME ZONE NOT NULL, data_encerramento TIMESTAMP WITH TIME ZONE,
  id_profissional_resp VARCHAR2(50) NOT NULL, id_resp_cobranca VARCHAR2(50), id_moeda VARCHAR2(50) NOT NULL,
  id_idiomarelatorio VARCHAR2(50) NOT NULL, id_idiomacarta VARCHAR2(50) NOT NULL,
  cliente_escritorio VARCHAR2(1) DEFAULT 'N' NOT NULL, utiliza_ebilling VARCHAR2(1) DEFAULT 'N' NOT NULL, id_ebillingempresa VARCHAR2(50),
  id_tabelaservico VARCHAR2(50), cliente_raiz VARCHAR2(50), codigo_simplificado VARCHAR2(50), observacao_cad CLOB,
  novos_casos VARCHAR2(1) DEFAULT 'S' NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  cod_cliente INTEGER, origem_alteracao VARCHAR2(10), extradata VARCHAR2(4000), id_grupoempresa VARCHAR2(50), observacao_faturamento VARCHAR2(4000),
  abertura_automatica_caso VARCHAR2(1) DEFAULT 'N' NOT NULL, tipo_abertura_automatica_caso VARCHAR2(1) DEFAULT 'P' NOT NULL,
  encerramento_automatico_caso VARCHAR2(1) DEFAULT 'N' NOT NULL, confidencial VARCHAR2(1) DEFAULT 'N', id_segmento VARCHAR2(50),
  id_pessoaendereco_principal VARCHAR2(50),
  CONSTRAINT cad_cliente_codigo_uk UNIQUE (codigo, loja, id_licenca));

CREATE TABLE ldesk.cad_clientepagador (
  id_clientepagador VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_cliente VARCHAR2(50) NOT NULL,
  codigo VARCHAR2(50) NOT NULL, codigo_pagador VARCHAR2(50), id_pessoaend_contato VARCHAR2(50) NOT NULL, id_pessoa_pagador VARCHAR2(50) NOT NULL,
  padrao_cliente VARCHAR2(1) DEFAULT 'N' NOT NULL, observacao VARCHAR2(4000), situacao VARCHAR2(1) DEFAULT 'A' NOT NULL, codigo2 VARCHAR2(50),
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  origem_alteracao VARCHAR2(10));

CREATE TABLE ldesk.cad_caso (
  id_caso VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, codigo VARCHAR2(50) NOT NULL, codigo2 VARCHAR2(50),
  id_cliente VARCHAR2(50) NOT NULL, assunto VARCHAR2(200) NOT NULL, id_escritorio VARCHAR2(50), id_areajuridica VARCHAR2(50),
  id_subareajuridica VARCHAR2(50), id_tabelaservico VARCHAR2(50), observacao_cadastro VARCHAR2(4000), id_moeda VARCHAR2(50),
  id_idiomarelatorio VARCHAR2(50) NOT NULL, id_idiomacarta VARCHAR2(50), id_clientepagador VARCHAR2(50) NOT NULL,
  id_profissional_resp VARCHAR2(50), id_profissional_solic VARCHAR2(50), situacao_juridica VARCHAR2(1) DEFAULT 'A' NOT NULL,
  data_abertura TIMESTAMP WITH TIME ZONE NOT NULL, data_encerramento TIMESTAMP WITH TIME ZONE,
  bloqueia_timesheet VARCHAR2(1) DEFAULT 'N' NOT NULL, bloqueia_despesa VARCHAR2(1) DEFAULT 'N' NOT NULL, bloqueia_tabelado VARCHAR2(1) DEFAULT 'N' NOT NULL,
  situacao_cadastro VARCHAR2(1) DEFAULT 'P',
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  cod_cliente VARCHAR2(50), id_tipocobranca VARCHAR2(50), cobrar_despesas VARCHAR2(1) DEFAULT 'S' NOT NULL, cobrar_tabelado VARCHAR2(1) DEFAULT 'S' NOT NULL,
  percentual_alocacao NUMBER, cod_caso INTEGER, origem_alteracao VARCHAR2(10), extradata VARCHAR2(4000), observacao_faturamento CLOB, redacao CLOB,
  contrato VARCHAR2(1) DEFAULT 'N' NOT NULL, assunto_contrato VARCHAR2(200), id_contrato VARCHAR2(50), tipo_contrato VARCHAR2(1),
  origem VARCHAR2(10) DEFAULT 'F' NOT NULL, id_profissional_encerramento VARCHAR2(50), motivo_encerramento VARCHAR2(2000),
  id_profissional_reabertura VARCHAR2(50), data_reabertura TIMESTAMP WITH TIME ZONE, id_profissional_originador VARCHAR2(50),
  id_profissional_revisor VARCHAR2(50), id_tabelahonorario VARCHAR2(50), id_caso_mae VARCHAR2(50), confidencial VARCHAR2(1) DEFAULT 'N',
  aprovar_parcelas VARCHAR2(1) DEFAULT 'N', id_segmento VARCHAR2(50), codigo_segmento VARCHAR2(50), codigo_simplificado VARCHAR2(50),
  percentual_desconto NUMBER(17,2));

CREATE TABLE ldesk.cad_pais (
  id_pais VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(40) NOT NULL, sigla VARCHAR2(10) NOT NULL,
  estados VARCHAR2(1) DEFAULT 'S' NOT NULL, codigo VARCHAR2(50), id_regiao VARCHAR2(50));
CREATE TABLE ldesk.cad_estado (
  id_estado VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(40) NOT NULL, sigla VARCHAR2(10) NOT NULL,
  id_pais VARCHAR2(50) NOT NULL, codigo VARCHAR2(50), id_regiao VARCHAR2(50));
-- CODIGO_IBGE comes from "Atualização LegalDesk 01 - Estrutura Dados.sql"; older installs don't have it.
CREATE TABLE ldesk.cad_cidade (
  id_cidade VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(100) NOT NULL, id_pais VARCHAR2(50) NOT NULL,
  id_estado VARCHAR2(50), codigo VARCHAR2(50), id_regiao VARCHAR2(50), tipo VARCHAR2(1) DEFAULT 'A' NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL,
  codigo2 VARCHAR2(50) NOT NULL, chave_cnj VARCHAR2(1), codigo_totvs VARCHAR2(4),
  codigo_ibge VARCHAR2(7));

INSERT INTO ldesk.cad_pais (id_pais, nome, sigla) VALUES ('pais-br', 'Brasil', 'BR');
INSERT INTO ldesk.cad_pais (id_pais, nome, sigla) VALUES ('pais-us', 'Estados Unidos', 'US');
INSERT INTO ldesk.cad_pais (id_pais, nome, sigla) VALUES ('pais-xx', 'País Desconhecido', 'XYZ');
INSERT INTO ldesk.cad_estado (id_estado, nome, sigla, id_pais) VALUES ('uf-sp', 'São Paulo', 'SP', 'pais-br');
INSERT INTO ldesk.cad_estado (id_estado, nome, sigla, id_pais) VALUES ('uf-rj', 'Rio de Janeiro', 'RJ', 'pais-br');
INSERT INTO ldesk.cad_estado (id_estado, nome, sigla, id_pais) VALUES ('uf-mg', 'Minas Gerais', 'MG', 'pais-br');
-- Cities as the Pre-load meets them (ADR-0032): one with CODIGO_IBGE filled in (matched by it, whatever its spelling), one
-- loaded by the Protheus sync (CODIGO = UF_CODMUN), one from the SISJURI sync with no IBGE code (matched by name and UF,
-- ignoring case and accents), and one that is no IBGE Municipality (kept as text, a Data Issue). Municipality names and IBGE
-- codes are public reference data, not customer data.
INSERT INTO ldesk.cad_cidade (id_cidade, nome, id_pais, id_estado, codigo, codigo2, codigo_ibge) VALUES ('cid-sp', 'S. Paulo', 'pais-br', 'uf-sp', '4711', '-1001', '3550308');
INSERT INTO ldesk.cad_cidade (id_cidade, nome, id_pais, id_estado, codigo, codigo2) VALUES ('cid-rj', 'Rio De Janeiro', 'pais-br', 'uf-rj', '4712', '-1002');
INSERT INTO ldesk.cad_cidade (id_cidade, nome, id_pais, id_estado, codigo, codigo2) VALUES ('cid-bh', 'B. Horizonte', 'pais-br', 'uf-mg', 'MG_06200', 'MG_06200');
INSERT INTO ldesk.cad_cidade (id_cidade, nome, id_pais, id_estado, codigo2) VALUES ('cid-ficticia', 'Vila Fictícia do Norte', 'pais-br', 'uf-mg', 'T999');

-- Persons: a company (with two branch Clients), an individual, a foreign entity, and a payor-only company.
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, nome_fantasia, tipo, cnpjcpf, inscricao_municipal, codigo, email)
  VALUES ('p-acme', 'Indústria Exemplo Ltda', 'Exemplo', 'J', '11222333000181', '1234567', 'P1', 'financeiro@exemplo.invalid');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo, telefone)
  VALUES ('p-maria', 'Maria Fictícia da Silva', 'F', '12345678909', 'P2', '+55 11 90000-0000');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, estrangeiro, codigo)
  VALUES ('p-globex', 'Globex Example Inc.', 'E', 'S', 'P3');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-holding', 'Holding Exemplo S.A.', 'J', '44555666000181', 'P4');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-invalido', 'Empresa Com CNPJ Inválido Ltda', 'J', '11222333000199', 'P6');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-novo', 'Empresa Alfanumérica Exemplo Ltda', 'J', '12ABC345000188', 'P5');

INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, bairro, cep, id_estado, id_cidade, codigo)
  VALUES ('a-acme', 'p-acme', 'Rua das Flores Fictícias', '100', 'Centro', '01000-000', 'uf-sp', 'cid-sp', '1/E');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, cep, id_estado, id_cidade, codigo)
  VALUES ('a-maria', 'p-maria', 'Avenida Exemplo', '42', '20000-000', 'uf-rj', 'cid-rj', '2/E');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, endereco_internacional, id_pais, codigo)
  VALUES ('a-globex', 'p-globex', '1 Example Plaza, Springfield, USA', 'pais-us', '3/E');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, cep, id_estado, id_cidade, codigo)
  VALUES ('a-holding', 'p-holding', 'Alameda Modelo', '7', '30000-000', 'uf-mg', 'cid-bh', '4/E');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, id_pais, codigo)
  VALUES ('a-novo', 'p-novo', 'Rua Nova Exemplo', 'pais-xx', '5/E');

-- Clients: two branches of the same Person (LOJA 01/02), an individual, a closed foreign Client,
-- a prospect that refuses new Matters, and one still on a temporary negative code (never synced).
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, loja, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta, id_pessoaendereco_principal, confidencial)
  VALUES ('c-acme-01', 'p-acme', '100', '01', 'E', 'A', TIMESTAMP '2019-03-01 00:00:00 -03:00', 'prof-1', 'BRL', 'pt', 'pt', 'a-acme', 'N');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, loja, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta, id_pessoaendereco_principal)
  VALUES ('c-acme-02', 'p-acme', '100', '02', 'E', 'A', TIMESTAMP '2021-06-15 00:00:00 -03:00', 'prof-1', 'BRL', 'pt', 'pt', 'a-acme');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta, id_pessoaendereco_principal, confidencial)
  VALUES ('c-maria', 'p-maria', '101', 'E', 'A', TIMESTAMP '2020-01-10 00:00:00 -03:00', 'prof-2', 'BRL', 'pt', 'pt', 'a-maria', 'S');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao, data_abertura, data_encerramento, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta, id_pessoaendereco_principal)
  VALUES ('c-globex', 'p-globex', '102', 'E', 'E', TIMESTAMP '2018-05-01 00:00:00 -03:00', TIMESTAMP '2023-12-31 00:00:00 -03:00', 'prof-1', 'USD', 'en', 'en', 'a-globex');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta, novos_casos)
  VALUES ('c-holding', 'p-holding', '103', 'P', 'A', TIMESTAMP '2024-02-01 00:00:00 -03:00', 'prof-2', 'BRL', 'pt', 'pt', 'N');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao_cadastro, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta)
  VALUES ('c-temp', 'p-novo', '-48211', 'S', 'P', 'A', TIMESTAMP '2026-10-01 00:00:00 -03:00', 'prof-2', 'BRL', 'pt', 'pt');

-- Payors: each Client's own default payor, plus the holding paying for the first branch.
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-acme', 'c-acme-01', '100/1', 'a-acme', 'p-acme', 'S');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-acme2', 'c-acme-02', '100/2', 'a-acme', 'p-acme', 'S');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-holding', 'c-acme-01', '100/3', 'a-holding', 'p-holding', 'N');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-maria', 'c-maria', '101/1', 'a-maria', 'p-maria', 'S');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-globex', 'c-globex', '102/1', 'a-globex', 'p-globex', 'S');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-holding2', 'c-holding', '103/1', 'a-holding', 'p-holding', 'S');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-invalido', 'c-maria', '101/2', 'a-maria', 'p-invalido', 'N');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-temp', 'c-temp', '-48211/1', 'a-novo', 'p-novo', 'S');

-- Matters: open, blocked, closed with reason, a parent/child pair, one paid by another Person,
-- a title that collides with another only by case (RN-136 was not always enforced), and one on a temporary client.
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, confidencial)
  VALUES ('m-1', '0001', 'c-acme-01', '100', 'Consultoria Trabalhista', 'pt', 'pg-acme', 'A', TIMESTAMP '2019-03-05 00:00:00 -03:00', 'N');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, bloqueia_timesheet, bloqueia_despesa)
  VALUES ('m-2', '0002', 'c-acme-01', '100', 'Ação Indenizatória Fictícia', 'pt', 'pg-holding', 'A', TIMESTAMP '2020-07-01 00:00:00 -03:00', 'S', 'N');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, id_caso_mae)
  VALUES ('m-3', '0003', 'c-acme-01', '100', 'Recurso da Ação Indenizatória', 'pt', 'pg-acme', 'A', TIMESTAMP '2022-02-01 00:00:00 -03:00', 'm-2');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-4', '0004', 'c-acme-01', '100', 'CONSULTORIA TRABALHISTA', 'pt', 'pg-acme', 'A', TIMESTAMP '2023-01-01 00:00:00 -03:00');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-5', '0001', 'c-acme-02', '100', 'Contratos da Filial', 'pt', 'pg-acme2', 'A', TIMESTAMP '2021-07-01 00:00:00 -03:00');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, confidencial)
  VALUES ('m-6', '0001', 'c-maria', '101', 'Inventário Fictício', 'pt', 'pg-maria', 'A', TIMESTAMP '2020-02-01 00:00:00 -03:00', 'S');
-- m-7's SISJURI Client code is padded on the LegalDesk 12 side only ('0102'; SISJURI's RCR.PASTA.COD_CLIENTE is NUMBER(10)): every
-- Billing step must still match it to Client 102 (LegacyCodes).
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, data_encerramento, motivo_encerramento)
  VALUES ('m-7', '0001', 'c-globex', '0102', 'Cross-border Advisory', 'en', 'pg-globex', 'E', TIMESTAMP '2018-05-10 00:00:00 -03:00', TIMESTAMP '2023-12-20 00:00:00 -03:00', 'Projeto concluído');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, situacao_cadastro, data_abertura)
  VALUES ('m-8', '-9001', 'c-temp', '-48211', 'Caso Provisório', 'pt', 'pg-temp', 'A', 'P', TIMESTAMP '2026-10-02 00:00:00 -03:00');
-- A Matter billed to the payor whose CNPJ is invalid: it falls back to the Client as Payor, with a warning.
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, bloqueia_tabelado)
  VALUES ('m-9', '0002', 'c-maria', '101', 'Partilha Fictícia', 'pt', 'pg-invalido', 'A', TIMESTAMP '2021-04-01 00:00:00 -03:00', 'S');

-- Readiness Scan findings on the first real copy (2026-11-28), reproduced synthetically:
-- a second Person row with the same CNPJ as p-acme (merged into it, bringing its address), paying for m-10;
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-acme-dup', 'INDUSTRIA EXEMPLO LTDA (cobrança)', 'J', '11222333000181', 'P7');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, cep, id_estado, id_cidade, codigo)
  VALUES ('a-acme-dup', 'p-acme-dup', 'Rua da Cobrança Fictícia', '200', '01000-100', 'uf-sp', 'cid-sp', '7/E');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-acme-dup', 'c-maria', '101/3', 'a-acme-dup', 'p-acme-dup', 'N');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-10', '0003', 'c-maria', '101', 'Cobrança pela Indústria', 'pt', 'pg-acme-dup', 'A', TIMESTAMP '2024-03-01 00:00:00 -03:00');
-- a Client closed without a close date (inferred from its last closed Matter, m-11);
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-dormant', 'João Fictício Antigo', 'F', '52998224725', 'P8');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta)
  VALUES ('c-dormant', 'p-dormant', '104', 'E', 'E', TIMESTAMP '2015-01-01 00:00:00 -03:00', 'prof-1', 'BRL', 'pt', 'pt');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, cep, id_estado, id_cidade, codigo)
  VALUES ('a-dormant', 'p-dormant', 'Travessa Antiga', '3', '20000-100', 'uf-rj', 'cid-rj', '8/E');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-dormant', 'c-dormant', '104/1', 'a-dormant', 'p-dormant', 'S');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, data_encerramento)
  VALUES ('m-11', '0001', 'c-dormant', '104', 'Revisão Contratual Antiga', 'pt', 'pg-dormant', 'E', TIMESTAMP '2015-02-01 00:00:00 -03:00', TIMESTAMP '2022-08-15 00:00:00 -03:00');
-- a payor shaped like the SISJURI sync: the billing address is filed under a stand-in contact Person ('103/2C');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, codigo)
  VALUES ('p-holding-c', 'Departamento Financeiro Fictício', 'F', '103/2C');
INSERT INTO ldesk.cad_pessoaendereco (id_pessoaendereco, id_pessoa, logradouro, numero, cep, id_estado, id_cidade, codigo)
  VALUES ('a-holding-c', 'p-holding-c', 'Avenida da Cobrança', '900', '30100-000', 'uf-mg', 'cid-ficticia', '103/2E');
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente) VALUES ('pg-holding3', 'c-holding', '103/2', 'a-holding-c', 'p-holding', 'N');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-12', '0001', 'c-holding', '103', 'Reestruturação Societária', 'pt', 'pg-holding3', 'A', TIMESTAMP '2024-02-10 00:00:00 -03:00');
-- and a company without a CNPJ (required-tax-id), whose Client cannot be migrated.
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, codigo)
  VALUES ('p-semdoc', 'Empresa Sem Documento Ltda', 'J', 'P9');
INSERT INTO ldesk.cad_cliente (id_cliente, id_pessoa, codigo, tipo_cliente, situacao, data_abertura, id_profissional_resp, id_moeda, id_idiomarelatorio, id_idiomacarta)
  VALUES ('c-semdoc', 'p-semdoc', '105', 'E', 'A', TIMESTAMP '2025-05-05 00:00:00 -03:00', 'prof-2', 'BRL', 'pt', 'pt');
COMMIT;

-- A second legacy schema, shaped like SISJURI v11's (ADR-0029: the Legacy Archive copies every schema the login can read),
-- with the cases an archive must keep exactly: a table without a primary key holding identical rows, a 38-digit number,
-- dates and timestamps with and without time zone, a RAW key, a CLOB and a BLOB.
CREATE USER ssjr IDENTIFIED BY "local-dev-only" QUOTA UNLIMITED ON users;
GRANT CREATE SESSION, CREATE TABLE TO ssjr;
CREATE TABLE ssjr.fat_parametro (
  id RAW(16) NOT NULL PRIMARY KEY, nome VARCHAR2(100) NOT NULL, valor_grande NUMBER(38), percentual NUMBER(9,6),
  vigencia DATE, atualizado TIMESTAMP(6) WITH TIME ZONE, criado TIMESTAMP(9), observacao CLOB, anexo BLOB);
CREATE TABLE ssjr.log_sem_chave (evento VARCHAR2(50), quando DATE);
INSERT INTO ssjr.fat_parametro VALUES (HEXTORAW('0A0B0C0D0E0F10111213141516171819'), 'ARREDONDAMENTO', 12345678901234567890123456789012345678,
  4.650000, DATE '2026-01-31', TIMESTAMP '2026-11-28 10:15:30.123456 -03:00', TIMESTAMP '2026-11-28 10:15:30.123456789',
  'Texto longo fictício', HEXTORAW('00FF10203040'));
INSERT INTO ssjr.fat_parametro (id, nome) VALUES (HEXTORAW('FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF'), 'VAZIO');
INSERT INTO ssjr.log_sem_chave VALUES ('sync', DATE '2026-11-01');
INSERT INTO ssjr.log_sem_chave VALUES ('sync', DATE '2026-11-01');
INSERT INTO ssjr.log_sem_chave VALUES ('carga', NULL);
GRANT SELECT ON ssjr.fat_parametro TO ldesk;
GRANT SELECT ON ssjr.log_sem_chave TO ldesk;
-- SISJURI preferences (SSJR.CAD_PREFERENCIA) and their exceptions (SSJR.CAD_PREFEXCECAO), with the columns SISJURI reads
-- (SJ Repositorio/Funcoes/DAOsImp/UFuncoesPrefDBXDAO.pas, fnQueryPref and fnQueryPrefExcecao). Synthetic values: instalment
-- lead days 10 (national) and 30 (foreign), exceptions per Client (CODIGO1) and one per Client + second code.
CREATE TABLE ssjr.cad_preferencia (id_preferencia NUMBER NOT NULL PRIMARY KEY, nome VARCHAR2(30) NOT NULL, valor VARCHAR2(2000),
  excecao VARCHAR2(1) DEFAULT 'N', descricao VARCHAR2(200));
CREATE TABLE ssjr.cad_prefexcecao (id_preferencia NUMBER NOT NULL, codigo1 VARCHAR2(20) NOT NULL, codigo2 VARCHAR2(20), valor VARCHAR2(2000));
INSERT INTO ssjr.cad_preferencia VALUES (1, 'SUGVENCNAC', '10', 'S', 'Sugestão de vencimento nacional (dias)');
INSERT INTO ssjr.cad_preferencia VALUES (2, 'SUGVENCINTER', '30', 'S', 'Sugestão de vencimento internacional (dias)');
INSERT INTO ssjr.cad_preferencia VALUES (3, 'VINCTSFATFIXO', 'N', 'N', 'Vincula time sheets ao faturamento fixo');
INSERT INTO ssjr.cad_preferencia VALUES (4, 'EMIPREFATLIMTOTALEXCEDIDO', 'S', 'N', 'Emite pré-fatura com limite total excedido');
INSERT INTO ssjr.cad_prefexcecao VALUES (1, '101', NULL, '15');
INSERT INTO ssjr.cad_prefexcecao VALUES (1, '102', NULL, '15');
INSERT INTO ssjr.cad_prefexcecao VALUES (1, '103', NULL, '5');
INSERT INTO ssjr.cad_prefexcecao VALUES (1, '103', '0001', '20');
INSERT INTO ssjr.cad_prefexcecao VALUES (3, '101', NULL, 'S');
GRANT SELECT ON ssjr.cad_preferencia TO ldesk;
GRANT SELECT ON ssjr.cad_prefexcecao TO ldesk;
COMMIT;

-- A log table, which the platform does not take over: the Legacy Archive must leave it out (ADR-0030).
CREATE TABLE ldesk.sis_log (id NUMBER PRIMARY KEY, mensagem VARCHAR2(200));
INSERT INTO ldesk.sis_log VALUES (1, 'login');
COMMIT;

-- A Client child table the platform takes over but does not map yet (origination shares): archived with every column.
CREATE TABLE ldesk.cad_clientepart (id_clientepart VARCHAR2(50) NOT NULL PRIMARY KEY, id_cliente VARCHAR2(50) NOT NULL,
  id_profissional VARCHAR2(50) NOT NULL, percentual NUMBER(5,2) NOT NULL);
INSERT INTO ldesk.cad_clientepart VALUES ('cp-1', 'c-acme-01', 'prof-1', 60);
INSERT INTO ldesk.cad_clientepart VALUES ('cp-2', 'c-acme-01', 'prof-2', 40);
COMMIT;

-- Professionals (Time & Expense, docs/specs/migration-professionals.md). Table shapes copied from "Instalação LegalDesk 01 -
-- Estrutura Dados.sql" (CAD_CATEGORIA, CAD_PROFISSIONAL, CAD_RESUMOHISTORICO), without tablespaces. Invented names; valid CPFs.
CREATE TABLE ldesk.cad_categoria (
  id_categoria VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(100) NOT NULL, sigla VARCHAR2(10) NOT NULL,
  meta_padrao NUMBER, tecnico VARCHAR2(1) DEFAULT 'S' NOT NULL, ativo VARCHAR2(1) NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), limite_horas NUMBER, periodo_concessivo NUMBER, dias_permitidos NUMBER, meta_horas NUMBER,
  CONSTRAINT cad_categoria_sigla_uk UNIQUE (sigla, id_licenca));
CREATE TABLE ldesk.cad_profissional (
  id_profissional VARCHAR2(50) NOT NULL PRIMARY KEY, id_pessoa VARCHAR2(50) NOT NULL, id_licenca INTEGER DEFAULT 1 NOT NULL,
  sigla VARCHAR2(10) NOT NULL, id_escritorio VARCHAR2(50), id_grupojuridico VARCHAR2(50), id_categoria VARCHAR2(50) NOT NULL,
  socio VARCHAR2(1) DEFAULT 'N' NOT NULL, revisor VARCHAR2(1) DEFAULT 'N' NOT NULL,
  data_entrada TIMESTAMP WITH TIME ZONE NOT NULL, data_saida TIMESTAMP WITH TIME ZONE, horas_dia NUMBER DEFAULT 8 NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50) NOT NULL, recebe_rateio_desp VARCHAR2(1) DEFAULT 'S' NOT NULL, perc_remuneracao_variavel NUMBER, codigo_associado VARCHAR2(50),
  tecnico VARCHAR2(1) DEFAULT 'S' NOT NULL, cor VARCHAR2(30), apelido VARCHAR2(50),
  inicio_periodo_concessivo TIMESTAMP WITH TIME ZONE, fim_periodo_concessivo TIMESTAMP WITH TIME ZONE, periodo_vencimento NUMBER(3,0),
  parcelas_restantes NUMBER, dias_saldo NUMBER, oab VARCHAR2(20), ferias_vencidas VARCHAR2(2) DEFAULT 'N' NOT NULL, ferias_acumuladas VARCHAR2(1) DEFAULT 'N',
  virtual VARCHAR2(1) DEFAULT 'N' NOT NULL,
  CONSTRAINT cad_prof_sigla_uk UNIQUE (sigla, id_licenca));
CREATE TABLE ldesk.cad_resumohistorico (
  id_resumohistorico VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL,
  ano_mes_inicial VARCHAR2(7) NOT NULL, ano_mes_final VARCHAR2(7) NOT NULL, id_profissional VARCHAR2(50) NOT NULL,
  valor_hora NUMBER(15,7) DEFAULT 0 NOT NULL, horas_dia NUMBER DEFAULT 0 NOT NULL, data_entrada DATE, data_saida DATE,
  id_escritorio VARCHAR2(50), id_grupojuridico VARCHAR2(50), id_categoria VARCHAR2(50), recebe_rateio_desp VARCHAR2(1) DEFAULT 'S' NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), tecnico VARCHAR2(1) DEFAULT 'S' NOT NULL, virtual VARCHAR2(1) DEFAULT 'N' NOT NULL,
  CONSTRAINT cad_resumohistorico_uk UNIQUE (ano_mes_inicial, ano_mes_final, id_profissional));

INSERT INTO ldesk.cad_categoria (id_categoria, nome, sigla, ativo, codigo, limite_horas, meta_horas) VALUES ('cat-soc', 'Sócio', 'SOC', 'S', 'SOC', NULL, 120);
INSERT INTO ldesk.cad_categoria (id_categoria, nome, sigla, ativo, codigo, limite_horas, meta_horas) VALUES ('cat-adv', 'Advogado', 'ADV', 'S', 'ADV', NULL, 140);
INSERT INTO ldesk.cad_categoria (id_categoria, nome, sigla, ativo, codigo, limite_horas, meta_horas) VALUES ('cat-est', 'Estagiário', 'EST', 'N', 'EST', 6, 100);

-- Persons behind Professionals (Legal's step migrates them too); Maria is already a Client's Person.
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo, email)
  VALUES ('p-prof-ana', 'Ana Fictícia Advogada', 'F', '11144477735', 'P10', 'ana@exemplo.invalid');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-prof-bruno', 'Bruno Fictício Associado', 'F', '39053344705', 'P11');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-prof-virtual', 'Alocação Gerencial Fictícia', 'F', '24681357928', 'P12');
INSERT INTO ldesk.cad_pessoa (id_pessoa, nome, tipo, cnpjcpf, codigo)
  VALUES ('p-prof-carla', 'Carla Fictícia Oliveira', 'F', '13579246828', 'P13');

-- prof-1: a partner promoted in 2020 (two periods). prof-2: an associate whose history has a gap and whose current hours
-- differ from the latest row (the rows of 2023 and 2025 differ only by office, so they become one period). prof-3: Maria,
-- inactive, without history. prof-4: a managerial placeholder (VIRTUAL) with an end date in the future. prof-5: a second
-- active record of Ana (two active Professionals for one Person). prof-6: a history row nested inside another (the outer
-- row resumes after it).
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, apelido, oab, id_categoria, socio, revisor, data_entrada, horas_dia, codigo)
  VALUES ('prof-1', 'p-prof-ana', 'AFA', 'Ana', 'SP100001', 'cat-soc', 'S', 'S', TIMESTAMP '2015-02-02 00:00:00 -03:00', 8, 'AFA');
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, id_categoria, socio, revisor, data_entrada, horas_dia, codigo)
  VALUES ('prof-2', 'p-prof-bruno', 'BFA', 'cat-adv', 'N', 'N', TIMESTAMP '2021-05-10 00:00:00 -03:00', 7.5, 'BFA');
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, id_categoria, socio, revisor, data_entrada, data_saida, horas_dia, codigo)
  VALUES ('prof-3', 'p-maria', 'MFS', 'cat-adv', 'N', 'N', TIMESTAMP '2019-01-07 00:00:00 -02:00', TIMESTAMP '2023-06-30 00:00:00 -03:00', 8, 'MFS');
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, id_categoria, socio, revisor, data_entrada, data_saida, horas_dia, codigo, virtual)
  VALUES ('prof-4', 'p-prof-virtual', 'VIRT', 'cat-adv', 'N', 'N', TIMESTAMP '2020-01-01 00:00:00 -03:00', TIMESTAMP '2099-12-31 00:00:00 -03:00', 0, 'VIRT', 'S');
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, id_categoria, socio, revisor, data_entrada, horas_dia, codigo)
  VALUES ('prof-5', 'p-prof-ana', 'AFA2', 'cat-est', 'N', 'N', TIMESTAMP '2010-03-01 00:00:00 -03:00', 6, 'AFA2');
INSERT INTO ldesk.cad_profissional (id_profissional, id_pessoa, sigla, id_categoria, socio, revisor, data_entrada, horas_dia, codigo)
  VALUES ('prof-6', 'p-prof-carla', 'CFO', 'cat-adv', 'N', 'N', TIMESTAMP '2020-01-06 00:00:00 -03:00', 6, 'CFO');

INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-1a', '2015-02', '2019-12', 'prof-1', 8, 'cat-adv');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-1b', '2020-01', '9999-12', 'prof-1', 8, 'cat-soc');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-2a', '2021-05', '2022-06', 'prof-2', 6, 'cat-est');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria, id_escritorio)
  VALUES ('rh-2b', '2022-09', '2024-12', 'prof-2', 8, 'cat-adv', 'esc-sp');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria, id_escritorio)
  VALUES ('rh-2c', '2025-01', '9999-12', 'prof-2', 8, 'cat-adv', 'esc-rj');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-6a', '2020-01', '2022-12', 'prof-6', 8, 'cat-soc');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-6b', '2021-03', '2021-05', 'prof-6', 8, 'cat-adv');
INSERT INTO ldesk.cad_resumohistorico (id_resumohistorico, ano_mes_inicial, ano_mes_final, id_profissional, horas_dia, id_categoria)
  VALUES ('rh-6c', '2023-01', '9999-12', 'prof-6', 6, 'cat-adv');
COMMIT;

-- A Matter closed in LegalDesk 12 without a close date: migrated with the date of its last change (ADR-0028).
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, data_alteracao)
  VALUES ('m-13', '0003', 'c-acme-02', '100', 'Parecer Encerrado Sem Data', 'pt', 'pg-acme2', 'E', TIMESTAMP '2022-01-10 00:00:00 -03:00', TIMESTAMP '2024-05-20 15:00:00 -03:00');

-- Time entries (Time & Expense, docs/specs/time-entries.md). Table shapes copied from "Instalação LegalDesk 01 - Estrutura
-- Dados.sql" (CAD_TIPOATIVIDADE, FAT_TIMESHEET), without tablespaces or foreign keys. Invented narratives.
CREATE TABLE ldesk.cad_tipoatividade (
  id_tipoatividade VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, descricao VARCHAR2(100) NOT NULL,
  descricao_padrao VARCHAR2(2000), participacao_cli VARCHAR2(1) DEFAULT 'S' NOT NULL, cobravel VARCHAR2(1) DEFAULT 'S' NOT NULL,
  ativo VARCHAR2(1) DEFAULT 'S' NOT NULL, zera_tempo_revisado VARCHAR2(1) DEFAULT 'N' NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50));
CREATE TABLE ldesk.fat_timesheet (
  id_timesheet VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_caso VARCHAR2(50) NOT NULL,
  data TIMESTAMP WITH TIME ZONE NOT NULL, id_profissional_trab VARCHAR2(50) NOT NULL, id_profissional_rev VARCHAR2(50) NOT NULL,
  id_tipoatividade VARCHAR2(50) NOT NULL, hora_trabalhada NUMBER(15,7) DEFAULT 0 NOT NULL, hora_revisada NUMBER(15,7) DEFAULT 0 NOT NULL,
  descricao VARCHAR2(4000) NOT NULL, cobravel VARCHAR2(1) DEFAULT 'S' NOT NULL, situacao VARCHAR2(1) DEFAULT 'P' NOT NULL,
  id_tabelado VARCHAR2(50), id_ebillingfase VARCHAR2(50), id_ebillingtarefa VARCHAR2(50), id_ebillingatividade VARCHAR2(50),
  observacao VARCHAR2(2000), data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE,
  usuario_alteracao VARCHAR2(50), codigo VARCHAR2(50), origem_alteracao VARCHAR2(10), horario_especial VARCHAR2(1) DEFAULT 'N' NOT NULL,
  id_andamento VARCHAR2(50), hora_produtiva NUMBER(15,7) DEFAULT 0 NOT NULL, id_wo VARCHAR2(50), corte_gerencial VARCHAR2(1) DEFAULT 'N' NOT NULL,
  id_prefatura VARCHAR2(50), id_compromisso VARCHAR2(50), id_grupojuridico VARCHAR2(50) NOT NULL, data_sync TIMESTAMP WITH TIME ZONE,
  usuario_alteracao_hora_prod VARCHAR2(50), fluxo_aprovacao VARCHAR2(1) DEFAULT 'P' NOT NULL, motivo_reprovacao VARCHAR2(4000),
  id_profissional_reprovacao VARCHAR2(50), data_reprovacao TIMESTAMP WITH TIME ZONE, data_reenvio_revisao TIMESTAMP WITH TIME ZONE,
  copiado VARCHAR2(1) DEFAULT 'N' NOT NULL, revisao_faturamento VARCHAR2(1) DEFAULT 'N' NOT NULL, id_revisao_fixo VARCHAR2(50),
  id_saldo_horas VARCHAR2(50), codigo2 VARCHAR2(50), valor_hora NUMBER(17,4), id_moedatabh VARCHAR2(50),
  justificativa_profissional VARCHAR2(4000), possui_justificativa VARCHAR2(1) DEFAULT 'N', situacao_justificativa VARCHAR2(1) DEFAULT 'P');
-- Time Approval (docs/specs/timesheet-policies.md, "Pre-load"): rejection reasons and the current reasons of rejected entries
-- ("Instalação LegalDesk 01 - Estrutura Dados.sql":8890-8915, 10999-11030, without tablespaces or foreign keys).
CREATE TABLE ldesk.cad_motivo_reprovacao (
  id_motivo_reprovacao VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, descricao VARCHAR2(200) NOT NULL,
  ativo VARCHAR2(1) DEFAULT 'S' NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
CREATE TABLE ldesk.fat_timesheet_fluxo_aprov (
  id_timeshee_fluxo_aprov VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_timesheet VARCHAR2(50) NOT NULL,
  id_motivo_reprovacao VARCHAR2(50) NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
INSERT INTO ldesk.cad_motivo_reprovacao (id_motivo_reprovacao, descricao, ativo) VALUES ('mr-1', 'Descrição insuficiente', 'S');
INSERT INTO ldesk.cad_motivo_reprovacao (id_motivo_reprovacao, descricao, ativo) VALUES ('mr-2', 'Caso errado', 'N');

INSERT INTO ldesk.cad_tipoatividade (id_tipoatividade, descricao, cobravel, ativo, codigo, descricao_padrao) VALUES ('act-1', 'Pesquisa', 'S', 'S', 'PES', 'Pesquisa de jurisprudência fictícia');
INSERT INTO ldesk.cad_tipoatividade (id_tipoatividade, descricao, cobravel, ativo, codigo) VALUES ('act-2', 'Audiência', 'N', 'N', 'AUD');

-- ts-1: an ordinary pending entry, stored at noon (as LegalDesk 12 stores new entries). ts-2: worked by Bruno, billed as Ana,
-- with a fraction of a minute, billed. ts-3: on a closed Matter, by the inactive Maria, written off. ts-4: on the Matter with
-- time entries blocked, reviewed, zero minutes. ts-5: over 24 hours, on a pre-bill. ts-6: on the Matter Legal can't migrate
-- (temporary code). ts-7: an unknown billing status, not billable, with an internal note, an inactive Activity Type. ts-8: stored
-- at midnight during daylight saving time (-02:00), with a blank narrative.
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, hora_revisada, descricao, cobravel, situacao, id_grupojuridico)
  VALUES ('ts-1', 'm-1', TIMESTAMP '2024-03-04 12:00:00 -03:00', 'prof-1', 'prof-1', 'act-1', 90, 90, 'Análise de contrato fictício', 'S', 'P', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, hora_revisada, descricao, cobravel, situacao, id_grupojuridico)
  VALUES ('ts-2', 'm-1', TIMESTAMP '2024-03-04 12:00:00 -03:00', 'prof-2', 'prof-1', 'act-1', 37.5, 40, 'Pesquisa de jurisprudência fictícia', 'S', 'F', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, id_grupojuridico)
  VALUES ('ts-3', 'm-7', TIMESTAMP '2023-06-01 12:00:00 -03:00', 'prof-3', 'prof-3', 'act-1', 60, 'Cross-border memo', 'W', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, revisao_faturamento, id_grupojuridico)
  VALUES ('ts-4', 'm-2', TIMESTAMP '2022-05-02 12:00:00 -03:00', 'prof-2', 'prof-2', 'act-1', 0, 'Atividade zerada', 'P', 'S', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, id_prefatura, id_grupojuridico)
  VALUES ('ts-5', 'm-3', TIMESTAMP '2025-01-10 12:00:00 -03:00', 'prof-2', 'prof-2', 'act-1', 1500, 'Plantão fictício', 'P', 'pf-1', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, id_grupojuridico)
  VALUES ('ts-6', 'm-8', TIMESTAMP '2026-10-05 12:00:00 -03:00', 'prof-2', 'prof-2', 'act-1', 30, 'Caso provisório', 'P', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, cobravel, situacao, observacao, id_grupojuridico)
  VALUES ('ts-7', 'm-5', TIMESTAMP '2021-08-02 12:00:00 -03:00', 'prof-6', 'prof-6', 'act-2', 120, 'Audiência fictícia', 'N', 'X', 'Nota interna fictícia', 'g-1');
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, id_grupojuridico)
  VALUES ('ts-8', 'm-1', TIMESTAMP '2018-11-05 00:00:00 -02:00', 'prof-1', 'prof-1', 'act-1', 50, ' ', 'P', 'g-1');
-- 1,005 ordinary entries, so the Pre-load crosses a batch boundary (1,000 rows per batch).
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, descricao, situacao, id_grupojuridico)
  SELECT 'ts-bulk-' || LPAD(level, 4, '0'), 'm-12', FROM_TZ(CAST(DATE '2024-02-12' + MOD(level, 300) AS TIMESTAMP) + INTERVAL '12' HOUR, '-03:00'),
         'prof-6', 'prof-6', 'act-1', 30, 'Lançamento sintético ' || level, 'P', 'g-1'
  FROM dual CONNECT BY level <= 1005;
-- Revised time (HORA_REVISADA, Billable Time; docs/specs/time-review-by-matter.md §6). LegalDesk 12 sets it to the worked time on
-- every save, so it equals HORA_TRABALHADA unless a reviewer changed it: ts-1 equal; ts-2 revised to 40 (37.5 worked); ts-3 revised
-- with a fraction of a minute (45.5); ts-7 revised above 24 hours (1600); the others equal.
UPDATE ldesk.fat_timesheet SET hora_revisada = hora_trabalhada WHERE id_timesheet NOT IN ('ts-1', 'ts-2');
UPDATE ldesk.fat_timesheet SET hora_revisada = 45.5 WHERE id_timesheet = 'ts-3';
UPDATE ldesk.fat_timesheet SET hora_revisada = 1600 WHERE id_timesheet = 'ts-7';
-- Productive time (HORA_PRODUTIVA, Productive Time; docs/specs/time-entries.md, amendment 2026-12-02). LegalDesk 12 sets it to the
-- worked time on every save, so it equals HORA_TRABALHADA unless a reviewer changed it: ts-1 set to 60 (90 worked); ts-2 with a
-- fraction of a minute (30.5, 37.5 worked); ts-7 above the worked time (150, 120 worked; VALIDA_TEMPO_PRODUTIVO = N); the others equal.
UPDATE ldesk.fat_timesheet SET hora_produtiva = hora_trabalhada;
UPDATE ldesk.fat_timesheet SET hora_produtiva = 60 WHERE id_timesheet = 'ts-1';
UPDATE ldesk.fat_timesheet SET hora_produtiva = 30.5 WHERE id_timesheet = 'ts-2';
UPDATE ldesk.fat_timesheet SET hora_produtiva = 150 WHERE id_timesheet = 'ts-7';
-- Their review (FLUXO_APROVACAO P/A/R): ts-1 rejected by Bruno (prof-2) with two reasons and a note, then justified by its worker
-- and waiting for Bruno's decision on it (SITUACAO_JUSTIFICATIVA P: Pending here, with the response); ts-2 approved; ts-4 rejected
-- by its own worker (prof-2: a self-approval), its justification refused (R: stays Rejected); ts-7 an unknown value; ts-8 pending
-- again after a resubmission with a response.
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'R', id_profissional_reprovacao = 'prof-2', motivo_reprovacao = 'Detalhe a pesquisa',
  data_reprovacao = TIMESTAMP '2024-03-05 10:00:00 -03:00', justificativa_profissional = 'A pesquisa está na descrição',
  possui_justificativa = 'S', situacao_justificativa = 'P', data_alteracao = TIMESTAMP '2024-03-06 15:30:00 -03:00' WHERE id_timesheet = 'ts-1';
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'A' WHERE id_timesheet = 'ts-2';
-- ts-2 recorded by a secretary for prof-2 (LegalDesk 12 keeps the sign-in name as typed): the Pre-load's created_by.
UPDATE ldesk.fat_timesheet SET usuario_inclusao = 'Sara.Secretaria' WHERE id_timesheet = 'ts-2';
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'R', id_profissional_reprovacao = 'prof-2', data_reprovacao = TIMESTAMP '2022-05-03 09:00:00 -03:00',
  justificativa_profissional = 'Discordo', possui_justificativa = 'S', situacao_justificativa = 'R' WHERE id_timesheet = 'ts-4';
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'X' WHERE id_timesheet = 'ts-7';
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'P', data_reenvio_revisao = TIMESTAMP '2018-11-06 23:59:59 -02:00',
  justificativa_profissional = 'Descrição corrigida', possui_justificativa = 'S' WHERE id_timesheet = 'ts-8';
INSERT INTO ldesk.fat_timesheet_fluxo_aprov (id_timeshee_fluxo_aprov, id_timesheet, id_motivo_reprovacao) VALUES ('fa-1', 'ts-1', 'mr-1');
INSERT INTO ldesk.fat_timesheet_fluxo_aprov (id_timeshee_fluxo_aprov, id_timesheet, id_motivo_reprovacao) VALUES ('fa-2', 'ts-1', 'mr-2');
INSERT INTO ldesk.fat_timesheet_fluxo_aprov (id_timeshee_fluxo_aprov, id_timesheet, id_motivo_reprovacao) VALUES ('fa-3', 'ts-4', 'mr-1');
-- Every bulk entry rejected with mr-1 (by Ana, prof-1), so the reasons cross a batch boundary (1,000 rows); ts-bulk-0997's pair is
-- held twice (another licence), right at the boundary: it is one reason here.
UPDATE ldesk.fat_timesheet SET fluxo_aprovacao = 'R', id_profissional_reprovacao = 'prof-1', data_reprovacao = TIMESTAMP '2024-12-02 10:00:00 -03:00'
  WHERE id_timesheet LIKE 'ts-bulk-%';
INSERT INTO ldesk.fat_timesheet_fluxo_aprov (id_timeshee_fluxo_aprov, id_timesheet, id_motivo_reprovacao)
  SELECT 'fa-' || id_timesheet, id_timesheet, 'mr-1' FROM ldesk.fat_timesheet WHERE id_timesheet LIKE 'ts-bulk-%';
INSERT INTO ldesk.fat_timesheet_fluxo_aprov (id_timeshee_fluxo_aprov, id_licenca, id_timesheet, id_motivo_reprovacao) VALUES ('fa-dup', 2, 'ts-bulk-0997', 'mr-1');
-- Favourite Matters (LDESK.FAT_CASO_FAVORITO, "Instalação LegalDesk 01 - Estrutura Dados.sql":10965-10983, without
-- tablespaces): Ana's favourite m-1, and Bruno's m-8, the Matter Legal can't migrate (temporary code).
CREATE TABLE ldesk.fat_caso_favorito (
  id_caso_favorito VARCHAR2(50) NOT NULL PRIMARY KEY, id_caso VARCHAR2(50) NOT NULL, id_profissional VARCHAR2(50) NOT NULL,
  id_licenca INTEGER DEFAULT 1 NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
INSERT INTO ldesk.fat_caso_favorito (id_caso_favorito, id_caso, id_profissional, data_inclusao) VALUES ('fav-1', 'm-1', 'prof-1', TIMESTAMP '2025-02-03 09:00:00 -03:00');
INSERT INTO ldesk.fat_caso_favorito (id_caso_favorito, id_caso, id_profissional) VALUES ('fav-2', 'm-8', 'prof-2');
-- Timers (LDESK.SIS_CRONOMETRO, "Instalação LegalDesk 01 - Estrutura Dados.sql":10920-10959, without tablespaces): Ana's paused
-- timer with a draft on m-1 and act-1 (25 minutes), her running one with a draft on an unknown Matter.
CREATE TABLE ldesk.sis_cronometro (
  id_cronometro VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_profissional VARCHAR2(50) NOT NULL,
  titulo VARCHAR2(100), tempo_inicial TIMESTAMP WITH TIME ZONE NOT NULL, tempo_transcorrido INTEGER DEFAULT 0 NOT NULL,
  ativo VARCHAR2(2) DEFAULT 'N' NOT NULL, campos CLOB NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
INSERT INTO ldesk.sis_cronometro (id_cronometro, id_profissional, titulo, tempo_inicial, tempo_transcorrido, ativo, campos, data_inclusao)
  VALUES ('tm-1', 'prof-1', 'Ligação fictícia', TIMESTAMP '2025-02-03 09:00:00 -03:00', 1500000, 'N',
  '{"entity":{"CasoId":"m-1","TipoAtividadeId":"act-1","Data":"2025-02-03T00:00:00","Descricao":"Reunião fictícia","Observacao":null},"origin":"timer"}',
  TIMESTAMP '2025-02-03 09:00:00 -03:00');
INSERT INTO ldesk.sis_cronometro (id_cronometro, id_profissional, titulo, tempo_inicial, tempo_transcorrido, ativo, campos)
  VALUES ('tm-2', 'prof-1', NULL, TIMESTAMP '2025-02-04 10:00:00 -03:00', 60000, 'S', '{"entity":{"CasoId":"m-unknown","Data":"2025-02-04T00:00:00"}}');
-- An early-morning timer without a day in its draft: its day is the creation day in the firm's time zone (5 February).
INSERT INTO ldesk.sis_cronometro (id_cronometro, id_profissional, titulo, tempo_inicial, tempo_transcorrido, ativo, campos, data_inclusao)
  VALUES ('tm-4', 'prof-1', 'Madrugada', TIMESTAMP '2025-02-05 01:30:00 -03:00', 120000, 'N', '{}', TIMESTAMP '2025-02-05 01:30:00 -03:00');
-- Vacation requests (LDESK.CAD_AGENDAMENTO_FERIAS, columns of Model/Models/AgendamentoDeFerias.cs, without tablespaces): one approved
-- whose entries the worker hadn't created, one with a template Matter of another client and one still in approval (migrated as
-- Scheduled Vacations), one already finished (left).
CREATE TABLE ldesk.cad_agendamento_ferias (
  id_agendamento_ferias VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_profissional VARCHAR2(50) NOT NULL,
  id_profissional_responsavel VARCHAR2(50), id_profissional_rh VARCHAR2(50), situacao VARCHAR2(2), aprovacao_gestor VARCHAR2(2), aprovacao_rh VARCHAR2(2),
  periodo_inicial TIMESTAMP WITH TIME ZONE NOT NULL, periodo_final TIMESTAMP WITH TIME ZONE NOT NULL, dias_solicitados INTEGER,
  timesheet_model CLOB, timesheet_view_model CLOB, timesheet_finalizado VARCHAR2(1) DEFAULT 'N',
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
INSERT INTO ldesk.cad_agendamento_ferias (id_agendamento_ferias, id_profissional, situacao, aprovacao_gestor, aprovacao_rh, periodo_inicial, periodo_final, timesheet_model, timesheet_finalizado)
  VALUES ('af-1', 'prof-1', 'F', 'A', 'A', TIMESTAMP '2030-03-04 00:00:00 -03:00', TIMESTAMP '2030-03-08 00:00:00 -03:00', '{"TipoAtividadeId":"act-1","Descricao":"Férias fictícias"}', 'N');
INSERT INTO ldesk.cad_agendamento_ferias (id_agendamento_ferias, id_profissional, situacao, aprovacao_gestor, aprovacao_rh, periodo_inicial, periodo_final, timesheet_finalizado)
  VALUES ('af-2', 'prof-1', 'F', 'A', 'A', TIMESTAMP '2024-07-01 00:00:00 -03:00', TIMESTAMP '2024-07-05 00:00:00 -03:00', 'S');
INSERT INTO ldesk.cad_agendamento_ferias (id_agendamento_ferias, id_profissional, situacao, aprovacao_gestor, aprovacao_rh, periodo_inicial, periodo_final, timesheet_model, timesheet_finalizado)
  VALUES ('af-3', 'prof-1', 'EA', 'EA', 'EA', TIMESTAMP '2030-04-01 00:00:00 -03:00', TIMESTAMP '2030-04-05 00:00:00 -03:00', '{"TipoAtividadeId":"act-1"}', 'N');
-- af-4: its template's Matter (m-6) is not the internal client's; it falls back to the Vacation Matter setting with a Data Issue.
INSERT INTO ldesk.cad_agendamento_ferias (id_agendamento_ferias, id_profissional, situacao, aprovacao_gestor, aprovacao_rh, periodo_inicial, periodo_final, timesheet_model, timesheet_finalizado)
  VALUES ('af-4', 'prof-1', 'F', 'A', 'A', TIMESTAMP '2030-05-06 00:00:00 -03:00', TIMESTAMP '2030-05-10 00:00:00 -03:00', '{"CasoId":"m-6","TipoAtividadeId":"act-1"}', 'N');
-- af-5: approved too, overlapping af-1 (LegalDesk 12 allowed it): its days after af-1 are scheduled on their own, with a Data Issue.
INSERT INTO ldesk.cad_agendamento_ferias (id_agendamento_ferias, id_profissional, situacao, aprovacao_gestor, aprovacao_rh, periodo_inicial, periodo_final, timesheet_model, timesheet_finalizado)
  VALUES ('af-5', 'prof-1', 'F', 'A', 'A', TIMESTAMP '2030-03-07 00:00:00 -03:00', TIMESTAMP '2030-03-12 00:00:00 -03:00', '{"TipoAtividadeId":"act-1"}', 'N');
-- Shared entries (LDESK.FAT_TIMESHEETVINCULADO, DDL:10715-10762, without tablespaces and the licence key): one accepted with
-- the colleague's entry (ts-2) and time kept in step, one pending, one rejected, one with an unknown status, and the pending one
-- offered again to the same colleague (no unique key in LegalDesk 12).
CREATE TABLE ldesk.fat_timesheetvinculado (
  id_timesheetvinculado VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_timesheet VARCHAR2(50) NOT NULL,
  id_profissional VARCHAR2(50) NOT NULL, id_timesheet_novo VARCHAR2(50), sincroniza_tempo VARCHAR2(1) DEFAULT 'S' NOT NULL,
  sincroniza_descricao VARCHAR2(1) DEFAULT 'S' NOT NULL, situacao VARCHAR2(1) DEFAULT 'P' NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE,
  usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50));
INSERT INTO ldesk.fat_timesheetvinculado (id_timesheetvinculado, id_timesheet, id_profissional, id_timesheet_novo, sincroniza_tempo, sincroniza_descricao, situacao, data_inclusao, usuario_inclusao, data_alteracao, usuario_alteracao)
  VALUES ('tv-1', 'ts-1', 'prof-2', 'ts-2', 'S', 'N', 'A', TIMESTAMP '2024-03-04 18:00:00 -03:00', 'usuario.ficticio', TIMESTAMP '2024-03-05 09:30:00 -03:00', 'outro.ficticio');
INSERT INTO ldesk.fat_timesheetvinculado (id_timesheetvinculado, id_timesheet, id_profissional, situacao, data_inclusao, usuario_inclusao)
  VALUES ('tv-2', 'ts-5', 'prof-1', 'P', TIMESTAMP '2025-01-10 18:00:00 -03:00', 'usuario.ficticio');
INSERT INTO ldesk.fat_timesheetvinculado (id_timesheetvinculado, id_timesheet, id_profissional, situacao, data_inclusao, usuario_inclusao, data_alteracao, usuario_alteracao)
  VALUES ('tv-3', 'ts-4', 'prof-1', 'R', TIMESTAMP '2022-05-02 18:00:00 -03:00', 'usuario.ficticio', TIMESTAMP '2022-05-03 10:00:00 -03:00', 'outro.ficticio');
INSERT INTO ldesk.fat_timesheetvinculado (id_timesheetvinculado, id_timesheet, id_profissional, situacao)
  VALUES ('tv-4', 'ts-1', 'prof-6', 'X');
INSERT INTO ldesk.fat_timesheetvinculado (id_timesheetvinculado, id_timesheet, id_profissional, situacao)
  VALUES ('tv-5', 'ts-5', 'prof-1', 'P');
-- Narrative Shortcuts (LDESK.CAD_TERMOS_SUBSTITUICAO, "Instalação LegalDesk 01 - Estrutura Dados.sql":4868-4911, without tablespaces):
-- an active term and an inactive one with the same abbreviation (UNIQUE (TERMO, ATIVO) allows it).
CREATE TABLE ldesk.cad_termos_substituicao (
  id_termo_substituicao VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, termo VARCHAR2(50) NOT NULL,
  substituicao VARCHAR2(4000) NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE,
  usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50), CONSTRAINT termo_ativo_uk UNIQUE (termo, ativo));
INSERT INTO ldesk.cad_termos_substituicao (id_termo_substituicao, termo, substituicao, ativo) VALUES ('ts-pi', 'PI', 'petição inicial', 'S');
INSERT INTO ldesk.cad_termos_substituicao (id_termo_substituicao, termo, substituicao, ativo) VALUES ('ts-pi-old', 'PI', 'peça inicial', 'N');
-- ts-pí: active too, the same abbreviation ignoring accents (LegalDesk 12's unique key is exact): migrated inactive, with a Data
-- Issue. ts-p-i: a term with a space the Narrative field can't expand: migrated as it is, with a Data Issue.
INSERT INTO ldesk.cad_termos_substituicao (id_termo_substituicao, termo, substituicao, ativo) VALUES ('ts-pí', 'PÍ', 'petição inicial acentuada', 'S');
INSERT INTO ldesk.cad_termos_substituicao (id_termo_substituicao, termo, substituicao, ativo) VALUES ('ts-p-i', 'P I', 'petição com espaço', 'S');
-- Preferences (LDESK.SIS_PREFERENCIA, "Instalação LegalDesk 01 - Estrutura Dados.sql":366-390, without tablespaces), only those
-- the Pre-load maps to Tenant Settings (ADR-0044): a 6-minute Billing Increment, the Complementary Time Client and its Vacation
-- Matter (ids of CAD_CLIENTE and CAD_CASO, as LegalDesk 12 stores them).
CREATE TABLE ldesk.sis_preferencia (
  id_preferencia VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(50) NOT NULL, codigo VARCHAR2(50),
  descricao VARCHAR2(400) NOT NULL, tipo VARCHAR2(2) NOT NULL, valor VARCHAR2(500), modulo VARCHAR2(50) NOT NULL, estrutura_tipo VARCHAR2(2000),
  interna VARCHAR2(1) DEFAULT 'N' NOT NULL, estrutura_excecao VARCHAR2(200), origem_alteracao VARCHAR2(10),
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  extradata VARCHAR2(4000), expira_sessao VARCHAR2(1) DEFAULT 'N' NOT NULL, excecao_perfil VARCHAR2(1) DEFAULT 'N' NOT NULL,
  excecao_individual VARCHAR2(1) DEFAULT 'N' NOT NULL, excecao_tela VARCHAR2(1) DEFAULT 'N' NOT NULL, opcao_usuario VARCHAR2(1) DEFAULT 'N' NOT NULL,
  backoffice VARCHAR2(50) DEFAULT 'P,S,L' NOT NULL);
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-ut', 'UT_QUANT_MINUTOS', 'Quantidade de minutos de uma UT.', 'N', '6', 'Timesheet');
-- Revised time shown to every timekeeper: a Permission per Profile here (time-entries.view-own-billable-time), reported as a warning.
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-revisado', 'TIMESHEET_EXIBIR_TEMPO_REVISADO', 'Exibir tempo revisado no timesheet.', 'S', 'S', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-produtivo', 'EXIBIR_TEMPO_PRODUTIVO_PREFAT', 'Exibir o tempo produtivo na revisão de pré-faturas.', 'B', 'S', 'Faturamento');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-tempocomp', 'CLIENTE_TEMPOCOMP', 'Cliente para utilização de tempo complementar', 'L', 'c-acme-01', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-ferias', 'CASO_FERIAS', 'Indique o caso para lançamento de time sheet em férias', 'L', 'm-4', 'Dashboard');
-- Matter numbering per Client (ADR-0049), as LegalDesk 12 installs it (Dados Oficiais.sql:6269).
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-caso-cliente', 'CODIGO_CASO_CLIENTE', 'Código do caso por cliente', 'B', 'S', 'Cadastro');
-- The Cut-off (ADR-0042) as LegalDesk 12 ships it: monthly and weekly (Monday) on, tolerances 0/12:00, the rest off.
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-mensal', 'PERIODO_CORTE_MENSAL', 'Ativa o período de corte MENSAL para o lançamento de time sheets. S/N', 'B', 'S', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-semanal', 'PERIODO_CORTE_SEMANAL', 'Ativa o período de corte SEMANAL para o lançamento de time sheets. DOM/SEG/.../SAB/N', 'O', 'SEG', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-tol', 'PERIODO_CORTE_TOLERANCIA', 'Tolerância após a data de corte: dias/hora:minuto', 'C', '1/12:00', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-tol-sem', 'PERIODO_CORTE_TOLERANCIA_SEMANAL', 'Tolerância após a data de corte semanal: dias/hora:minuto', 'C', '0/12:00', 'Timesheet');
-- The Grace Window for rejected entries: 2 business days (LegalDesk 12 seeds it empty: none).
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-fluxo', 'CORTE_FLUXO_REVISAO', 'Quantidade de dias úteis para permitir o ajuste no timesheet em caso de reprovação do lançamento', 'C', '2', 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-corte-data', 'PERIODO_CORTE_DATA', 'Período de corte por dia do mês. 1/2/.../31/N', 'C', NULL, 'Timesheet');
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-tempots', 'TEMPO_TS', 'Exibir o tempo dos time sheets em <HM> horas e minutos ou <UT> UTs.', 'O', 'HM', 'Timesheet');
-- The back office in use (Dados Oficiais.sql:5278): LegalDesk, so the Pre-load never reads SISJURI's preferences; one Profile
-- exception (SIS_PREFERENCIA_PERFIL, "Instalação LegalDesk 01 - Estrutura Dados.sql":449-470) for `make legacy-settings`.
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-backoffice', 'LD_BACKOFFICE', 'Indica o BackOffice utilizado. (S - Sisjuri / P - Protheus / L - LegalDesk)', 'O', 'L', 'Sistema');
CREATE TABLE ldesk.sis_preferencia_perfil (
  id_preferencia_perfil VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_perfil VARCHAR2(50) NOT NULL,
  nome VARCHAR2(50) NOT NULL, valor VARCHAR2(500), data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50), id_preferencia VARCHAR2(50) NOT NULL);
INSERT INTO ldesk.sis_preferencia_perfil (id_preferencia_perfil, id_perfil, nome, valor, id_preferencia) VALUES ('pp-1', 'perfil-ficticio', 'LD_BACKOFFICE', 'S', 'pref-backoffice');
-- The Complementary Time Client has a per-Profile value too: a record id, which the settings command never prints.
INSERT INTO ldesk.sis_preferencia_perfil (id_preferencia_perfil, id_perfil, nome, valor, id_preferencia) VALUES ('pp-2', 'perfil-ficticio', 'CLIENTE_TEMPOCOMP', 'c-acme-02', 'pref-tempocomp');
COMMIT;
-- Holidays (LDESK.CAD_FERIADO, "Instalação LegalDesk 01 - Estrutura Dados.sql":7202-7220, without tablespaces): yearly ones
-- (ANO null), a dated one, an office's copy of a yearly one on the same day (kept: another scope), and an office's own holiday.
CREATE TABLE ldesk.cad_feriado (
  id_feriado VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, data TIMESTAMP WITH TIME ZONE NOT NULL,
  descricao VARCHAR2(200) NOT NULL, id_escritorio VARCHAR2(50), tipo VARCHAR2(1) DEFAULT 'V', quantidade_horas NUMBER,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), dia NUMBER, mes NUMBER, ano NUMBER, conta_prazo_juridico VARCHAR2(1) DEFAULT 'N');
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano, codigo) VALUES ('fer-1', TIMESTAMP '2015-01-01 00:00:00 -02:00', 'Confraternização Universal', 'F', 1, 1, NULL, 'CONF');
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano) VALUES ('fer-2', TIMESTAMP '2015-12-25 00:00:00 -02:00', 'Natal', 'F', 25, 12, NULL);
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano, conta_prazo_juridico) VALUES ('fer-3', TIMESTAMP '2027-02-08 00:00:00 -03:00', 'Carnaval', 'V', 8, 2, 2027, 'S');
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, id_escritorio, tipo, dia, mes, ano) VALUES ('fer-4', TIMESTAMP '2015-12-25 00:00:00 -02:00', 'Natal (filial)', 'esc-2', 'F', 25, 12, NULL);
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, id_escritorio, tipo, dia, mes, ano) VALUES ('fer-5', TIMESTAMP '2015-01-25 00:00:00 -02:00', 'Aniversário da cidade fictícia', 'esc-2', 'F', NULL, NULL, NULL);
-- Another row of the same Office on the same day (merged), a partial day of one Office with an integration code repeated from
-- fer-1 (kept without it), and a dated row typed as yearly (the year wins).
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, id_escritorio, tipo, dia, mes, ano) VALUES ('fer-6', TIMESTAMP '2015-01-25 12:00:00 -02:00', 'Aniversário (cópia)', 'esc-2', 'F', 25, 1, NULL);
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, id_escritorio, tipo, dia, mes, ano, quantidade_horas, codigo) VALUES ('fer-7', TIMESTAMP '2027-12-24 00:00:00 -03:00', 'Véspera de Natal (meio expediente)', 'esc-sp', 'V', 24, 12, 2027, 4, 'CONF');
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano) VALUES ('fer-8', TIMESTAMP '2028-11-15 00:00:00 -03:00', 'Proclamação da República', 'F', 15, 11, 2028);
-- Hours outside (0, 24) after rounding: migrated as a whole day, with a Data Issue. (CODIGO is VARCHAR2(50), as the platform's code.)
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano, quantidade_horas, codigo) VALUES ('fer-9', TIMESTAMP '2028-12-31 00:00:00 -03:00', 'Réveillon', 'V', 31, 12, 2028, 24.004, 'REV-FIC');
-- A dated holiday on the yearly firm Natal's day and month: both kept, reported (holiday-dated-on-yearly-day).
INSERT INTO ldesk.cad_feriado (id_feriado, data, descricao, tipo, dia, mes, ano) VALUES ('fer-10', TIMESTAMP '2024-12-25 00:00:00 -03:00', 'Natal 2024', 'V', 25, 12, 2024);
COMMIT;

-- Reference Lists (docs/specs/pilot-fields.md §5). Table shapes copied from "Instalação LegalDesk 01 - Estrutura Dados.sql"
-- (CAD_ESCRITORIO :4599, CAD_AREAJURIDICA :4262, CAD_SUBAREAJURIDICA :4769, CAD_GRUPOJURIDICO :4689, CAD_GRUPOEMPRESA :6065),
-- without tablespaces or foreign keys. Invented names. Two active offices and an inactive one (no SIGLA: its CODIGO is the
-- code); two areas, a sub-area each and one whose area doesn't exist (a damaged copy); a practice group; two client groups,
-- one without a code.
CREATE TABLE ldesk.cad_escritorio (
  id_escritorio VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_empresa VARCHAR2(50) NOT NULL,
  nome VARCHAR2(100) NOT NULL, ativo VARCHAR2(1) NOT NULL, data_inativo TIMESTAMP WITH TIME ZONE,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), logradouro VARCHAR2(200), cep VARCHAR2(10), id_pais VARCHAR2(50), id_estado VARCHAR2(50), id_cidade VARCHAR2(50),
  telefone VARCHAR2(60), filial VARCHAR2(50), sigla VARCHAR2(5), virtual VARCHAR2(1) DEFAULT 'N' NOT NULL);
CREATE TABLE ldesk.cad_areajuridica (
  id_areajuridica VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(100) NOT NULL,
  sigla VARCHAR2(20) NOT NULL, ativo VARCHAR2(1) NOT NULL, data_inativo TIMESTAMP WITH TIME ZONE,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), processo VARCHAR2(1) DEFAULT 'S' NOT NULL);
CREATE TABLE ldesk.cad_subareajuridica (
  id_subareajuridica VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_areajuridica VARCHAR2(50) NOT NULL,
  nome VARCHAR2(100) NOT NULL, sigla VARCHAR2(10), ativo VARCHAR2(1) NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50));
CREATE TABLE ldesk.cad_grupojuridico (
  id_grupojuridico VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_escritorio VARCHAR2(50) NOT NULL,
  nome VARCHAR2(100) NOT NULL, sigla VARCHAR2(20) NOT NULL, id_profissional VARCHAR2(50), ativo VARCHAR2(1) NOT NULL,
  data_inativo TIMESTAMP WITH TIME ZONE, email_grupo VARCHAR2(50),
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50), id_grupojuridico_sup VARCHAR2(50), tipo_equipe VARCHAR2(1) DEFAULT 'T' NOT NULL, nomegrupopadrao VARCHAR2(100),
  virtual VARCHAR2(1) DEFAULT 'N' NOT NULL);
CREATE TABLE ldesk.cad_grupoempresa (
  id_grupoempresa VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(100) NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50), data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50),
  codigo VARCHAR2(50));
INSERT INTO ldesk.cad_escritorio (id_escritorio, id_empresa, nome, ativo, codigo, sigla, id_pais, id_estado, id_cidade) VALUES ('esc-sp', 'emp-1', 'Unidade Fictícia Paulista', 'S', '001', 'SP', 'pais-br', 'uf-sp', 'cid-sp');
INSERT INTO ldesk.cad_escritorio (id_escritorio, id_empresa, nome, ativo, codigo, sigla, id_pais, id_cidade) VALUES ('esc-rj', 'emp-1', 'Unidade Fictícia Carioca', 'S', '002', 'RJ', 'pais-br', 'cid-rj');
INSERT INTO ldesk.cad_escritorio (id_escritorio, id_empresa, nome, ativo, codigo, id_pais, id_cidade) VALUES ('esc-2', 'emp-1', 'Unidade Fictícia Antiga', 'N', '003', 'pais-br', 'cid-ficticia');
INSERT INTO ldesk.cad_areajuridica (id_areajuridica, nome, sigla, ativo) VALUES ('area-trab', 'Trabalhista Fictício', 'TRAB', 'S');
INSERT INTO ldesk.cad_areajuridica (id_areajuridica, nome, sigla, ativo) VALUES ('area-trib', 'Tributário Fictício', 'TRIB', 'S');
INSERT INTO ldesk.cad_subareajuridica (id_subareajuridica, id_areajuridica, nome, sigla, ativo) VALUES ('sub-trab-cons', 'area-trab', 'Consultivo', 'CONS', 'S');
INSERT INTO ldesk.cad_subareajuridica (id_subareajuridica, id_areajuridica, nome, ativo) VALUES ('sub-trib-cont', 'area-trib', 'Contencioso', 'N');
INSERT INTO ldesk.cad_subareajuridica (id_subareajuridica, id_areajuridica, nome, ativo) VALUES ('sub-orfa', 'area-inexistente', 'Subárea Sem Área', 'S');
INSERT INTO ldesk.cad_grupojuridico (id_grupojuridico, id_escritorio, nome, sigla, ativo) VALUES ('gj-1', 'esc-sp', 'Grupo Fictício Empresarial', 'EMP', 'S');
INSERT INTO ldesk.cad_grupoempresa (id_grupoempresa, nome, codigo) VALUES ('ge-1', 'Grupo Econômico Fictício', 'GE1');
INSERT INTO ldesk.cad_grupoempresa (id_grupoempresa, nome) VALUES ('ge-2', 'Outro Grupo Fictício');
-- The same name twice (migrated as it is; the Migration Report counts it).
INSERT INTO ldesk.cad_grupoempresa (id_grupoempresa, nome) VALUES ('ge-3', 'OUTRO GRUPO FICTICIO');
COMMIT;

-- The pilot fields on Clients and Matters (docs/specs/pilot-fields.md §5): a Client Group and Professionals found and not
-- found, a Matter fully classified (its originator left: kept as it was), one whose Office doesn't exist.
UPDATE ldesk.cad_cliente SET id_grupoempresa = 'ge-1' WHERE id_cliente = 'c-acme-01';
UPDATE ldesk.cad_cliente SET id_grupoempresa = 'ge-inexistente' WHERE id_cliente = 'c-maria';
UPDATE ldesk.cad_cliente SET id_profissional_resp = 'prof-inexistente' WHERE id_cliente = 'c-globex';
UPDATE ldesk.cad_caso SET id_escritorio = 'esc-sp', id_areajuridica = 'area-trab', id_subareajuridica = 'sub-trab-cons',
  id_profissional_resp = 'prof-1', id_profissional_solic = 'prof-2', id_profissional_originador = 'prof-3', id_profissional_revisor = 'prof-inexistente'
  WHERE id_caso = 'm-1';
UPDATE ldesk.cad_caso SET id_escritorio = 'esc-inexistente' WHERE id_caso = 'm-2';
COMMIT;

-- Office and Practice Group of a Professional (docs/specs/pilot-fields.md §3): prof-2's current office and legal group, and
-- a history row of prof-6 pointing at an office that doesn't exist.
UPDATE ldesk.cad_profissional SET id_escritorio = 'esc-rj', id_grupojuridico = 'gj-1' WHERE id_profissional = 'prof-2';
UPDATE ldesk.cad_resumohistorico SET id_escritorio = 'esc-inexistente' WHERE id_resumohistorico = 'rh-6c';
-- Work Groups (LDESK.CAD_GRUPOTS 01:5625-5690 and CAD_GRUPOTSPROFISSIONAL 01:6115-6129, without tablespaces). gts-1: a
-- time-entries group with two leaders, two members, a member of unknown type (X) and one whose Professional doesn't exist.
-- gts-2: an agenda-only group whose member rights LegalDesk 12 applied to time anyway (the ADR-0043 fix). gts-3: only the
-- flags no LegalDesk 12 code reads (opportunities, legal matters). gtsp-1 has its creation date (kept in the history row; every membership starts on the floor).
CREATE TABLE ldesk.cad_grupots (
  id_grupots VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(100) NOT NULL,
  resp_inclui VARCHAR2(1) DEFAULT 'S' NOT NULL, resp_altera VARCHAR2(1) DEFAULT 'S' NOT NULL, resp_exclui VARCHAR2(1) DEFAULT 'S' NOT NULL,
  resp_visual VARCHAR2(1) DEFAULT 'S' NOT NULL, grupo_inclui VARCHAR2(1) DEFAULT 'S' NOT NULL, grupo_altera VARCHAR2(1) DEFAULT 'S' NOT NULL,
  grupo_exclui VARCHAR2(1) DEFAULT 'S' NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50), codigo VARCHAR2(50),
  grupo_timesheet VARCHAR2(1) DEFAULT 'S' NOT NULL, grupo_despesa VARCHAR2(1) DEFAULT 'S' NOT NULL, grupo_agenda VARCHAR2(1) DEFAULT 'S' NOT NULL,
  grupo_oportunidades VARCHAR2(1) DEFAULT 'S' NOT NULL, grupo_agend_ferias VARCHAR2(1) DEFAULT 'N' NOT NULL,
  assunto_juridico VARCHAR2(1) DEFAULT 'S' NOT NULL, rh VARCHAR2(1) DEFAULT 'N' NOT NULL, controle_prazo VARCHAR2(1) DEFAULT 'N' NOT NULL,
  equipe_juridica VARCHAR2(1) DEFAULT 'N' NOT NULL);
CREATE TABLE ldesk.cad_grupotsprofissional (
  id_grupotsprof VARCHAR2(50) NOT NULL PRIMARY KEY, id_grupots VARCHAR2(50) NOT NULL, id_profissional VARCHAR2(50) NOT NULL,
  id_licenca INTEGER DEFAULT 1 NOT NULL, tipo VARCHAR2(1) NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50), codigo VARCHAR2(50));
INSERT INTO ldesk.cad_grupots (id_grupots, nome, resp_altera, resp_exclui, grupo_exclui, codigo) VALUES ('gts-1', 'Contencioso Fictício', 'N', 'N', 'N', 'G1');
INSERT INTO ldesk.cad_grupots (id_grupots, nome, grupo_timesheet, grupo_despesa, grupo_oportunidades, assunto_juridico, codigo) VALUES ('gts-2', 'Agenda Sócios Fictícia', 'N', 'N', 'N', 'N', 'G2');
INSERT INTO ldesk.cad_grupots (id_grupots, nome, grupo_inclui, grupo_altera, grupo_exclui, grupo_timesheet, grupo_despesa, grupo_agenda, codigo)
  VALUES ('gts-3', 'Oportunidades Fictícias', 'N', 'N', 'N', 'N', 'N', 'N', 'G3');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo, data_inclusao) VALUES ('gtsp-1', 'gts-1', 'prof-1', 'R', TIMESTAMP '2021-03-15 10:00:00 -03:00');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-2', 'gts-1', 'prof-2', 'I');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-3', 'gts-1', 'prof-6', 'R');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-4', 'gts-1', 'prof-3', 'X');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-5', 'gts-1', 'prof-99', 'I');
-- prof-6 also as a Member of gts-1: Leader and Member at once, so the other Leaders (prof-1) review his time.
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-11', 'gts-1', 'prof-6', 'I');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-6', 'gts-2', 'prof-1', 'R');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-7', 'gts-2', 'prof-2', 'I');
-- gts-4: an expenses-only group with rights over members (LegalDesk 12 applied them to time too), with prof-6 as Member and
-- Leader (two memberships) and prof-2 twice as Member (one membership, a warning).
INSERT INTO ldesk.cad_grupots (id_grupots, nome, grupo_timesheet, grupo_agenda, codigo) VALUES ('gts-4', 'Despesas Fictícias', 'N', 'N', 'G4');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo, data_inclusao) VALUES ('gtsp-8', 'gts-4', 'prof-6', 'I', TIMESTAMP '2022-05-02 09:00:00 -03:00');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo, data_inclusao) VALUES ('gtsp-9', 'gts-4', 'prof-6', 'R', TIMESTAMP '2023-01-09 09:00:00 -03:00');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-10', 'gts-4', 'prof-2', 'I');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-12', 'gts-4', 'prof-2', 'I');
-- gts-5: prof-1 and prof-2 each Leader and Member of a time-entries group: they approve each other (a warning, kept).
INSERT INTO ldesk.cad_grupots (id_grupots, nome, resp_altera, codigo) VALUES ('gts-5', 'Revisão Mútua Fictícia', 'N', 'G5');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-13', 'gts-5', 'prof-1', 'R');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-14', 'gts-5', 'prof-1', 'I');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-15', 'gts-5', 'prof-2', 'R');
INSERT INTO ldesk.cad_grupotsprofissional (id_grupotsprof, id_grupots, id_profissional, tipo) VALUES ('gtsp-16', 'gts-5', 'prof-2', 'I');
COMMIT;

-- SISJURI v11 rate tables, Matter tariffs and hourly-rate exceptions (docs/specs/rates-and-valuation.md, "Pre-load" and
-- "Valuation Parity Run"). Column names as SISJURI's code reads them (docs/legacy/rate-exceptions-research.md §1-2, the DDL is
-- not in the sources, so types are synthetic). Keys are SISJURI codes: client 103 / matter 0001 is m-12, 100 / 0002 is m-2,
-- 101 / 0001 is m-6; Professionals CFO (prof-6, ADV from 2023) and AFA (prof-1, SOC); Categories SOC, ADV, EST.
CREATE USER rcr IDENTIFIED BY "local-dev-only" QUOTA UNLIMITED ON users;
GRANT CREATE SESSION, CREATE TABLE TO rcr;
CREATE TABLE rcr.tabhonor (tabela VARCHAR2(4) NOT NULL PRIMARY KEY, moeda VARCHAR2(3) NOT NULL, observacao VARCHAR2(200), status VARCHAR2(1));
CREATE TABLE rcr.honorario_anomes (ano_mes VARCHAR2(7) NOT NULL, tabela VARCHAR2(4) NOT NULL, categ_advg VARCHAR2(10) NOT NULL,
  valor_hora NUMBER, moeda VARCHAR2(3), PRIMARY KEY (ano_mes, tabela, categ_advg));
CREATE TABLE rcr.dethonor_anomes (ano_mes VARCHAR2(7) NOT NULL, dthctabela VARCHAR2(4) NOT NULL, dthccodadvg VARCHAR2(10) NOT NULL,
  dthccategoria VARCHAR2(10), dthnvalor NUMBER, dthcmoeda VARCHAR2(3), PRIMARY KEY (ano_mes, dthctabela, dthccodadvg));
CREATE TABLE rcr.pasta_anomes (ano_mes VARCHAR2(7) NOT NULL, cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL,
  tabela VARCHAR2(4), tpvalorhora VARCHAR2(1), valor_hora NUMBER, PRIMARY KEY (ano_mes, cod_cliente, pasta));
CREATE TABLE rcr.time_sheet (numero NUMBER NOT NULL PRIMARY KEY, cod_cliente VARCHAR2(10), pasta VARCHAR2(10), cod_advg VARCHAR2(10),
  ano_mes VARCHAR2(7), tempo_fatu NUMBER, valor NUMBER, moeda_tabh VARCHAR2(3), situacao VARCHAR2(1));
CREATE TABLE ssjr.cad_exchoncateg_hist (cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL, categoria VARCHAR2(10) NOT NULL,
  regra VARCHAR2(1), valor NUMBER, ano_mes VARCHAR2(7) NOT NULL, anomes_fim VARCHAR2(7));
CREATE TABLE ssjr.cad_exchonprof_hist (cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL, cod_advg VARCHAR2(10) NOT NULL,
  categoria VARCHAR2(10), cumulativo VARCHAR2(1), regra VARCHAR2(1), valor NUMBER, ano_mes VARCHAR2(7) NOT NULL, anomes_fim VARCHAR2(7));

-- Tables: PAD (BRL) and USD1 (USD, with a month missing: rate-table-gap).
INSERT INTO rcr.tabhonor VALUES ('PAD', 'BRL', 'Tabela padrão fictícia', 'A');
INSERT INTO rcr.tabhonor VALUES ('USD1', 'USD', 'Tabela em dólar fictícia', 'A');
-- PAD's monthly snapshots in 2024: SOC 600, ADV 400, EST 150 until June; SOC 650, ADV 450, EST 160 from July.
INSERT INTO rcr.honorario_anomes (ano_mes, tabela, categ_advg, valor_hora, moeda)
  SELECT TO_CHAR(ADD_MONTHS(DATE '2024-01-01', m.n - 1), 'YYYY-MM'), 'PAD', c.cat,
         CASE WHEN m.n <= 6 THEN c.v1 ELSE c.v2 END, 'BRL'
  FROM (SELECT level AS n FROM dual CONNECT BY level <= 12) m,
       (SELECT 'SOC' cat, 600 v1, 650 v2 FROM dual UNION ALL SELECT 'ADV', 400, 450 FROM dual UNION ALL SELECT 'EST', 150, 160 FROM dual) c;
INSERT INTO rcr.honorario_anomes VALUES ('2024-01', 'USD1', 'ADV', 100, 'USD');
INSERT INTO rcr.honorario_anomes VALUES ('2024-03', 'USD1', 'ADV', 100, 'USD');
-- Professional rows in PAD: copies of the Category rate, except CFO's personal 420 from January to June 2024.
INSERT INTO rcr.dethonor_anomes (ano_mes, dthctabela, dthccodadvg, dthccategoria, dthnvalor, dthcmoeda)
  SELECT h.ano_mes, 'PAD', p.advg, p.cat, CASE WHEN p.advg = 'CFO' AND h.ano_mes <= '2024-06' THEN 420 ELSE h.valor_hora END, 'BRL'
  FROM rcr.honorario_anomes h
  JOIN (SELECT 'CFO' advg, 'ADV' cat FROM dual UNION ALL SELECT 'AFA', 'SOC' FROM dual) p ON p.cat = h.categ_advg
  WHERE h.tabela = 'PAD';
-- In March 2024 CFO's row was edited to SOC (and SOC's rate), while CFO stayed ADV: SISJURI valued March by the row (600), the
-- platform by the Professional Period (ADV 400): personal-rate-category-differs / valuation-personal-rate-category.
UPDATE rcr.dethonor_anomes SET dthccategoria = 'SOC', dthnvalor = 600 WHERE dthccodadvg = 'CFO' AND ano_mes = '2024-03';
-- Matter terms: m-12 on PAD all year; m-2 on PAD with a maximum hourly rate of 380; m-6 with a flat tariff and no amount.
INSERT INTO rcr.pasta_anomes (ano_mes, cod_cliente, pasta, tabela, tpvalorhora, valor_hora)
  SELECT TO_CHAR(ADD_MONTHS(DATE '2024-01-01', level - 1), 'YYYY-MM'), '103', '0001', 'PAD', NULL, NULL FROM dual CONNECT BY level <= 12;
INSERT INTO rcr.pasta_anomes (ano_mes, cod_cliente, pasta, tabela, tpvalorhora, valor_hora)
  SELECT TO_CHAR(ADD_MONTHS(DATE '2024-01-01', level - 1), 'YYYY-MM'), '100', '0002', 'PAD', 'L', 380 FROM dual CONNECT BY level <= 12;
INSERT INTO rcr.pasta_anomes VALUES ('2024-01', '101', '0001', 'PAD', 'F', NULL);
-- 100 / 0001 is both m-1 and m-5 in LegalDesk 12 (two Clients share code 100): the row can't be placed (rate-row-ambiguous-matter)
INSERT INTO rcr.pasta_anomes VALUES ('2024-01', '100', '0001', 'PAD', NULL, NULL);
-- m-7 (102 / 0001) on USD1 in June 2023, a month the table has no rates yet: ts-3 there is valued by SISJURI, not here (valuation-no-rate).
INSERT INTO rcr.pasta_anomes VALUES ('2023-06', '102', '0001', 'USD1', NULL, NULL);
-- Exceptions on m-12: ADV −10% from October; CFO +20 stacked in November, overlapping a CFO +5% replace in November and
-- December (overlapping-legacy-rules: SISJURI takes MAX of each column, so November is V 20 S and December P 5 N).
-- On m-2: AFA rule C printing EST (Categoria Nova), open-ended.
INSERT INTO ssjr.cad_exchoncateg_hist VALUES ('103', '0001', 'ADV', 'P', -10, '2024-10', NULL);
INSERT INTO ssjr.cad_exchonprof_hist VALUES ('103', '0001', 'CFO', 'ADV', 'S', 'V', 20, '2024-11', '2024-11');
INSERT INTO ssjr.cad_exchonprof_hist VALUES ('103', '0001', 'CFO', 'ADV', 'N', 'P', 5, '2024-11', '2024-12');
INSERT INTO ssjr.cad_exchonprof_hist VALUES ('100', '0002', 'AFA', 'EST', NULL, 'C', NULL, '2024-01', NULL);
-- Two open-ended ADV exceptions on m-2, the second from June: January to May +10, June on +30 (MAX), only the last one open.
INSERT INTO ssjr.cad_exchoncateg_hist VALUES ('100', '0002', 'ADV', 'V', 10, '2024-01', NULL);
INSERT INTO ssjr.cad_exchoncateg_hist VALUES ('100', '0002', 'ADV', 'V', 30, '2024-06', NULL);
-- CFO on m-2: fixed 450 open from January 2020, and a closed fixed 500 from March 2020 to December 2030 (ending after today):
-- SISJURI values January and February 2020 at 450, March 2020 to December 2030 at 500 (MAX), and 450 again from 2031.
INSERT INTO ssjr.cad_exchonprof_hist VALUES ('100', '0002', 'CFO', 'ADV', 'N', 'F', 450, '2020-01', NULL);
INSERT INTO ssjr.cad_exchonprof_hist VALUES ('100', '0002', 'CFO', 'ADV', 'N', 'F', 500, '2020-03', '2030-12');

-- The bulk entries (m-12, CFO, 30 minutes) as SISJURI valued them: CFO 420 (personal) to June, ADV 450 July to September,
-- 405 in October (−10%), 425 in November (405 + 20), 472.5 in December (450 × 1.05, replace). LegalDesk 12 keeps the rate
-- (VALOR_HORA) and the SISJURI number (CODIGO); SISJURI keeps the value (TEMPO_FATU in 10-minute units, VALOR unrounded).
UPDATE ldesk.fat_timesheet SET codigo = TO_CHAR(100000 + TO_NUMBER(SUBSTR(id_timesheet, 9))),
  id_moedatabh = 'BRL',
  valor_hora = CASE
    WHEN TO_CHAR(data, 'YYYY-MM') = '2024-03' THEN 600
    WHEN TO_CHAR(data, 'YYYY-MM') <= '2024-06' THEN 420
    WHEN TO_CHAR(data, 'YYYY-MM') <= '2024-09' THEN 450
    WHEN TO_CHAR(data, 'YYYY-MM') = '2024-10' THEN 405
    WHEN TO_CHAR(data, 'YYYY-MM') = '2024-11' THEN 425
    ELSE 472.5 END
  WHERE id_timesheet LIKE 'ts-bulk-%';
INSERT INTO rcr.time_sheet (numero, cod_cliente, pasta, cod_advg, ano_mes, tempo_fatu, valor, moeda_tabh, situacao)
  SELECT TO_NUMBER(codigo), '103', '0001', 'CFO', TO_CHAR(data, 'YYYY-MM'), 3, valor_hora * 3 / 6, 'BRL', 'N'
  FROM ldesk.fat_timesheet WHERE id_timesheet LIKE 'ts-bulk-%';
-- Three deliberate differences for the Parity Run: ts-bulk-0001 valued 0 by SISJURI (legacy-zero), ts-bulk-0002 never revalued
-- after a table change (differs, flagged), ts-bulk-0003 billed at an old rate (billed-kept).
UPDATE ldesk.fat_timesheet SET valor_hora = 0 WHERE id_timesheet = 'ts-bulk-0001';
UPDATE rcr.time_sheet SET valor = 0 WHERE numero = 100001;
UPDATE ldesk.fat_timesheet SET valor_hora = 399 WHERE id_timesheet = 'ts-bulk-0002';
UPDATE rcr.time_sheet SET valor = 199.5 WHERE numero = 100002;
UPDATE ldesk.fat_timesheet SET valor_hora = 380, situacao = 'F' WHERE id_timesheet = 'ts-bulk-0003';
UPDATE rcr.time_sheet SET valor = 190, situacao = 'F' WHERE numero = 100003;
-- ts-bulk-0004 stored with less than a cent more, 210.006, a different cent (valuation-rounding), ts-bulk-0005 stored in another
-- currency (valuation-currency), ts-3 (written off) valued 100 an hour by SISJURI (valuation-no-rate). No comment line here ends
-- with a semicolon: SQL*Plus would take it as the end of a statement. ts-3's number is outside the bulk's 100001-101005 (it was
-- 100900, ts-bulk-0900's too: which entry got SISJURI's value depended on the order the entries were read, a flaky test)
UPDATE rcr.time_sheet SET valor = valor + 0.006 WHERE numero = 100004;
UPDATE rcr.time_sheet SET moeda_tabh = 'USD' WHERE numero = 100005;
UPDATE ldesk.fat_timesheet SET codigo = '200900', valor_hora = 100, id_moedatabh = 'USD' WHERE id_timesheet = 'ts-3';
INSERT INTO rcr.time_sheet (numero, cod_cliente, pasta, cod_advg, ano_mes, tempo_fatu, valor, moeda_tabh, situacao)
  VALUES (200900, '102', '0001', 'MFS', '2023-06', 4.55, 75.8333333333, 'USD', 'W');
GRANT SELECT ON rcr.tabhonor TO ldesk;
-- BillingCurrenciesPreloadTests gives a table a currency with no ISO code (PX) and puts it back (as the tests that update rcr.pasta)
GRANT UPDATE ON rcr.tabhonor TO ldesk;
GRANT SELECT ON rcr.honorario_anomes TO ldesk;
GRANT SELECT ON rcr.dethonor_anomes TO ldesk;
GRANT SELECT ON rcr.pasta_anomes TO ldesk;
GRANT SELECT ON rcr.time_sheet TO ldesk;
GRANT SELECT ON ssjr.cad_exchoncateg_hist TO ldesk;
GRANT SELECT ON ssjr.cad_exchonprof_hist TO ldesk;

-- A Matter's other reviewers (docs/specs/time-review-by-matter.md §6): on m-1, prof-2 held twice (licences), its Responsible
-- Partner repeated (skipped), a Professional that doesn't exist (a Data Issue); on m-2, prof-6.
CREATE TABLE ldesk.cad_caso_revisores (
  id_caso_revisor VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_caso VARCHAR2(50) NOT NULL,
  id_profissional VARCHAR2(50) NOT NULL, data_inclusao TIMESTAMP WITH TIME ZONE, usuario_inclusao VARCHAR2(50),
  data_alteracao TIMESTAMP WITH TIME ZONE, usuario_alteracao VARCHAR2(50), codigo VARCHAR2(50),
  tipo_revisor VARCHAR2(1), tipo_revisao VARCHAR2(1), ordem_revisao VARCHAR2(50));
INSERT INTO ldesk.cad_caso_revisores (id_caso_revisor, id_caso, id_profissional, ordem_revisao) VALUES ('rev-1', 'm-1', 'prof-2', '2');
INSERT INTO ldesk.cad_caso_revisores (id_caso_revisor, id_licenca, id_caso, id_profissional, ordem_revisao) VALUES ('rev-2', 2, 'm-1', 'prof-2', '3');
INSERT INTO ldesk.cad_caso_revisores (id_caso_revisor, id_caso, id_profissional, ordem_revisao) VALUES ('rev-3', 'm-1', 'prof-1', '1');
INSERT INTO ldesk.cad_caso_revisores (id_caso_revisor, id_caso, id_profissional, ordem_revisao) VALUES ('rev-4', 'm-1', 'prof-sumido', '10');
INSERT INTO ldesk.cad_caso_revisores (id_caso_revisor, id_caso, id_profissional) VALUES ('rev-5', 'm-2', 'prof-6');
COMMIT;

-- Billing rules and pre-bills (docs/specs/billing-arrangements.md §8, docs/specs/prebill-emission.md §6). Table shapes from
-- "BackOffice LegalDesk 01 - Estrutura Dados.sql" (CAD_REGRA_FATURAMENTO and children, CAD_TIPOHONORARIOS, FAT_PREFATURA_BKO) and
-- "Instalação LegalDesk 01 - Estrutura Dados.sql" (FAT_PREFATURA), only the columns the Pre-load reads plus a few, without
-- tablespaces or foreign keys. Invented names and amounts.
-- r-consult bills m-1 and m-4 (fees, and services); r-recente, created later, also claims m-4 (coverage-conflict: it wins).
-- r-maria bills m-6 and m-9 with expenses, paid in thirds by Maria, the holding and Exemplo; m-2, m-3, m-5 ... are in no rule
-- (arrangement-created). ts-5 sits on pre-bill 7001, still in review (R): it migrates Unbilled (on-open-legacy-prebill).
-- Draft invoice bko-2 was sent to the Client and not invoiced (ME): it blocks the Cutover (open-legacy-draft-invoice).
CREATE TABLE ldesk.cad_tipohonorarios (
  id_tipohonorario VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca NUMBER DEFAULT 1 NOT NULL, codigo VARCHAR2(50), descricao VARCHAR2(100),
  hora VARCHAR2(1) DEFAULT 'S' NOT NULL, fixo VARCHAR2(1) DEFAULT 'N' NOT NULL, ncobrar VARCHAR2(1) DEFAULT 'N' NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL);
CREATE TABLE ldesk.cad_regra_faturamento (
  id_regra_faturamento VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, nome VARCHAR2(200) NOT NULL,
  id_cliente VARCHAR2(50) NOT NULL, id_profissional_resp VARCHAR2(50), id_escritorio VARCHAR2(50), id_moeda VARCHAR2(50),
  id_tipohonorario VARCHAR2(50) NOT NULL, data_criacao TIMESTAMP WITH TIME ZONE, cobrar_despesa VARCHAR2(1) DEFAULT 'N' NOT NULL,
  cobrar_tabelado VARCHAR2(1) DEFAULT 'N' NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL, descritivo VARCHAR2(2000), observacao VARCHAR2(4000),
  perc_desc_padrao NUMBER(17,7) DEFAULT 0, requer_aprovacao_parcelas VARCHAR2(1), minuta_obrigatoria VARCHAR2(1), codigo VARCHAR2(50),
  encerramento_cobranca_hon VARCHAR2(1) DEFAULT 'N' NOT NULL, encerramento_cobranca_desp VARCHAR2(1) DEFAULT 'N' NOT NULL,
  encerramento_cobranca_tab VARCHAR2(1) DEFAULT 'N' NOT NULL);
CREATE TABLE ldesk.cad_regra_faturamento_caso (
  id_regra_faturamento_casos VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_regra_faturamento VARCHAR2(50) NOT NULL,
  id_cliente VARCHAR2(50) NOT NULL, id_caso VARCHAR2(50) NOT NULL, perc_desc_padrao NUMBER(17,7) DEFAULT 0, codigo VARCHAR2(50));
CREATE TABLE ldesk.cad_regra_faturamento_pagador (
  id_regra_faturamento_pag VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_regra_faturamento VARCHAR2(50) NOT NULL,
  id_pagador VARCHAR2(50) NOT NULL, perc_divisao NUMBER(17,7) NOT NULL, envia_fatura_email VARCHAR2(1) DEFAULT 'N', codigo VARCHAR2(50),
  desconto_padrao NUMBER(5,2), id_moeda VARCHAR2(50), id_idiomarelatorio VARCHAR2(50), id_idiomacarta VARCHAR2(50));
-- Currencies and languages as BackOffice keeps them (ids, with their ISO code: "BackOffice LegalDesk 04 - Dados Oficiais.sql").
-- CAD_MOEDA has LegalDesk 12's shape ("Instalação LegalDesk 01 - Estrutura Dados.sql"), read by the Indicators Pre-load; 06 adds its rows.
CREATE TABLE ldesk.cad_moeda (id_moeda VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, sigla VARCHAR2(10) NOT NULL,
  descricao VARCHAR2(100) NOT NULL, tipo VARCHAR2(1) NOT NULL, periodicidade VARCHAR2(1) NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL,
  codigo VARCHAR2(50), iso VARCHAR2(3));
CREATE TABLE ldesk.cad_idioma (id_idioma VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, sigla VARCHAR2(10) NOT NULL, iso VARCHAR2(5));
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, codigo, iso) VALUES ('BRL', 'R$', 'Real', 'M', 'D', 'BRL', 'BRL');
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, codigo, iso) VALUES ('USD', 'US$', 'Dólar americano', 'M', 'D', 'USD', 'USD');
INSERT INTO ldesk.cad_idioma (id_idioma, sigla, iso) VALUES ('id-pt', 'P', 'pt-BR');
INSERT INTO ldesk.cad_idioma (id_idioma, sigla, iso) VALUES ('id-en', 'I', 'en-US');
INSERT INTO ldesk.cad_idioma (id_idioma, sigla, iso) VALUES ('id-de', 'A', 'de-DE');
CREATE TABLE ldesk.fat_prefatura (
  id_prefatura VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, codigo NUMBER, situacao VARCHAR2(2) NOT NULL,
  id_cliente VARCHAR2(50), data_inclusao TIMESTAMP WITH TIME ZONE);
CREATE TABLE ldesk.fat_prefatura_bko (
  id_prefat_bko VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_regra_faturamento VARCHAR2(50) NOT NULL,
  id_rev_atual VARCHAR2(50), status_prefatura VARCHAR2(2) NOT NULL, versao_lock NUMBER(19,0) DEFAULT 0 NOT NULL,
  data_inclusao TIMESTAMP WITH TIME ZONE NOT NULL, usuario_inclusao VARCHAR2(50) NOT NULL);
INSERT INTO ldesk.cad_tipohonorarios (id_tipohonorario, codigo, descricao) VALUES ('th-hora', '001', 'Hora');
INSERT INTO ldesk.cad_tipohonorarios (id_tipohonorario, codigo, descricao, hora, fixo) VALUES ('th-fixo', '003', 'Fixo parcelado', 'N', 'S');
INSERT INTO ldesk.cad_regra_faturamento (id_regra_faturamento, nome, id_cliente, id_moeda, id_tipohonorario, data_criacao, cobrar_tabelado, descritivo)
  VALUES ('r-consult', 'Consultoria Exemplo', 'c-acme-01', 'BRL', 'th-hora', TIMESTAMP '2023-01-10 09:00:00 -03:00', 'S', 'Honorários de consultoria fictícia');
INSERT INTO ldesk.cad_regra_faturamento (id_regra_faturamento, nome, id_cliente, id_moeda, id_tipohonorario, data_criacao)
  VALUES ('r-recente', 'Trabalhista Exemplo', 'c-acme-01', 'BRL', 'th-fixo', TIMESTAMP '2025-06-01 09:00:00 -03:00');
INSERT INTO ldesk.cad_regra_faturamento (id_regra_faturamento, nome, id_cliente, id_moeda, id_tipohonorario, data_criacao, cobrar_despesa)
  VALUES ('r-maria', 'Família Fictícia', 'c-maria', 'BRL', 'th-hora', TIMESTAMP '2021-04-02 09:00:00 -03:00', 'S');
-- r-consult's fee billing was stopped in the BackOffice (BA §4.4).
UPDATE ldesk.cad_regra_faturamento SET encerramento_cobranca_hon = 'S' WHERE id_regra_faturamento = 'r-consult';
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-1', 'r-consult', 'c-acme-01', 'm-1');
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-2', 'r-consult', 'c-acme-01', 'm-4');
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-3', 'r-recente', 'c-acme-01', 'm-4');
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-4', 'r-maria', 'c-maria', 'm-6');
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-5', 'r-maria', 'c-maria', 'm-9');
-- Payors' suggested values (billing-arrangements §8), never applied by LegalDesk 12 and so not migrated: the holding's 20%
-- (payor-suggested-discount-not-applied), its dollars and English invoice and Exemplo's German cover letter
-- (payor-suggested-terms-not-applied); Maria's 0 and BRL, and Portuguese, say nothing.
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao, desconto_padrao, id_moeda)
  VALUES ('rp-1', 'r-maria', 'c-maria', 33.3333333, 0, 'BRL');
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao, desconto_padrao, id_moeda, id_idiomarelatorio, id_idiomacarta)
  VALUES ('rp-2', 'r-maria', 'c-holding', 33.3333333, 20, 'USD', 'id-en', 'id-pt');
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao, id_idiomacarta)
  VALUES ('rp-3', 'r-maria', 'c-acme-01', 33.3333334, 'id-de');
-- r-consult's only Payor is a Client that can't be migrated (still on a temporary code): left out, the Client pays 100%
-- (payor-not-migrated).
-- r-recente's shares add up to 90% (payor-shares-not-100).
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao) VALUES ('rp-4', 'r-consult', 'c-temp', 100);
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao) VALUES ('rp-5', 'r-recente', 'c-acme-01', 50);
INSERT INTO ldesk.cad_regra_faturamento_pagador (id_regra_faturamento_pag, id_regra_faturamento, id_pagador, perc_divisao) VALUES ('rp-6', 'r-recente', 'c-holding', 40);
-- An inactive rule over m-2: inactive rules never take coverage, so m-2 keeps its own arrangement (arrangement-created).
INSERT INTO ldesk.cad_regra_faturamento (id_regra_faturamento, nome, id_cliente, id_moeda, id_tipohonorario, data_criacao, ativo)
  VALUES ('r-inativa', 'Regra Antiga Exemplo', 'c-acme-01', 'BRL', 'th-hora', TIMESTAMP '2026-01-01 09:00:00 -03:00', 'N');
INSERT INTO ldesk.cad_regra_faturamento_caso (id_regra_faturamento_casos, id_regra_faturamento, id_cliente, id_caso) VALUES ('rc-6', 'r-inativa', 'c-acme-01', 'm-2');
INSERT INTO ldesk.fat_prefatura (id_prefatura, codigo, situacao, id_cliente) VALUES ('pf-1', 7001, 'R', 'c-acme-01');
INSERT INTO ldesk.fat_prefatura (id_prefatura, codigo, situacao, id_cliente) VALUES ('pf-2', 6990, 'FT', 'c-acme-01');
INSERT INTO ldesk.fat_prefatura (id_prefatura, codigo, situacao, id_cliente) VALUES ('pf-3', 6995, 'C', 'c-maria');
-- ts-9: Unbilled in LegalDesk 12 but on pre-bill 6990, already invoiced (FT): it stays locked (on-closed-legacy-prebill).
INSERT INTO ldesk.fat_timesheet (id_timesheet, id_caso, data, id_profissional_trab, id_profissional_rev, id_tipoatividade, hora_trabalhada, hora_revisada, hora_produtiva, descricao, situacao, id_prefatura, id_grupojuridico)
  VALUES ('ts-9', 'm-1', TIMESTAMP '2026-09-15 12:00:00 -03:00', 'prof-1', 'prof-1', 'act-1', 45, 45, 45, 'Parecer fictício já faturado', 'P', 'pf-2', 'g-1');
-- r-recente's fixed fee (prebill-emission §6.1). Billed when it has a pre-bill (LegalDesk 12's rule): 1 on pf-2 invoiced (C, billed);
-- 2 pending and approved; 3 marked P but on pf-2 invoiced (billed, a Data Issue); 4 marked C but on pf-1 still open (pending, a Data
-- Issue); 5 with no due date (taken from its reference end) and an amount in tenths of a cent (rounded).
-- rpar-1 and rpar-2 in the order LegalDesk 12 numbers them.
CREATE TABLE ldesk.cad_regra_faturamento_parcela (
  id_regra_faturamento_parc VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, id_regra_faturamento VARCHAR2(50) NOT NULL,
  id_tipo_fatura VARCHAR2(50), id_tipohonorario VARCHAR2(50), id_prefatura VARCHAR2(50), id_moeda_fatura VARCHAR2(50), id_moeda_fixo VARCHAR2(50),
  numero_parcela NUMBER(10,0), quantidade NUMBER(10,0), data_atualizacao TIMESTAMP WITH TIME ZONE, data_vencimento TIMESTAMP WITH TIME ZONE,
  data_ref_inicial TIMESTAMP WITH TIME ZONE, data_ref_final TIMESTAMP WITH TIME ZONE, valor_base NUMBER(17,7) DEFAULT 0,
  valor_atualizado NUMBER(17,7) DEFAULT 0, valor_cotacao NUMBER(17,7) DEFAULT 1, descricao VARCHAR2(200), instrucao_revisao VARCHAR2(200),
  situacao VARCHAR2(1) DEFAULT 'P' NOT NULL, revisado VARCHAR2(1) DEFAULT 'N' NOT NULL, codigo VARCHAR2(50));
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, id_prefatura, numero_parcela, quantidade, data_vencimento, data_ref_inicial, data_ref_final, valor_base, descricao, situacao, revisado)
  VALUES ('rpar-1', 'r-recente', 'pf-2', 1, 12, TIMESTAMP '2026-10-05 00:00:00 -03:00', TIMESTAMP '2026-09-01 00:00:00 -03:00', TIMESTAMP '2026-09-30 00:00:00 -03:00', 5000, 'Parcela 1/12', 'C', 'S');
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, numero_parcela, quantidade, data_vencimento, data_ref_inicial, data_ref_final, valor_base, descricao, situacao, revisado)
  VALUES ('rpar-2', 'r-recente', 2, 12, TIMESTAMP '2026-11-05 00:00:00 -03:00', TIMESTAMP '2026-10-01 00:00:00 -03:00', TIMESTAMP '2026-10-31 00:00:00 -03:00', 5000, 'Parcela 2/12', 'P', 'S');
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, id_prefatura, numero_parcela, data_vencimento, valor_base, situacao)
  VALUES ('rpar-3', 'r-recente', 'pf-2', 3, TIMESTAMP '2026-12-05 00:00:00 -03:00', 5000, 'P');
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, id_prefatura, numero_parcela, data_vencimento, valor_base, situacao)
  VALUES ('rpar-4', 'r-recente', 'pf-1', 4, TIMESTAMP '2027-01-05 00:00:00 -03:00', 5000, 'C');
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, numero_parcela, data_ref_inicial, data_ref_final, valor_base, situacao)
  VALUES ('rpar-5', 'r-recente', 5, TIMESTAMP '2027-01-01 00:00:00 -03:00', TIMESTAMP '2027-01-31 00:00:00 -03:00', 1234.5678, 'P');
-- rpar-6: on pf-3, canceled (pending, no invoice), with no base amount and a negative adjusted one (both Data Issues).
INSERT INTO ldesk.cad_regra_faturamento_parcela (id_regra_faturamento_parc, id_regra_faturamento, id_prefatura, numero_parcela, data_vencimento, valor_base, valor_atualizado, situacao)
  VALUES ('rpar-6', 'r-recente', 'pf-3', 6, TIMESTAMP '2027-02-05 00:00:00 -03:00', 0, -10, 'P');
INSERT INTO ldesk.fat_prefatura_bko (id_prefat_bko, id_regra_faturamento, status_prefatura, data_inclusao, usuario_inclusao)
  VALUES ('bko-1', 'r-consult', 'FT', TIMESTAMP '2026-09-30 10:00:00 -03:00', 'faturista.ficticio');
INSERT INTO ldesk.fat_prefatura_bko (id_prefat_bko, id_regra_faturamento, status_prefatura, data_inclusao, usuario_inclusao)
  VALUES ('bko-2', 'r-maria', 'ME', TIMESTAMP '2026-10-31 10:00:00 -03:00', 'faturista.ficticio');
COMMIT;
