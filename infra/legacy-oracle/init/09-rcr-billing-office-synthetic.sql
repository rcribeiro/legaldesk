-- SYNTHETIC billing offices for the arrangements Pre-load (docs/specs/billing-arrangements.md §8). Every value below is invented.
-- Never put real customer data in this file. Runs after the other files, which created RCR.PASTA, the LegalDesk 12 offices
-- (CAD_ESCRITORIO 001 SP, 002 RJ, 003 inactive) and the BackOffice rules.
--
-- SISJURI keeps two offices on a Caso (RCR.PASTA): ESCRITORIO, the Caso's own office ("Escritório do Caso"), which the LegalDesk 12 sync
-- copies to CAD_CASO.ID_ESCRITORIO and so becomes the Matter's Office, and ORGNCODIG, "Escritório que será faturado", which the
-- pré-fatura takes and the invoice is numbered in. The arrangement's billing office comes from ORGNCODIG only.
ALTER SESSION SET CONTAINER = FREEPDB1;

ALTER TABLE rcr.pasta ADD (orgncodig NUMBER, escritorio VARCHAR2(10));

-- Every Caso is an SP Caso billed by SP...
UPDATE rcr.pasta SET orgncodig = 1, escritorio = 'SP';

-- ...except Client 102's Caso 1 (m-7, alone): an SP Caso billed by RJ. Its Matter's Office is SP, its arrangement's billing office RJ.
UPDATE rcr.pasta SET orgncodig = 2 WHERE cod_cliente = 102 AND pasta = 1;
UPDATE ldesk.cad_caso SET id_escritorio = 'esc-sp' WHERE id_caso = 'm-7';

-- LegalDesk 12 BackOffice rules name their office (CAD_REGRA_FATURAMENTO.ID_ESCRITORIO, BO:4124): SP.
UPDATE ldesk.cad_regra_faturamento SET id_escritorio = 'esc-sp';

COMMIT;
