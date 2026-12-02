-- SYNTHETIC SISJURI v11 invoice rows for the cap Pre-load (docs/specs/billing-methods-m3.md §6): what each capped Caso consumed of its
-- overall cap (RCR.FN_RETORNAVALFATURADO, OBJ:2812-3060) and its per-invoice cap balance (SSJR.FAT_SALDOBANCOHORAS_MOEDA,
-- ATU:9136-9249). Only the columns the step reads; every value is invented. Never put real customer data in this file. Runs after
-- 03 (RCR.FATURA, RCR.FATPASTA) and 04.
ALTER SESSION SET CONTAINER = FREEPDB1;

ALTER TABLE rcr.fatura ADD (calcularvldisp VARCHAR2(1) DEFAULT 'S', wo NUMBER DEFAULT 0);
ALTER TABLE rcr.fatpasta ADD (cliente VARCHAR2(10), valorh_faturado NUMBER(17,2), saldofatproxfat NUMBER(17,2), fatsaldoant NUMBER(17,2), valor_grossup_h NUMBER(17,2));
UPDATE rcr.fatpasta SET cliente = cod_cliente;
CREATE TABLE rcr.tabconv (cod_conv NUMBER NOT NULL PRIMARY KEY, codigo VARCHAR2(3) NOT NULL, codigo2 VARCHAR2(3) NOT NULL, tipo VARCHAR2(1) NOT NULL);
CREATE TABLE ssjr.fat_cambiofatura (orgncodig NUMBER NOT NULL, fatura NUMBER NOT NULL, cod_conv NUMBER NOT NULL, valor NUMBER(17,7));
CREATE TABLE rcr.wo (wonfatura NUMBER NOT NULL, wonorgncodig NUMBER NOT NULL, wocsituacao VARCHAR2(1));
-- SISJURI's daily rates (RCR.TABVAL_D by RCR.TABCONV pair), which RCR.INDICE_CONV2 and SSJR.FAT_FN_INDICE read: the rate dated the day
-- before (TRUNC(date) − 1), else 1 / the reverse pair's. USD→BRL 0,2 on 2025-04-09 (and a decoy 0,5 on 2025-04-10, the issue day itself);
-- EUR→USD 0,5 on 2025-06-09 only, so USD→EUR is its inverse, 2.
CREATE TABLE rcr.tabval_d (cod_conv NUMBER NOT NULL, data DATE NOT NULL, valor NUMBER(17,7), fonte VARCHAR2(50), obs VARCHAR2(200));
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (1, DATE '2025-04-09', 0.2);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (1, DATE '2025-04-10', 0.5);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (2, DATE '2025-06-09', 0.5);
CREATE TABLE ssjr.fat_limite_multipayer (cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, fatura NUMBER, orgncodig NUMBER, grupolimite NUMBER,
  valor NUMBER(17,2), moeda VARCHAR2(3), situacao VARCHAR2(1), valida VARCHAR2(1), data_atual DATE);

-- Caso 1 of client 102 (m-7): overall cap 50.000,00 USD, 45.000,00 consumed before (SALDOINICIALHORA), invoice cap 10.000,00.
-- Consumed (vpcBruto = 'N'): 5001 (USD) 3.000,00 less 100,00 gross-up; 5002 (BRL, its own rate 0,2) 1.000,00 = 200,00; 5004 (EUR, no rate
-- of its own: the general table's reverse pair, 1 / 0,5) 100,00 = 200,00; 5003 cancelled; 5005 not counted (CALCULARVLDISP = 'N'); 5011
-- (GBP) has no rate anywhere (cap-consumed-rate-missing). SISJURI's consumed: 3.300,00.
-- Balance: 5001 carried 500,00; 5002 50,00 BRL at the previous day's 0,2 = 10,00; 5003 cancelled without write-off (+70 − 70); 5007 cancelled with a standing
-- write-off (+30); 5008 cancelled whose write-off was cancelled (+20 − 20); 5009 in a multi-payer limit group (left out); a multi-payer
-- use of 100,00. SISJURI's balance: 440,00.
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5001, 'A', DATE '2025-03-10', '102', 'USD', 'S', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5002, 'A', DATE '2025-04-10', '102', 'BRL', 'S', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5003, 'C', DATE '2025-05-10', '102', 'USD', 'S', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5004, 'A', DATE '2025-06-10', '102', 'EUR', 'S', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5005, 'A', DATE '2025-07-10', '102', 'USD', 'N', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5007, 'C', DATE '2025-08-10', '102', 'USD', 'S', 1);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5008, 'C', DATE '2025-08-11', '102', 'USD', 'S', 2);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5009, 'A', DATE '2025-08-12', '102', 'USD', 'S', 0);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp, wo) VALUES (1, 5011, 'A', DATE '2025-08-13', '102', 'GBP', 'S', 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, valor_grossup_h, saldofatproxfat, fatsaldoant) VALUES (1, 5001, '102', '102', '1', 3000, 0, 100, 500, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5002, '102', '102', '1', 1000, 0, 50, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5003, '102', '102', '1', 700, 0, 70, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5004, '102', '102', '1', 100, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5005, '102', '102', '1', 999, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5007, '102', '102', '1', 0, 0, 30, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5008, '102', '102', '1', 0, 0, 20, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5009, '102', '102', '1', 0, 0, 40, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5011, '102', '102', '1', 50, 0);
INSERT INTO rcr.wo VALUES (5007, 1, 'A');
INSERT INTO rcr.wo VALUES (5008, 1, 'C');
INSERT INTO rcr.tabconv VALUES (1, 'USD', 'BRL', 'D');
INSERT INTO rcr.tabconv VALUES (2, 'EUR', 'USD', 'D');
INSERT INTO ssjr.fat_cambiofatura VALUES (1, 5002, 1, 0.2);
INSERT INTO ssjr.fat_limite_multipayer (cod_cliente, pasta, fatura, orgncodig, grupolimite, valor, moeda, situacao, valida, data_atual)
  VALUES (102, 1, 5006, 1, 1, 100, 'USD', 'F', 'S', DATE '2025-08-10');
-- 5009 belongs to that limit group (its own row not yet billed: N, so it isn't counted as used).
INSERT INTO ssjr.fat_limite_multipayer (cod_cliente, pasta, fatura, orgncodig, grupolimite, valor, moeda, situacao, valida, data_atual)
  VALUES (102, 1, 5009, 1, 1, 40, 'USD', 'N', 'S', DATE '2025-08-12');

-- Caso 1 of client 103 has no per-invoice cap but a balance row (invoice-cap-balance-orphaned).
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5010, 'A', DATE '2025-03-10', '103', 'BRL', 'N');
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5010, '103', '103', '1', 0, 0, 50, 0);

-- A capped open pre-bill for the Pre-bill Parity Run (billing-methods-m3.md §6): 7211 bills two of Caso 103/0001's July 2024 entries
-- (225,00 each) and SISJURI's per-invoice cap cut 50,00 off them (PRE_FATPASTA.SALDOFATPROXFAT, OBJ:9409-9416): 400,00 billed, the
-- Caso's 10% on it. Replayed with the cap its amounts imply, the run finds it equal.
ALTER TABLE rcr.pre_fatpasta ADD (saldofatproxfat NUMBER(17,2), valorutilfat NUMBER(17,2));
INSERT INTO rcr.pre_fatura VALUES (7211, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 400, 40, 'S', 'N');
INSERT INTO rcr.pre_fatpasta (num_pre_fat, cliente, pasta, valor_h, valor_tabelado, desconto, desconto2, valorh_faturado, moeda_tabhonor, saldofatproxfat, valorutilfat)
  VALUES (7211, '103', '0001', 450, 0, 0, 0, 400, 'BRL', 50, 0);
UPDATE rcr.time_sheet SET numeroprefat = 7211 WHERE numero IN (100148, 100149);
-- The independent cap check (billing-methods-m3.md §6): two open USD pre-bills of Caso 102/1 (m-7: invoice cap 10.000,00, overall
-- 50.000,00 with 45.000,00 before; as of 2025-09-01 SISJURI's rows above give 3.300,00 consumed, 1.700,00 left, and 440,00 carried).
-- 7212: 12.000,00 of fees, cut 2.000,00 by the invoice cap and 8.300,00 by the overall cap, as the platform's rule cuts too (same).
-- 7213: 6.000,00, a multi-payer pre-bill of a cap group (GRUPOLIMITE -1): SISJURI drew nothing (OBJ:12888) and cut 4.300,00; the
-- platform draws the 440,00 (invoice-cap-multipayer-draw). No entries: the units themselves are out of the comparison (no-fees).
ALTER TABLE rcr.pre_fatura ADD (multipayer VARCHAR2(1) DEFAULT 'N', grupolimite NUMBER);
INSERT INTO rcr.pre_fatura (numero, cod_cliente, situacao, moeda, data_emi, datafim_h, valor_fat_h, desconto, tpcobhora, tpcobfixo)
  VALUES (7212, '102', 1, 'USD', DATE '2025-09-01', DATE '2025-08-31', 1700, 0, 'S', 'N');
INSERT INTO rcr.pre_fatura (numero, cod_cliente, situacao, moeda, data_emi, datafim_h, valor_fat_h, desconto, tpcobhora, tpcobfixo, multipayer, grupolimite)
  VALUES (7213, '102', 1, 'USD', DATE '2025-09-01', DATE '2025-08-31', 1700, 0, 'S', 'N', 'S', -1);
INSERT INTO rcr.pre_fatpasta (num_pre_fat, cliente, pasta, valor_h, valor_tabelado, desconto, desconto2, valorh_faturado, moeda_tabhonor, saldofatproxfat, valorutilfat)
  VALUES (7212, '102', '0001', 12000, 0, 8300, 0, 1700, 'USD', 2000, 0);
INSERT INTO rcr.pre_fatpasta (num_pre_fat, cliente, pasta, valor_h, valor_tabelado, desconto, desconto2, valorh_faturado, moeda_tabhonor, saldofatproxfat, valorutilfat)
  VALUES (7213, '102', '0001', 6000, 0, 4300, 0, 1700, 'USD', 0, 0);

GRANT SELECT ON rcr.tabconv TO ldesk;
GRANT SELECT ON ssjr.fat_cambiofatura TO ldesk;
GRANT SELECT ON ssjr.fat_limite_multipayer TO ldesk;
GRANT SELECT ON rcr.wo TO ldesk;
GRANT SELECT ON rcr.tabval_d TO ldesk;
COMMIT;
