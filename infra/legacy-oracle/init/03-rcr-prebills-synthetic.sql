-- SYNTHETIC SISJURI v11 pre-bills and invoices for the Pre-bill Parity Run (docs/specs/prebill-emission.md §7.1). Runs after
-- 01 (users, rates) and 02 (the arrangements' RCR.PASTA and CAD_MULTIPAYER_PASTA, when present). Only the columns the run reads, shapes from the legacy structure
-- print (spec STR). Every value is invented. Never put real customer data in this file.
-- The units are on m-12 (SISJURI client 103 / caso 0001) and its bulk entries (CFO, 30 minutes, SISJURI number 100000 + n, dated
-- 2024-02-12 + n days): July entries (n 140-180) are worth 225.00, December ones (n 293-299) 236.25, n 1 was valued 0 by SISJURI
-- (valuation-legacy-zero) and n 4 stored 210.006 (valuation-rounding). The Caso's standard discount is 10%.
ALTER SESSION SET CONTAINER = FREEPDB1;
-- RCR.PASTA and SSJR.CAD_MULTIPAYER_PASTA belong to the arrangements' fixture (02): created here only if absent, with the
-- columns this run needs added when missing.
DECLARE
  n INTEGER;
BEGIN
  SELECT COUNT(*) INTO n FROM all_tables WHERE owner = 'RCR' AND table_name = 'PASTA';
  IF n = 0 THEN
    EXECUTE IMMEDIATE 'CREATE TABLE rcr.pasta (cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL, PRIMARY KEY (cod_cliente, pasta))';
  END IF;
  SELECT COUNT(*) INTO n FROM all_tab_columns WHERE owner = 'RCR' AND table_name = 'PASTA' AND column_name = 'DESCPADRAO';
  IF n = 0 THEN
    EXECUTE IMMEDIATE 'ALTER TABLE rcr.pasta ADD descpadrao NUMBER(5,2)';
  END IF;
  SELECT COUNT(*) INTO n FROM all_tables WHERE owner = 'SSJR' AND table_name = 'CAD_MULTIPAYER_PASTA';
  IF n = 0 THEN
    EXECUTE IMMEDIATE 'CREATE TABLE ssjr.cad_multipayer_pasta (cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL, cod_endereco NUMBER NOT NULL, percentual NUMBER(9,6))';
  END IF;
END;
/
MERGE INTO rcr.pasta p USING (SELECT '103' c, '0001' f FROM dual) s ON (p.cod_cliente = s.c AND p.pasta = s.f)
  WHEN MATCHED THEN UPDATE SET p.descpadrao = 10
  WHEN NOT MATCHED THEN INSERT (cod_cliente, pasta, descpadrao) VALUES (s.c, s.f, 10);

ALTER TABLE rcr.time_sheet ADD numeroprefat NUMBER;
CREATE TABLE rcr.pre_fatura (numero NUMBER NOT NULL PRIMARY KEY, cod_cliente VARCHAR2(10) NOT NULL, situacao NUMBER NOT NULL,
  moeda VARCHAR2(3) NOT NULL, data_emi DATE, datafim_h DATE, valor_fat_h NUMBER(17,2), desconto NUMBER(17,2), tpcobhora VARCHAR2(1), tpcobfixo VARCHAR2(1));
CREATE TABLE rcr.pre_fatpasta (num_pre_fat NUMBER NOT NULL, cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL, valor_h NUMBER(17,2),
  valor_tabelado NUMBER(17,2), desconto NUMBER(17,2), desconto2 NUMBER(17,2), valorh_faturado NUMBER(17,2), moeda_tabhonor VARCHAR2(3));
CREATE TABLE rcr.fatura (orgncodig NUMBER NOT NULL, numero NUMBER NOT NULL, numprefat NUMBER, situacao VARCHAR2(1) NOT NULL, data_emi DATE,
  cod_cliente VARCHAR2(10), cod_endereco NUMBER, moeda VARCHAR2(3), valor_fat_h NUMBER(17,2), desconto NUMBER(17,2), vlfixoh VARCHAR2(1),
  valor_fat_h_orig NUMBER(17,2), multiplospagadoresperc NUMBER(9,6), fixo VARCHAR2(1), condicaoexito NUMBER, faturaadicional NUMBER,
  PRIMARY KEY (orgncodig, numero));
CREATE TABLE rcr.fatpasta (orgncodig NUMBER NOT NULL, fatura NUMBER NOT NULL, cod_cliente VARCHAR2(10) NOT NULL, pasta VARCHAR2(10) NOT NULL,
  valor_h NUMBER(17,2), desconto NUMBER(17,2), desconto2 NUMBER(17,2), valorhtabelado NUMBER(17,2));
CREATE TABLE ssjr.time_sheet_fatura (cod_timesheet NUMBER NOT NULL, orgncodig NUMBER NOT NULL, fatura NUMBER NOT NULL, situacao VARCHAR2(1), valida VARCHAR2(1));
CREATE TABLE ssjr.fat_prefatura_pagadores (numprefat NUMBER NOT NULL, cod_endereco NUMBER NOT NULL, percentual NUMBER(9,6));
-- The LegalDesk 12 mirror's lines (Instalação LegalDesk 01, FAT_PREFATURA_TIMESHEET): only what the review-edit check reads.
CREATE TABLE ldesk.fat_prefatura_timesheet (id_prefat_timesheet VARCHAR2(50) NOT NULL PRIMARY KEY, id_prefatura VARCHAR2(50) NOT NULL,
  id_timesheet VARCHAR2(50), hora_revisada NUMBER(15,7));

-- Open pre-bills, one per outcome (situation 1 = issued, 7 = in LegalDesk 12 review): 7201 equal, 7202 payor-cent (predicted),
-- 7203 valuation-explained, 7001 review-edit-not-synced, 7205 item-missing, 7206 out-of-scope (flat-fee services), 7207
-- group-differs (VALOR_H 1,00 above its lines), 7208 terms-changed (15% of 1125, five lines, where the Caso says 10%), 7209 valuation-flagged
-- (n 2, never revalued by SISJURI: valuation-differs), 7210 differs (a discount of 30.01, no clean percentage of 225); 7299
-- closed and not invoiced, out of the run
INSERT INTO rcr.pre_fatura VALUES (7201, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 450, 45, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7202, '103', 1, 'BRL', DATE '2025-01-02', DATE '2024-12-31', 236.25, 23.63, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7203, '103', 1, 'BRL', DATE '2024-03-01', DATE '2024-02-29', 210.01, 21, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7001, '103', 7, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 225, 22.5, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7205, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 450, 45, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7206, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 325, 32.5, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7207, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 226, 22.6, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7208, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 1125, 168.75, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7209, '103', 1, 'BRL', DATE '2024-03-01', DATE '2024-02-29', 199.5, 19.95, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7210, '103', 1, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 225, 30.01, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7299, '103', 5, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 225, 22.5, 'S', 'N');
INSERT INTO rcr.pre_fatpasta VALUES (7201, '103', '0001', 450, 0, 0, 0, 450, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7202, '103', '0001', 236.25, 0, 0, 0, 236.25, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7203, '103', '0001', 210.01, 0, 0, 0, 210.01, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7001, '103', '0001', 225, 0, 0, 0, 225, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7205, '103', '0001', 450, 0, 0, 0, 450, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7206, '103', '0001', 225, 100, 0, 0, 325, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7207, '103', '0001', 226, 0, 0, 0, 226, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7208, '103', '0001', 1125, 0, 0, 0, 1125, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7209, '103', '0001', 199.5, 0, 0, 0, 199.5, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7210, '103', '0001', 225, 0, 0, 0, 225, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7299, '103', '0001', 225, 0, 0, 0, 225, 'BRL');
UPDATE rcr.time_sheet SET numeroprefat = 7201 WHERE numero IN (100140, 100141);
UPDATE rcr.time_sheet SET numeroprefat = 7202 WHERE numero = 100293;
UPDATE rcr.time_sheet SET numeroprefat = 7203 WHERE numero IN (100001, 100004);
UPDATE rcr.time_sheet SET numeroprefat = 7001 WHERE numero = 100150;
UPDATE rcr.time_sheet SET numeroprefat = 7205 WHERE numero = 100142;
-- 7205's second line has no LegalDesk 12 entry, so no migrated Time Entry (item-missing).
INSERT INTO rcr.time_sheet (numero, cod_cliente, pasta, cod_advg, ano_mes, tempo_fatu, valor, moeda_tabh, situacao, numeroprefat)
  VALUES (199999, '103', '0001', 'CFO', '2024-07', 3, 225, 'BRL', 'N', 7205);
UPDATE rcr.time_sheet SET numeroprefat = 7206 WHERE numero = 100143;
UPDATE rcr.time_sheet SET numeroprefat = 7207 WHERE numero = 100144;
UPDATE rcr.time_sheet SET numeroprefat = 7208 WHERE numero IN (100145, 100151, 100152, 100153, 100154);
UPDATE rcr.time_sheet SET numeroprefat = 7299 WHERE numero = 100146;
UPDATE rcr.time_sheet SET numeroprefat = 7209 WHERE numero = 100002;
UPDATE rcr.time_sheet SET numeroprefat = 7210 WHERE numero = 100147;
-- 7202 is split 50/50 between two of the Client's addresses: SISJURI's formula gives 118.13 + 118.13 = 236.26.
INSERT INTO ssjr.fat_prefatura_pagadores VALUES (7202, 1, 50);
INSERT INTO ssjr.fat_prefatura_pagadores VALUES (7202, 2, 50);
-- 7001 is in LegalDesk 12 review (pf-1 mirrors it): its reviewer cut the entry to 20 minutes, not yet synced to SISJURI (30).
INSERT INTO ldesk.fat_prefatura_timesheet VALUES ('pft-1', 'pf-1', 'ts-bulk-0150', 20);

-- Invoiced pre-bills, emitted last month: two Payor invoices each for 7301 and 7302 (7302's cent as in 7202); 7303's fees typed
-- on the print queue (200 for a computed 225). 9006 is canceled, so 7299 stays out of the run.
INSERT INTO rcr.pre_fatura VALUES (7301, '103', 5, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 450, 45, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7302, '103', 5, 'BRL', DATE '2025-01-02', DATE '2024-12-31', 236.25, 23.63, 'S', 'N');
INSERT INTO rcr.pre_fatura VALUES (7303, '103', 5, 'BRL', DATE '2024-08-01', DATE '2024-07-31', 225, 22.5, 'S', 'N');
INSERT INTO rcr.pre_fatpasta VALUES (7301, '103', '0001', 450, 0, 0, 0, 450, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7302, '103', '0001', 236.25, 0, 0, 0, 236.25, 'BRL');
INSERT INTO rcr.pre_fatpasta VALUES (7303, '103', '0001', 225, 0, 0, 0, 225, 'BRL');
INSERT INTO rcr.fatura VALUES (1, 9001, 7301, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 1, 'BRL', 225, 22.5, 'N', 225, 50, 'N', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 9002, 7301, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 2, 'BRL', 225, 22.5, 'N', 225, 50, 'N', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 9003, 7302, 'P', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 1, 'BRL', 118.13, 11.82, 'N', 118.13, 50, 'N', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 9004, 7302, 'P', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 2, 'BRL', 118.13, 11.81, 'N', 118.13, 50, 'N', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 9005, 7303, 'V', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 1, 'BRL', 200, 20, 'S', 225, 100, 'N', 0, 0);
INSERT INTO rcr.fatura VALUES (1, 9006, 7299, 'C', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 1, 'BRL', 225, 22.5, 'N', 225, 100, 'N', 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9001, '103', '0001', 225, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9002, '103', '0001', 225, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9003, '103', '0001', 118.13, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9004, '103', '0001', 118.13, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9005, '103', '0001', 200, 0, 0, 0);
INSERT INTO rcr.fatpasta VALUES (1, 9006, '103', '0001', 225, 0, 0, 0);
INSERT INTO ssjr.time_sheet_fatura VALUES (100171, 1, 9001, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100172, 1, 9001, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100171, 1, 9002, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100172, 1, 9002, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100294, 1, 9003, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100294, 1, 9004, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100173, 1, 9005, 'F', 'S');
INSERT INTO ssjr.time_sheet_fatura VALUES (100146, 1, 9006, 'F', 'S');

GRANT SELECT ON rcr.pasta TO ldesk;
GRANT SELECT ON ssjr.cad_multipayer_pasta TO ldesk;
GRANT SELECT ON rcr.pre_fatura TO ldesk;
GRANT SELECT ON rcr.pre_fatpasta TO ldesk;
GRANT SELECT ON rcr.fatura TO ldesk;
GRANT SELECT ON rcr.fatpasta TO ldesk;
GRANT SELECT ON ssjr.time_sheet_fatura TO ldesk;
GRANT SELECT ON ssjr.fat_prefatura_pagadores TO ldesk;
COMMIT;
