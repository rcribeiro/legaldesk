-- SYNTHETIC SISJURI v11 invoice rows for the cap Pre-load (docs/specs/billing-methods-m3.md §6): what each capped Caso consumed of its
-- overall cap (RCR.FN_RETORNAVALFATURADO, OBJ:2812-3060) and its per-invoice cap balance (SSJR.FAT_SALDOBANCOHORAS_MOEDA,
-- ATU:9136-9249). Only the columns the step reads; every value is invented. Never put real customer data in this file. Runs after
-- 03 (RCR.FATURA, RCR.FATPASTA) and 04.
ALTER SESSION SET CONTAINER = FREEPDB1;

ALTER TABLE rcr.fatura ADD (calcularvldisp VARCHAR2(1) DEFAULT 'S', wo NUMBER DEFAULT 0);
ALTER TABLE rcr.fatpasta ADD (cliente VARCHAR2(10), valorh_faturado NUMBER(17,2), saldofatproxfat NUMBER(17,2), fatsaldoant NUMBER(17,2));
UPDATE rcr.fatpasta SET cliente = cod_cliente;
CREATE TABLE rcr.tabconv (cod_conv NUMBER NOT NULL PRIMARY KEY, codigo VARCHAR2(3) NOT NULL, codigo2 VARCHAR2(3) NOT NULL, tipo VARCHAR2(1) NOT NULL);
CREATE TABLE ssjr.fat_cambiofatura (orgncodig NUMBER NOT NULL, fatura NUMBER NOT NULL, cod_conv NUMBER NOT NULL, valor NUMBER(17,7));
CREATE TABLE ssjr.fat_limite_multipayer (cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, fatura NUMBER, orgncodig NUMBER, grupolimite NUMBER,
  valor NUMBER(17,2), moeda VARCHAR2(3), situacao VARCHAR2(1), valida VARCHAR2(1), data_atual DATE);

-- Caso 1 of client 102 (m-7): overall cap 50.000,00 USD, 45.000,00 consumed before (SALDOINICIALHORA), invoice cap 10.000,00.
-- 5001 (USD) consumed 3.000,00 and carried 500,00; 5002 (BRL, its own rate 0,2) consumed 1.000,00 BRL = 200,00; 5003 was cancelled;
-- 5004 (EUR) has no rate of its own (cap-consumed-rate-missing); 5005 doesn't count against the cap (CALCULARVLDISP = 'N'); a
-- multi-payer invoice used 100,00 of the balance. SISJURI's consumed: 3.200,00; carried: 400,00.
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5001, 'A', DATE '2025-03-10', '102', 'USD', 'S');
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5002, 'A', DATE '2025-04-10', '102', 'BRL', 'S');
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5003, 'C', DATE '2025-05-10', '102', 'USD', 'S');
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5004, 'A', DATE '2025-06-10', '102', 'EUR', 'S');
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5005, 'A', DATE '2025-07-10', '102', 'USD', 'N');
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5001, '102', '102', '1', 3000, 0, 500, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5002, '102', '102', '1', 1000, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5003, '102', '102', '1', 700, 0, 70, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5004, '102', '102', '1', 100, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2) VALUES (1, 5005, '102', '102', '1', 999, 0);
INSERT INTO rcr.tabconv VALUES (1, 'USD', 'BRL', 'D');
INSERT INTO ssjr.fat_cambiofatura VALUES (1, 5002, 1, 0.2);
INSERT INTO ssjr.fat_limite_multipayer (cod_cliente, pasta, fatura, orgncodig, grupolimite, valor, moeda, situacao, valida, data_atual)
  VALUES (102, 1, 5006, 1, 1, 100, 'USD', 'F', 'S', DATE '2025-08-10');

-- Caso 1 of client 103 has no per-invoice cap but a balance row (invoice-cap-balance-orphaned).
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, calcularvldisp) VALUES (1, 5010, 'A', DATE '2025-03-10', '103', 'BRL', 'N');
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, cliente, pasta, valorh_faturado, desconto2, saldofatproxfat, fatsaldoant) VALUES (1, 5010, '103', '103', '1', 0, 0, 50, 0);

GRANT SELECT ON rcr.tabconv TO ldesk;
GRANT SELECT ON ssjr.fat_cambiofatura TO ldesk;
GRANT SELECT ON ssjr.fat_limite_multipayer TO ldesk;
COMMIT;
