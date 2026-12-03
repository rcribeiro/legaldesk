-- SYNTHETIC SISJURI v11 invoice numbering for the Invoice Numbering Series Pre-load (docs/specs/invoices.md §6.3): the office's
-- reserved ranges (SSJR.FAT_EXCESSAO_NUMFAT, ATU:10577-10583), a proof copy (RCR.FATURAMINUTA, ATU:10808-10821) and the numbering
-- preferences SSJR.FAT_FN_NUMERACAOFATURA reads (ATU:10562-10568). Only the columns the step reads; every value is invented. Never
-- put real customer data in this file. Runs after 03-06 (RCR.FATURA, RCR.FATURAMINUTA, office 1 = CAD_ESCRITORIO.CODIGO 001).
ALTER SESSION SET CONTAINER = FREEPDB1;

CREATE TABLE ssjr.fat_excessao_numfat (orgncodig NUMBER NOT NULL, numero_inicial NUMBER NOT NULL, numero_final NUMBER NOT NULL);

-- Office 1 reserves 9500-9599 and issued 9550 by hand inside it: it doesn't count for the next number (9008, after 9007).
INSERT INTO ssjr.fat_excessao_numfat VALUES (1, 9500, 9599);
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, fixo) VALUES (1, 9550, 'A', DATE '2025-02-10', '103', 'BRL', 'N');
-- 9590-9610 overlaps 9500-9599 (loaded and reported); 9700-9600 ends before it starts (not a range: reported, not loaded).
INSERT INTO ssjr.fat_excessao_numfat VALUES (1, 9590, 9610);
INSERT INTO ssjr.fat_excessao_numfat VALUES (1, 9700, 9600);
-- Office 1 numbers foreign-currency invoices from 900000 (DIFNUMFATINTER = S for this office only): the last was 900120.
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, fixo) VALUES (1, 900120, 'A', DATE '2025-02-11', '102', 'USD', 'N');
-- It also numbers expense-only invoices apart from 500000 (DIFNUMFATDESP = S, none issued yet), so SISJURI numbers foreign-currency
-- expense-only invoices from 500000 + 900000 = 1400000 (ATU:10729-10738): 1400005 is one, and the foreign-currency series stops below.
INSERT INTO rcr.fatura (orgncodig, numero, situacao, data_emi, cod_cliente, moeda, fixo) VALUES (1, 1400005, 'A', DATE '2025-02-12', '102', 'USD', 'N');
INSERT INTO ssjr.cad_preferencia VALUES (20, 'DIFNUMFATINTER', 'N', 'S', 'Numeração diferenciada para faturas internacionais');
INSERT INTO ssjr.cad_preferencia VALUES (21, 'NUMINIFATINTER', '0', 'S', 'Número inicial das faturas internacionais');
INSERT INTO ssjr.cad_preferencia VALUES (22, 'DIFNUMFATDESP', 'N', 'S', 'Numeração diferenciada para faturas de despesas');
INSERT INTO ssjr.cad_preferencia VALUES (23, 'DIFNUMFATHON', 'N', 'S', 'Numeração diferenciada para faturas de honorários');
INSERT INTO ssjr.cad_preferencia VALUES (24, 'NUMINIFATDESP', '0', 'S', 'Número inicial das faturas de despesas');
INSERT INTO ssjr.cad_prefexcecao VALUES (20, '1', NULL, 'S');
INSERT INTO ssjr.cad_prefexcecao VALUES (21, '1', NULL, '900000');
INSERT INTO ssjr.cad_prefexcecao VALUES (22, '1', NULL, 'S');
INSERT INTO ssjr.cad_prefexcecao VALUES (24, '1', NULL, '500000');
-- Drafts (RCR.FATURAMINUTA from 04): 812 was the last sent to the Client, so the next draft is 813; 900 is a proof copy, which
-- has its own numbering and is not a document here.
INSERT INTO rcr.faturaminuta (orgncodig, numero, situacao, conferencia) VALUES (1, 900, 'P', 'S');
GRANT SELECT ON ssjr.fat_excessao_numfat TO ldesk;
COMMIT;
