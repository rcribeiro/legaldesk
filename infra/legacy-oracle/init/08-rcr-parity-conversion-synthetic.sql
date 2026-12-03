-- SYNTHETIC SISJURI v11 conversion on an invoice, for the Pre-bill Parity Run (docs/specs/billing-methods-m3b.md §6.3). Table shape
-- from OBJ:11507 (SSJR.FAT_CAMBIOFATURA: one row per invoice and conversion table). Every value is invented. Never put real customer
-- data in this file. Runs after 03 (pre-bills and invoices), 05 (RCR.TABCONV, SSJR.FAT_CAMBIOFATURA) and 06.
-- Pre-bill 7306 is in dollars; its one entry (n 174, July, 225,00) is valued in reais. Its invoice froze 1 BRL = 0,2 USD (table 8),
-- so SISJURI billed 45,00 less the Caso's 10%: replayed at that rate it is equal. No migrated rate exists for that day (rate-not-migrated).
ALTER SESSION SET CONTAINER = FREEPDB1;

INSERT INTO rcr.tabconv (cod_conv, codigo, codigo2, tipo) VALUES (8, 'USD', 'BRL', 'D');

INSERT INTO rcr.pre_fatura (numero, cod_cliente, situacao, moeda, data_emi, datafim_h, valor_fat_h, desconto, tpcobhora, tpcobfixo)
  VALUES (7306, '103', 5, 'USD', DATE '2024-08-01', DATE '2024-07-31', 45, 4.5, 'S', 'N');
INSERT INTO rcr.pre_fatpasta (num_pre_fat, cliente, pasta, valor_h, valor_tabelado, desconto, desconto2, valorh_faturado, moeda_tabhonor)
  VALUES (7306, '103', '0001', 45, 0, 0, 0, 45, 'BRL');
INSERT INTO rcr.fatura (orgncodig, numero, numprefat, situacao, data_emi, cod_cliente, cod_endereco, moeda, valor_fat_h, desconto, vlfixoh,
  valor_fat_h_orig, multiplospagadoresperc, fixo, condicaoexito, faturaadicional)
  VALUES (1, 9101, 7306, 'A', TRUNC(ADD_MONTHS(SYSDATE, -1), 'MM') + 9, '103', 1, 'USD', 45, 4.5, 'N', 45, 100, 'N', 0, 0);
INSERT INTO rcr.fatpasta (orgncodig, fatura, cod_cliente, pasta, valor_h, desconto, desconto2, valorhtabelado) VALUES (1, 9101, '103', '0001', 45, 0, 0, 0);
INSERT INTO ssjr.time_sheet_fatura (cod_timesheet, orgncodig, fatura, situacao, valida) VALUES (100174, 1, 9101, 'F', 'S');
INSERT INTO ssjr.fat_cambiofatura (fatura, orgncodig, cod_conv, valor) VALUES (9101, 1, 8, 0.2);

COMMIT;
