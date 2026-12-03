-- SYNTHETIC SISJURI v11 fixed-fee terms of the Caso (docs/specs/billing-methods-m3b.md §6.1): the columns of
-- BCSCadastro/Frames/CasoCondicoesTipoFatFA.dfm the Billing Pre-load maps (periodicity, reference period, first due date, base date,
-- correction type, index, conversion table and periodicity, open-ended, at the end of the Caso, description) and the update date of
-- the stored corrected value. Every value is invented. Never put real customer data in this file. Runs after 02 (RCR.PASTA) and 06
-- (RCR.TABIND, RCR.TABCONV). The Casos keep these columns empty here: SisjuriArrangementsPreloadTests sets them on group 103/1 and
-- restores them.
ALTER SESSION SET CONTAINER = FREEPDB1;

ALTER TABLE rcr.pasta ADD (
  percobfixo NUMBER(3), datarefini DATE, datareffim DATE, data_venc DATE, data_base DATE, dataatualizacao DATE,
  tipocorrecao VARCHAR2(1) DEFAULT 'N', indiceconv VARCHAR2(10), tabelaconv NUMBER(5), percorrecao NUMBER(3),
  parcelafixa VARCHAR2(1) DEFAULT 'N', finalcaso VARCHAR2(1) DEFAULT 'N', descricaorelat VARCHAR2(2000));
