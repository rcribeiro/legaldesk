-- SYNTHETIC SISJURI v11 fixed-fee instalments and fixed-fee preferences for the Billing Pre-load (docs/specs/prebill-emission.md
-- §6.1.1). Table shapes from BCSCadastro/DMs/CasoDM.dfm:985-1025 (FAT_CONDVENCIMENTOS), PreferenciaCadDM.dfm (CAD_PREFERENCIA,
-- CAD_PREFEXCECAO) and OBJ:470-486, 15111-15185 (the invoice and draft links), reduced to the columns the steps read. Every value
-- below is invented. Never put real customer data in this file. Runs after 02-rcr-arrangements-synthetic.sql (RCR.PASTA, Casos of
-- clients 100, 102 and 103). The rows only apply where SISJURI was the back-office: the tests switch LD_BACKOFFICE to S.
ALTER SESSION SET CONTAINER = FREEPDB1;

-- The Caso's fixed-fee currency (CasoCondicoesTipoFatFA: MOEDACOND).
ALTER TABLE rcr.pasta ADD (moedacond VARCHAR2(3));
UPDATE rcr.pasta SET moedacond = 'BRL' WHERE cod_cliente = 102 AND pasta = 1; -- its arrangement bills in USD: instalment-currency-differs

CREATE TABLE ssjr.cad_preferencia (
  id_preferencia NUMBER(10) NOT NULL PRIMARY KEY, nome VARCHAR2(50) NOT NULL, descricao VARCHAR2(200), tipo VARCHAR2(1), valor VARCHAR2(200),
  sistema VARCHAR2(20), modulo VARCHAR2(20), excecao VARCHAR2(1), excecao_codigo1 VARCHAR2(50), excecao_codigo2 VARCHAR2(50));
CREATE TABLE ssjr.cad_prefexcecao (
  id_prefexcecao NUMBER(10) NOT NULL PRIMARY KEY, id_preferencia NUMBER(10) NOT NULL, codigo1 VARCHAR2(50), codigo2 VARCHAR2(50), valor VARCHAR2(50));

-- Time in a fixed fee's period is not linked; 5 days ahead nationally, 10 abroad; client 103 bills national instalments 3 days ahead,
-- client 102 foreign ones 15 days ahead; client 999 exists only in SISJURI (client-lead-days-not-migrated).
INSERT INTO ssjr.cad_preferencia (id_preferencia, nome, descricao, tipo, valor, sistema, modulo, excecao) VALUES (901, 'VINCTSFATFIXO', 'Vincular time sheets à fatura do fixo', 'B', 'N', 'BCS', 'FAT', 'N');
INSERT INTO ssjr.cad_preferencia (id_preferencia, nome, descricao, tipo, valor, sistema, modulo, excecao, excecao_codigo1) VALUES (902, 'SUGVENCNAC', 'Dias de antecedência do vencimento (nacional)', 'N', '5', 'BCS', 'FAT', 'S', 'COD_CLIENTE');
INSERT INTO ssjr.cad_preferencia (id_preferencia, nome, descricao, tipo, valor, sistema, modulo, excecao, excecao_codigo1) VALUES (903, 'SUGVENCINTER', 'Dias de antecedência do vencimento (internacional)', 'N', '10', 'BCS', 'FAT', 'S', 'COD_CLIENTE');
INSERT INTO ssjr.cad_prefexcecao (id_prefexcecao, id_preferencia, codigo1, valor) VALUES (1, 902, '103', '3');
INSERT INTO ssjr.cad_prefexcecao (id_prefexcecao, id_preferencia, codigo1, valor) VALUES (2, 903, '102', '15');
INSERT INTO ssjr.cad_prefexcecao (id_prefexcecao, id_preferencia, codigo1, valor) VALUES (3, 902, '999', '2');

CREATE TABLE ssjr.fat_condvencimentos (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, sequencia NUMBER(5) NOT NULL, valorbase NUMBER(17,7), valoratualizado NUMBER(17,7),
  dataatualizacao DATE, datavencimento DATE, datainicial DATE, datafinal DATE, descricao VARCHAR2(200), exito VARCHAR2(1) DEFAULT 'N', tipo_fatura VARCHAR2(1),
  situacao VARCHAR2(1) DEFAULT 'N', aprovado VARCHAR2(1) DEFAULT 'N', instrucoes_revisor VARCHAR2(2000), fatura NUMBER, orgncodig NUMBER, woncodigo NUMBER,
  CONSTRAINT fat_condvencimentos_pk PRIMARY KEY (cod_cliente, pasta, sequencia));
CREATE TABLE ssjr.condvencimentos_fatura (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, sequencia NUMBER(5) NOT NULL, cod_endereco NUMBER, fatura NUMBER, orgncodig NUMBER,
  situacao VARCHAR2(1), valida VARCHAR2(1) DEFAULT 'S', percentual NUMBER(9,6));
CREATE TABLE ssjr.condvencimentos_minuta (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, sequencia NUMBER(5) NOT NULL, cod_endereco NUMBER, minuta NUMBER, orgncodig NUMBER,
  situacao VARCHAR2(1), valida VARCHAR2(1) DEFAULT 'S', conferencia VARCHAR2(1) DEFAULT 'N', percentual NUMBER(9,6));
CREATE TABLE rcr.faturaminuta (
  orgncodig NUMBER NOT NULL, numero NUMBER NOT NULL, situacao VARCHAR2(1) NOT NULL, conferencia VARCHAR2(1) DEFAULT 'N',
  CONSTRAINT faturaminuta_pk PRIMARY KEY (orgncodig, numero));

-- The group of client 103 (Casos 1, 2, 3; one arrangement): one row per situation, numbered there by due date.
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao, aprovado, descricao)
  VALUES (103, 1, 1, 5000, 5000, DATE '2026-12-10', DATE '2026-11-01', DATE '2026-11-30', 'N', 'S', 'Honorários mensais fictícios');
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao)
  VALUES (103, 1, 2, 5000, 5000, DATE '2027-01-10', DATE '2026-12-01', DATE '2026-12-31', 'N'); -- on a Draft Invoice still open
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao, fatura, orgncodig)
  VALUES (103, 1, 3, 5000, 5000, DATE '2026-11-10', DATE '2026-10-01', DATE '2026-10-31', 'F', 4001, 1); -- two Payor invoices
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (103, 2, 1, 2000, DATE '2026-10-10', DATE '2026-09-01', DATE '2026-09-30', 'F'); -- billed, no invoice
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao, woncodigo)
  VALUES (103, 3, 1, 1500, DATE '2026-09-10', DATE '2026-08-01', DATE '2026-08-31', 'W', 77);
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (103, 3, 2, 1500, DATE '2026-08-10', DATE '2026-07-01', DATE '2026-07-31', 'X');
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, exito, situacao)
  VALUES (103, 1, 4, 30000, DATE '2027-06-30', 'S', 'N'); -- a success-fee condition: milestone 3
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual) VALUES (103, 1, 3, 5, 4001, 1, 'F', 'S', 60);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual) VALUES (103, 1, 3, 2, 4002, 1, 'F', 'S', 40);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual) VALUES (103, 1, 3, 2, 3999, 1, 'C', 'N', 40); -- superseded
INSERT INTO rcr.faturaminuta (orgncodig, numero, situacao, conferencia) VALUES (1, 812, 'A', 'N');
INSERT INTO ssjr.condvencimentos_minuta (cod_cliente, pasta, sequencia, cod_endereco, minuta, orgncodig, situacao, valida) VALUES (103, 1, 2, 5, 812, 1, 'N', 'S');

-- Client 102, Caso 1 (m-7, its own arrangement in USD): a value with a third decimal and no due date; one from before any coverage.
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datainicial, datafinal, situacao)
  VALUES (102, 1, 1, 1234.567, DATE '2027-02-01', DATE '2027-02-28', 'N');
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (102, 1, 2, 800, DATE '2017-02-10', DATE '2017-01-01', DATE '2017-01-31', 'N');

-- Client 100, Caso 99: no LegalDesk 12 Matter (a Problem: the row stays in the Legacy Archive).
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, situacao) VALUES (100, 99, 1, 700, DATE '2026-12-05', 'N');

GRANT SELECT ON ssjr.cad_preferencia TO ldesk;
GRANT SELECT ON ssjr.cad_prefexcecao TO ldesk;
GRANT SELECT ON ssjr.fat_condvencimentos TO ldesk;
GRANT UPDATE ON ssjr.fat_condvencimentos TO ldesk; -- SisjuriInstalmentsPreloadTests turns a row into a success fee (gone as an instalment) and back
GRANT SELECT ON ssjr.condvencimentos_fatura TO ldesk;
GRANT SELECT ON ssjr.condvencimentos_minuta TO ldesk;
GRANT SELECT ON rcr.faturaminuta TO ldesk;
COMMIT;
