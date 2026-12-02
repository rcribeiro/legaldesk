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
-- SISJURI's general rate functions, reduced to a dated table (the real bodies read RCR's conversion tables): the Pre-load calls them read-only.
CREATE TABLE rcr.conversao_sintetica (moeda1 VARCHAR2(3), moeda2 VARCHAR2(3), dia DATE, valor NUMBER(17,7));
INSERT INTO rcr.conversao_sintetica VALUES ('USD', 'BRL', DATE '2025-01-01', 0.2);
INSERT INTO rcr.conversao_sintetica VALUES ('USD', 'EUR', DATE '2025-01-01', 1.1);
CREATE OR REPLACE FUNCTION rcr.indice_conv2(m1 VARCHAR2, m2 VARCHAR2, d DATE) RETURN NUMBER IS
  v NUMBER;
BEGIN
  IF m1 = m2 THEN RETURN 1; END IF;
  SELECT MAX(valor) KEEP (DENSE_RANK LAST ORDER BY dia) INTO v FROM rcr.conversao_sintetica WHERE moeda1 = m1 AND moeda2 = m2 AND dia <= d;
  RETURN v;
END;
/
GRANT EXECUTE ON rcr.indice_conv2 TO ssjr;
CREATE OR REPLACE FUNCTION ssjr.fat_fn_indice(m1 VARCHAR2, m2 VARCHAR2, d DATE) RETURN NUMBER IS
BEGIN
  RETURN rcr.indice_conv2(m1, m2, d);
END;
/
CREATE TABLE ssjr.fat_limite_multipayer (cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, fatura NUMBER, orgncodig NUMBER, grupolimite NUMBER,
  valor NUMBER(17,2), moeda VARCHAR2(3), situacao VARCHAR2(1), valida VARCHAR2(1), data_atual DATE);

-- Caso 1 of client 102 (m-7): overall cap 50.000,00 USD, 45.000,00 consumed before (SALDOINICIALHORA), invoice cap 10.000,00.
-- Consumed (vpcBruto = 'N'): 5001 (USD) 3.000,00 less 100,00 gross-up; 5002 (BRL, its own rate 0,2) 1.000,00 = 200,00; 5004 (EUR, no rate
-- of its own, the general table's 1,1) 100,00 = 110,00; 5003 cancelled; 5005 not counted (CALCULARVLDISP = 'N'); 5011 (GBP) has no rate
-- anywhere (cap-consumed-rate-missing). SISJURI's consumed: 3.210,00.
-- Balance: 5001 carried 500,00; 5002 50,00 BRL = 10,00; 5003 cancelled without write-off (+70 − 70); 5007 cancelled with a standing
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
INSERT INTO ssjr.fat_cambiofatura VALUES (1, 5002, 1, 0.2);
INSERT INTO ssjr.fat_limite_multipayer (cod_cliente, pasta, fatura, orgncodig, grupolimite, valor, moeda, situacao, valida, data_atual)
  VALUES (102, 1, 5006, 1, 1, 100, 'USD', 'F', 'S', DATE '2025-08-10');
-- 5009 belongs to that limit group (its own row not yet billed: N, so it isn't counted as used).
INSERT INTO ssjr.fat_limite_multipayer (cod_cliente, pasta, fatura, orgncodig, grupolimite, valor, moeda, situacao, valida, data_atual)
  VALUES (102, 1, 5009, 1, 1, 40, 'USD', 'N', 'S', DATE '2025-08-12');

-- Caso 1 of client 103 has no per-invoice cap but a balance row (invoice-cap-balance-orphaned).
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5010, 'A', DATE '2025-03-10', '103', 'BRL', 'N');
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5010, '103', '103', '1', 0, 0, 50, 0);

GRANT SELECT ON rcr.tabconv TO ldesk;
GRANT SELECT ON ssjr.fat_cambiofatura TO ldesk;
GRANT SELECT ON ssjr.fat_limite_multipayer TO ldesk;
GRANT SELECT ON rcr.wo TO ldesk;
GRANT EXECUTE ON rcr.indice_conv2 TO ldesk;
GRANT EXECUTE ON ssjr.fat_fn_indice TO ldesk;
COMMIT;
