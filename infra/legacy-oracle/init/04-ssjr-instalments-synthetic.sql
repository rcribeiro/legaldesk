-- SYNTHETIC SISJURI v11 fixed-fee instalments for the Billing Pre-load (docs/specs/prebill-emission.md §6.1.1). Table shapes from
-- BCSCadastro/DMs/CasoDM.dfm:985-1025 (FAT_CONDVENCIMENTOS) and the invoice and draft links in OBJ:470-486 and 15111-15185, reduced
-- to the columns the steps read. Every value below is invented. Never put real customer data in this file. Runs after 02-rcr-arrangements-synthetic.sql (RCR.PASTA, Casos of
-- clients 100, 102 and 103). The rows only apply where SISJURI was the back-office: the tests switch LD_BACKOFFICE to S.
ALTER SESSION SET CONTAINER = FREEPDB1;

-- The Caso's fixed-fee currency (CasoCondicoesTipoFatFA: MOEDACOND).
ALTER TABLE rcr.pasta ADD (moedacond VARCHAR2(3));
-- its arrangement bills in USD: instalment-currency-differs
UPDATE rcr.pasta SET moedacond = 'BRL' WHERE cod_cliente = 102 AND pasta = 1;
-- The flags without which SISJURI never offers a pending instalment (OBJ:457-462; TPCOBFIXO is in 02): Caso 1 of client 102 has its
-- fees closed (and isn't fixed): instalment-not-offered-in-legacy on its pending rows.
ALTER TABLE rcr.pasta ADD (enc_honor VARCHAR2(1) DEFAULT 'N', pascsituacaocadastro VARCHAR2(1) DEFAULT 'D', conferencia VARCHAR2(1) DEFAULT 'N');
UPDATE rcr.pasta SET enc_honor = 'S' WHERE cod_cliente = 102 AND pasta = 1;

-- Client 100's Caso 4 (m-4, hourly itself) becomes a child of contract Caso 1 (fixed, in dollars): SISJURI bills its instalments with
-- the contract's terms (ATU:4215), so they are offered, in dollars (instalment-currency-differs against m-4's BRL arrangement).
UPDATE rcr.pasta SET contrato = 1 WHERE cod_cliente = 100 AND pasta = 4;
UPDATE rcr.pasta SET tpcobfixo = 'S', moedacond = 'USD' WHERE cod_cliente = 100 AND pasta = 1;

-- SISJURI's billing view of each Caso (RCR.VW_PASTAS_PREFAT_FAT, ATU:4156-4430), reduced to the branches the synthetic Casos fall in
-- and the columns the Pre-load reads: a Caso alone, a contract child (the contract's fixed-fee terms, ATU:4215), a mother of a
-- mother/child group, and its children (CONFERENCIA 'S': SISJURI never offers their fixed instalments). The real view also joins
-- RCR.TABHONOR and has the grouping branches.
CREATE VIEW rcr.vw_pastas_prefat_fat AS
  SELECT a.cod_cliente, a.pasta, a.enc_honor, a.pascsituacaocadastro, 'N' agrupadesp, 'N' agrupatab, 'A' conferencia, a.tpcobfixo, a.moedacond
    FROM rcr.pasta a WHERE a.pastamaefilho = -1 AND a.contrato = -1
  UNION ALL
  SELECT a.cod_cliente, a.pasta, a.enc_honor, a.pascsituacaocadastro, 'N', 'N', 'A', c.tpcobfixo, c.moedacond
    FROM rcr.pasta a, rcr.pasta c WHERE a.cod_cliente = c.cod_cliente AND a.contrato = c.pasta AND a.pastamaefilho = -1
  UNION ALL
  SELECT a.cod_cliente, a.pasta, a.enc_honor, a.pascsituacaocadastro, 'N', 'N', 'A', a.tpcobfixo, a.moedacond
    FROM rcr.pasta a WHERE a.pasta = a.pastamaefilho
  UNION ALL
  SELECT a.cod_cliente, a.pasta, a.enc_honor, a.pascsituacaocadastro, 'N', 'N', 'S', c.tpcobfixo, a.moedacond
    FROM rcr.pasta a, rcr.pasta c WHERE a.cod_cliente = c.cod_cliente AND a.pastamaefilho = c.pasta AND a.pastamaefilho <> a.pasta;

-- SISJURI's fixed-fee preferences are in 01-ldesk-synthetic.sql (SUGVENCNAC 10 with Client exceptions, SUGVENCINTER 30,
-- VINCTSFATFIXO N). One more exception, for client 999, which exists only in SISJURI (client-lead-days-not-migrated).
INSERT INTO ssjr.cad_prefexcecao VALUES (2, '999', NULL, '2');
-- And one for client 106, a code two LegalDesk 12 Clients share through their numeric COD_CLIENTE (c-dormant 104 and c-semdoc 105):
-- ambiguous, so neither gets it (client-code-ambiguous).
UPDATE ldesk.cad_cliente SET cod_cliente = 106 WHERE id_cliente IN ('c-dormant', 'c-semdoc');
INSERT INTO ssjr.cad_prefexcecao VALUES (2, '106', NULL, '7');

CREATE TABLE ssjr.fat_condvencimentos (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, sequencia NUMBER(5) NOT NULL, valorbase NUMBER(17,7), valoratualizado NUMBER(17,7),
  dataatualizacao DATE, datavencimento DATE, datainicial DATE, datafinal DATE, descricao VARCHAR2(200), exito VARCHAR2(1) DEFAULT 'N', tipo_fatura VARCHAR2(1),
  situacao VARCHAR2(1) DEFAULT 'N', aprovado VARCHAR2(1) DEFAULT 'N', instrucoes_revisor VARCHAR2(2000), fatura NUMBER, orgncodig NUMBER, woncodigo NUMBER,
  CONSTRAINT fat_condvencimentos_pk PRIMARY KEY (cod_cliente, pasta, sequencia));
CREATE TABLE ssjr.condvencimentos_fatura (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, sequencia NUMBER(5) NOT NULL, cod_endereco NUMBER, fatura NUMBER, orgncodig NUMBER,
  situacao VARCHAR2(1), valida VARCHAR2(1) DEFAULT 'S', percentual NUMBER(9,6), valor NUMBER(17,2));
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
-- on a Draft Invoice still open
  VALUES (103, 1, 2, 5000, 5000, DATE '2027-01-10', DATE '2026-12-01', DATE '2026-12-31', 'N');
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao, fatura, orgncodig)
-- two Payor invoices
  VALUES (103, 1, 3, 5000, 5000, DATE '2026-11-10', DATE '2026-10-01', DATE '2026-10-31', 'F', 4001, 1);
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
-- billed, no invoice
  VALUES (103, 2, 1, 2000, DATE '2026-10-10', DATE '2026-09-01', DATE '2026-09-30', 'F');
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao, woncodigo)
  VALUES (103, 3, 1, 1500, DATE '2026-09-10', DATE '2026-08-01', DATE '2026-08-31', 'W', 77);
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (103, 3, 2, 1500, DATE '2026-08-10', DATE '2026-07-01', DATE '2026-07-31', 'X');
-- 103/1/4: flagged EXITO (a hidden checkbox, CasoVencCondCobFA.dfm:281-291), billed by invoice 4005 below like any instalment:
-- SISJURI's fixed queue sets 0 CONDICAOEXITO whatever the flag (OBJ:383), so it migrates as an instalment (billing-methods-m3b.md §3.1.1).
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, exito, situacao, fatura, orgncodig)
  VALUES (103, 1, 4, 3000, DATE '2027-06-30', DATE '2027-05-01', DATE '2027-05-31', 'S', 'F', 4005, 1);
-- 103/1/5: billed at its corrected value (1100 over a base of 1000).
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao, fatura, orgncodig)
  VALUES (103, 1, 5, 1000, 1100, DATE '2027-04-10', DATE '2027-03-01', DATE '2027-03-31', 'F', 4004, 1);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (103, 1, 3, 5, 4001, 1, 'F', 'S', 60, 5000);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (103, 1, 3, 2, 4002, 1, 'F', 'S', 40, 5000);
-- superseded
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual) VALUES (103, 1, 3, 2, 3999, 1, 'C', 'N', 40);
INSERT INTO rcr.faturaminuta (orgncodig, numero, situacao, conferencia) VALUES (1, 812, 'A', 'N');
INSERT INTO ssjr.condvencimentos_minuta (cod_cliente, pasta, sequencia, cod_endereco, minuta, orgncodig, situacao, valida) VALUES (103, 1, 2, 5, 812, 1, 'N', 'S');

-- Client 102, Caso 1 (m-7, its own arrangement in USD): a value with a third decimal and no due date; one from before any coverage.
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datainicial, datafinal, situacao)
  VALUES (102, 1, 1, 1234.567, DATE '2027-02-01', DATE '2027-02-28', 'N');
-- A corrected value of exactly 0: SISJURI would never offer it (OBJ:488); flagged, the base kept.
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, valoratualizado, datavencimento, datainicial, datafinal, situacao)
  VALUES (102, 1, 2, 800, 0, DATE '2017-02-10', DATE '2017-01-01', DATE '2017-01-31', 'N');

-- A pending row of Caso 2, a child of 103's mother/child group: SISJURI's view marks it CONFERENCIA 'S' (instalment-not-offered-in-legacy).
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (103, 2, 2, 2000, DATE '2027-03-10', DATE '2027-02-01', DATE '2027-02-28', 'N');

-- Client 100, Caso 4 (m-4), a contract child: pending, offered with the contract's terms.
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, datainicial, datafinal, situacao)
  VALUES (100, 4, 1, 900, DATE '2026-12-15', DATE '2026-11-01', DATE '2026-11-30', 'N');

-- Client 100, Caso 99: no LegalDesk 12 Matter (a Problem: the row stays in the Legacy Archive).
INSERT INTO ssjr.fat_condvencimentos (cod_cliente, pasta, sequencia, valorbase, datavencimento, situacao) VALUES (100, 99, 1, 700, DATE '2026-12-05', 'N');

-- The Pre-bill Parity Run's fixed units (prebill-emission.md §7.1), emitted last month (RCR.FATURA and FATPASTA from 03):
-- 4001 + 4002, the Payor invoices (60/40) of 103/1/3 with no pre-bill, 10% standard discount: equal where SISJURI's instalments
-- are migrated; 4003 bills Caso 99 of client 100, which has no Matter (out of scope, matter-not-migrated); pre-bill 7304 is fixed and invoiced (9007,
-- 102/1/2 for 800); 7305 is a fixed pre-bill still open (out of scope: no instalment linked yet).
INSERT INTO rcr.fatura VALUES (1, 4001, NULL, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 5, 'BRL', 3000, 300, 'N', 3000, 60, 'S', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 4002, NULL, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 2, 'BRL', 2000, 200, 'N', 2000, 40, 'S', 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 4001, '103', '0001', 3000, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 4002, '103', '0001', 2000, 0, 0, 0);
-- 4004 bills 103/1/5, corrected from 1000 to 1100: its link keeps the base (1000, OBJ:11165) and RCR.CONDICOESCASOSFATURA what was
-- billed (1100, OBJ:11382), which the migrated instalment's corrected value equals.
CREATE TABLE rcr.condicoescasosfatura (cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, parcela NUMBER(5) NOT NULL, valor_base NUMBER(17,2),
  fatura NUMBER, orgncodig NUMBER);
INSERT INTO rcr.condicoescasosfatura VALUES (103, 1, 3, 5000, 4001, 1);
INSERT INTO rcr.condicoescasosfatura VALUES (103, 1, 3, 5000, 4002, 1);
INSERT INTO rcr.condicoescasosfatura VALUES (100, 99, 1, 700, 4003, 1);
INSERT INTO rcr.condicoescasosfatura VALUES (102, 1, 2, 800, 9007, 1);
INSERT INTO rcr.condicoescasosfatura VALUES (103, 1, 5, 1100, 4004, 1);
INSERT INTO rcr.fatura VALUES (1, 4004, NULL, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 5, 'BRL', 1100, 110, 'N', 1100, 100, 'S', 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 4004, '103', '0001', 1100, 0, 0, 0);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (103, 1, 5, 5, 4004, 1, 'F', 'S', 100, 1000);
-- 4005 bills the EXITO-flagged 103/1/4 as an ordinary fixed invoice (CONDICAOEXITO 0), 10% standard discount: equal once it is migrated.
INSERT INTO rcr.condicoescasosfatura VALUES (103, 1, 4, 3000, 4005, 1);
INSERT INTO rcr.fatura VALUES (1, 4005, NULL, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 5, 'BRL', 3000, 300, 'N', 3000, 100, 'S', 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 4005, '103', '0001', 3000, 0, 0, 0);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (103, 1, 4, 5, 4005, 1, 'F', 'S', 100, 3000);
INSERT INTO rcr.fatura VALUES (1, 4003, NULL, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '100', 1, 'BRL', 700, 0, 'N', 700, 100, 'S', 0, 0);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (100, 99, 1, 1, 4003, 1, 'F', 'S', 100, 700);
INSERT INTO rcr.pre_fatura VALUES (7304, '102', 5, 'BRL', DATE '2017-03-01', DATE '2017-02-28', 800, 0, 'N', 'S');
INSERT INTO rcr.pre_fatpasta VALUES (7304, '102', '0001', 800, 0, 0, 0, 800, 'BRL');
INSERT INTO rcr.fatura VALUES (1, 9007, 7304, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '102', 1, 'BRL', 800, 0, 'N', 800, 100, 'S', 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9007, '102', '0001', 800, 0, 0, 0);
INSERT INTO ssjr.condvencimentos_fatura (cod_cliente, pasta, sequencia, cod_endereco, fatura, orgncodig, situacao, valida, percentual, valor) VALUES (102, 1, 2, 1, 9007, 1, 'F', 'S', 100, 800);
INSERT INTO rcr.pre_fatura VALUES (7305, '103', 1, 'BRL', DATE '2026-12-01', DATE '2026-11-30', 5000, 0, 'N', 'S');

GRANT SELECT ON ssjr.fat_condvencimentos TO ldesk;
-- SisjuriInstalmentsPreloadTests turns a row into a success fee (gone as an instalment) and back
GRANT UPDATE ON ssjr.fat_condvencimentos TO ldesk;
GRANT SELECT ON ssjr.condvencimentos_fatura TO ldesk;
GRANT SELECT ON ssjr.condvencimentos_minuta TO ldesk;
GRANT SELECT ON rcr.faturaminuta TO ldesk;
GRANT SELECT ON rcr.condicoescasosfatura TO ldesk;
GRANT SELECT ON rcr.vw_pastas_prefat_fat TO ldesk;
COMMIT;
