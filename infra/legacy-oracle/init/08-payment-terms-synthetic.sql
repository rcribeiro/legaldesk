-- SYNTHETIC SISJURI v11 Payment Terms for their Pre-load (docs/specs/invoices.md §3.5, §6.2): the rows SSJR.FAT_FN_DATAVENC reads
-- (ATU:9861-10453) per Client (SSJR.CAD_CLI_DIASVENC) and per Caso (SSJR.CAD_CAS_DIASVENC): type D days after issue (DIASUTEIS = S:
-- business days), M days of the month, S weekdays (1 = Sunday; ULTIMO = the last of the month); and the draft approval preference.
-- Only the columns the step reads; every value is invented. Never put real customer data in this file. Runs after 01-07 (Clients
-- 101-103, Caso 102/1, the preferences SUGVENCNAC/SUGVENCINTER and their per-Client exceptions).
ALTER SESSION SET CONTAINER = FREEPDB1;

CREATE TABLE ssjr.cad_cli_diasvenc (cod_cliente NUMBER NOT NULL, tipo VARCHAR2(1) NOT NULL, valor NUMBER, diasuteis VARCHAR2(1) DEFAULT 'N',
  ultimo VARCHAR2(1) DEFAULT 'N');
CREATE TABLE ssjr.cad_cas_diasvenc (cod_cliente NUMBER NOT NULL, pasta NUMBER NOT NULL, tipo VARCHAR2(1) NOT NULL, valor NUMBER NOT NULL,
  diasuteis VARCHAR2(1) DEFAULT 'N', ultimo VARCHAR2(1) DEFAULT 'N');

-- Client 103: 10 days after issue, then day 15 or 30 (example 14). Its own SUGVENCNAC (5) is not used: it has rows.
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (103, 'D', 10);
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (103, 'M', 15);
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (103, 'M', 30);
-- Client 101: a D row without a value (SISJURI's MIN ignores it: 0 days), day 35 (no such day: left out, a Data Issue on the Client),
-- and days 10 (business) and 20 (calendar): mixed DIASUTEIS, so calendar days, reported.
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (101, 'D', NULL);
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (101, 'M', 35);
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor, diasuteis) VALUES (101, 'M', 10, 'S');
INSERT INTO ssjr.cad_cli_diasvenc (cod_cliente, tipo, valor) VALUES (101, 'M', 20);
-- Caso 102/1: 5 business days, then the last Friday of the month. Client 102's other arrangements take its own SUGVENCNAC (15 days).
-- Client 101 no longer takes its own SUGVENCNAC (15): it has rows.
INSERT INTO ssjr.cad_cas_diasvenc (cod_cliente, pasta, tipo, valor, diasuteis) VALUES (102, 1, 'D', 5, 'S');
INSERT INTO ssjr.cad_cas_diasvenc (cod_cliente, pasta, tipo, valor, ultimo) VALUES (102, 1, 'S', 6, 'S');
-- Caso 103/2, a child of the group under 103/1 (02): 20 days. The group's lead Caso 103/1 has no rows, so the group's arrangement
-- takes Client 103's terms, not 103/2's (owner decision 2026-12-03, invoices.md §7 D7), and reports the difference.
INSERT INTO ssjr.cad_cas_diasvenc (cod_cliente, pasta, tipo, valor) VALUES (103, 2, 'D', 20);
-- A Caso of a Client the Pre-load doesn't bring over: reported, nothing written.
INSERT INTO ssjr.cad_cas_diasvenc (cod_cliente, pasta, tipo, valor) VALUES (999, 1, 'D', 20);
INSERT INTO ssjr.cad_preferencia VALUES (30, 'APROVACAOMINUTA', 'N', 'N', 'Exige aprovação da minuta para faturar');
GRANT SELECT ON ssjr.cad_cli_diasvenc TO ldesk;
GRANT SELECT ON ssjr.cad_cas_diasvenc TO ldesk;
-- PaymentTermsPreloadTests gives Client 100 its own SUGVENCNAC / SUGVENCINTER for the length of one test (01 grants only SELECT).
GRANT INSERT, UPDATE, DELETE ON ssjr.cad_prefexcecao TO ldesk;
COMMIT;
