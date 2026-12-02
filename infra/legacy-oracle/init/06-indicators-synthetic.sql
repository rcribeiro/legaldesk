-- SYNTHETIC currencies, exchange rates and correction indices for the Indicators Pre-load (docs/specs/billing-methods-m3b.md §6.1).
-- Table shapes from SISJURI's BCSCadastro/DMs/MoedaDM.dfm (RCR.MOEDA), IndiceDM.dfm and LancIndiceDM.dfm (RCR.TABIND, RCR.TABIND_M),
-- and LegalDesk 12's "Instalação LegalDesk 01 - Estrutura Dados.sql" (CAD_MOEDA, CAD_TABELACONVERSAO, CAD_VALORCOTACAO), reduced to
-- the columns the step reads plus a few archived ones. Every value below is invented. Never put real customer data in this file.
-- Runs after 05 (RCR.TABCONV and RCR.TABVAL_D, whose tables 1 and 2 keep ISO codes that have no RCR.MOEDA row).
ALTER SESSION SET CONTAINER = FREEPDB1;

-- SISJURI's currencies: R and US are the seeded BRL and USD (the ISO code wins, the legacy code is the legacy key); FF has an ISO code
-- no Tenant currency has (created as FRF, inactive since it ended); PX has none (created as PX, currency-iso-unknown); UF and IG are
-- indices kept as "currencies" (TIPO I): IG is the seeded IGP-M, UF no index (currency-is-index).
CREATE TABLE rcr.moeda (codigo VARCHAR2(2) NOT NULL PRIMARY KEY, sigla VARCHAR2(5) NOT NULL, tipo VARCHAR2(1), data_inicio DATE, data_fim DATE,
  correcao VARCHAR2(1), moedaintegracao VARCHAR2(10));
INSERT INTO rcr.moeda (codigo, sigla, tipo, data_inicio) VALUES ('R', 'R$', 'M', DATE '1994-07-01');
INSERT INTO rcr.moeda (codigo, sigla, tipo, moedaintegracao) VALUES ('US', 'US$', 'M', 'USD');
INSERT INTO rcr.moeda (codigo, sigla, tipo, data_fim, moedaintegracao) VALUES ('FF', 'FF', 'M', DATE '2001-12-31', 'FRF');
INSERT INTO rcr.moeda (codigo, sigla, tipo) VALUES ('PX', 'PX$', 'M');
INSERT INTO rcr.moeda (codigo, sigla, tipo) VALUES ('UF', 'UFIR', 'I');
INSERT INTO rcr.moeda (codigo, sigla, tipo) VALUES ('IG', 'IGP-M', 'I');

-- Daily tables in SISJURI's codes ("1 CODIGO2 = v CODIGO"): 3 and 4 both USD→BRL (on 2025-04-08 the same rate, exchange-rate-duplicate;
-- on 2025-04-09 another one, exchange-rate-conflict: table 3's is kept); a zero rate (not stored); 5 BRL→PX; 6 BRL→UFIR (a unit that is
-- no currency); 7 a monthly table (archived only).
INSERT INTO rcr.tabconv VALUES (3, 'R', 'US', 'D');
INSERT INTO rcr.tabconv VALUES (4, 'R', 'US', 'D');
INSERT INTO rcr.tabconv VALUES (5, 'PX', 'R', 'D');
INSERT INTO rcr.tabconv VALUES (6, 'UF', 'R', 'D');
INSERT INTO rcr.tabconv VALUES (7, 'R', 'US', 'M');
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (3, DATE '2025-04-08', 5.1234567);
INSERT INTO rcr.tabval_d (cod_conv, data, valor, fonte, obs) VALUES (3, DATE '2025-04-09', 5.2, 'BCB', 'Cotação fictícia');
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (3, DATE '2025-04-12', 0);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (3, DATE '2025-04-14', 5.15);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (4, DATE '2025-04-08', 5.1234567);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (4, DATE '2025-04-09', 5.3);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (5, DATE '2025-04-09', 0.5);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (6, DATE '2025-04-09', 1.0641);
INSERT INTO rcr.tabval_d (cod_conv, data, valor) VALUES (7, DATE '2025-04-01', 5);

-- Indices: IGP-M is the seeded IGPM; SELIC and TJ keep SISJURI's kinds; IPC-FIC is the firm's own. TABIND_M: a blank month
-- (index-value-missing), two days of one month of a level index (TJ, the same value: index-value-same-month) and of a monthly % (IPC-FIC:
-- both applied, compounded, as RCR.FN_IGPM; correction-index-conflict), more than 10 decimals (index-value-rounded) and values of a
-- code TABIND doesn't list (ORFAO: the index is created anyway).
CREATE TABLE rcr.tabind (codigo VARCHAR2(10) NOT NULL PRIMARY KEY, tipo VARCHAR2(1), mesames VARCHAR2(1));
INSERT INTO rcr.tabind VALUES ('IGP-M', 'M', 'N');
INSERT INTO rcr.tabind VALUES ('SELIC', 'M', 'S');
INSERT INTO rcr.tabind VALUES ('TJ', 'M', 'N');
INSERT INTO rcr.tabind VALUES ('IPC-FIC', 'M', 'N');
CREATE TABLE rcr.tabind_m (mesano DATE NOT NULL, codigo VARCHAR2(10) NOT NULL, valor NUMBER, fonte VARCHAR2(35), obs VARCHAR2(200), data_atualizacao DATE,
  valor_mes_anterior NUMBER, PRIMARY KEY (mesano, codigo));
INSERT INTO rcr.tabind_m (mesano, codigo, valor, fonte) VALUES (DATE '2025-01-01', 'IGP-M', 0.27, 'FGV');
INSERT INTO rcr.tabind_m (mesano, codigo, valor, fonte) VALUES (DATE '2025-02-01', 'IGP-M', 1.06, 'FGV');
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-03-01', 'IGP-M', NULL);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-01', 'SELIC', 30.5);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-02-01', 'SELIC', 29.4);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-01', 'TJ', 100.1);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-15', 'TJ', 100.1);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-01', 'IPC-FIC', 0.5);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-20', 'IPC-FIC', 0.6);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-02-01', 'IPC-FIC', 0.123456789012);
INSERT INTO rcr.tabind_m (mesano, codigo, valor) VALUES (DATE '2025-01-01', 'ORFAO', 1);

GRANT SELECT ON rcr.moeda TO ldesk;
GRANT SELECT ON rcr.tabind TO ldesk;
GRANT SELECT ON rcr.tabind_m TO ldesk;

-- LegalDesk 12's own currencies and rates, read where it was the back-office (LD_BACKOFFICE = L, this database's default). BRL and USD
-- keep their ids as codes, as the other steps read them; PTS has no ISO code; UFIR is an index (TIPO I). Table tc-usd (USD→BRL) has
-- two rates on 2025-04-09 (the first id kept, exchange-rate-conflict) and a negative one; tc-usd-m is monthly (archived only).
CREATE TABLE ldesk.cad_moeda (id_moeda VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL, sigla VARCHAR2(10) NOT NULL,
  descricao VARCHAR2(100) NOT NULL, tipo VARCHAR2(1) NOT NULL, periodicidade VARCHAR2(1) NOT NULL, ativo VARCHAR2(1) DEFAULT 'S' NOT NULL,
  codigo VARCHAR2(50), iso VARCHAR2(3));
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, codigo, iso) VALUES ('BRL', 'R$', 'Real', 'M', 'D', 'BRL', 'BRL');
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, codigo, iso) VALUES ('USD', 'US$', 'Dólar americano', 'M', 'D', 'USD', 'USD');
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, ativo, codigo) VALUES ('moeda-pts', 'PTS', 'Peseta fictícia', 'M', 'D', 'N', 'PTS');
INSERT INTO ldesk.cad_moeda (id_moeda, sigla, descricao, tipo, periodicidade, codigo) VALUES ('ind-ufir', 'UFIR', 'UFIR', 'I', 'M', 'UFIR');
CREATE TABLE ldesk.cad_tabelaconversao (id_tabelaconversao VARCHAR2(50) NOT NULL PRIMARY KEY, id_licenca INTEGER DEFAULT 1 NOT NULL,
  descricao VARCHAR2(100) NOT NULL, id_moeda1 VARCHAR2(50) NOT NULL, id_moeda2 VARCHAR2(50) NOT NULL, codigo VARCHAR2(50), tipo VARCHAR2(2) DEFAULT 'D' NOT NULL);
INSERT INTO ldesk.cad_tabelaconversao (id_tabelaconversao, descricao, id_moeda1, id_moeda2, tipo) VALUES ('tc-usd', 'Dólar diário', 'BRL', 'USD', 'D');
INSERT INTO ldesk.cad_tabelaconversao (id_tabelaconversao, descricao, id_moeda1, id_moeda2, tipo) VALUES ('tc-usd-m', 'Dólar mensal', 'BRL', 'USD', 'M');
CREATE TABLE ldesk.cad_valorcotacao (id_valorcotacao VARCHAR2(50) NOT NULL PRIMARY KEY, id_tabelaconversao VARCHAR2(50) NOT NULL,
  id_licenca INTEGER DEFAULT 1 NOT NULL, data DATE NOT NULL, valor NUMBER, codigo VARCHAR2(50));
INSERT INTO ldesk.cad_valorcotacao (id_valorcotacao, id_tabelaconversao, data, valor) VALUES ('vc-1', 'tc-usd', DATE '2025-04-09', 5.2);
INSERT INTO ldesk.cad_valorcotacao (id_valorcotacao, id_tabelaconversao, data, valor) VALUES ('vc-2', 'tc-usd', DATE '2025-04-09', 5.25);
INSERT INTO ldesk.cad_valorcotacao (id_valorcotacao, id_tabelaconversao, data, valor) VALUES ('vc-3', 'tc-usd', DATE '2025-04-10', -1);
INSERT INTO ldesk.cad_valorcotacao (id_valorcotacao, id_tabelaconversao, data, valor) VALUES ('vc-4', 'tc-usd', DATE '2025-04-11', 5.3);
INSERT INTO ldesk.cad_valorcotacao (id_valorcotacao, id_tabelaconversao, data, valor) VALUES ('vc-5', 'tc-usd-m', DATE '2025-04-01', 5);
COMMIT;
