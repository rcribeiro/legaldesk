-- SYNTHETIC SISJURI v11 billing conditions for the arrangements Pre-load (docs/specs/billing-arrangements.md §8). Table shapes
-- from BCSCadastro/DMs/CasoDM.dfm (RCR.PASTA query, multipayer and invoice copy queries) and "01 - Estrutura BCSCadastro Versao
-- Atual.sql", reduced to the columns the step maps. Every value below is invented. Never put real customer data in this file.
-- Runs after 01-ldesk-synthetic.sql, which created the RCR and SSJR users and the LegalDesk 12 Matters (cad_caso) named here.
ALTER SESSION SET CONTAINER = FREEPDB1;

CREATE TABLE rcr.pasta (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, titulo VARCHAR2(200), cod_endereco NUMBER, moeda VARCHAR2(3),
  idioma VARCHAR2(10), idioma_carta_cob VARCHAR2(10), situacao VARCHAR2(1) DEFAULT 'A',
  contrato NUMBER(9) DEFAULT -1, pastamaefilho NUMBER(9) DEFAULT -1, pastabelado NUMBER(9) DEFAULT -1, pastadespesa NUMBER(9) DEFAULT -1,
  cobrartabelado NUMBER(1) DEFAULT 1, despesas NUMBER(1) DEFAULT 1, descpadrao NUMBER(7,2) DEFAULT 0,
  tpcobhora VARCHAR2(1) DEFAULT 'S', tpcobfixo VARCHAR2(1) DEFAULT 'N', tpcobncobrar VARCHAR2(1) DEFAULT 'N', tipocobexce VARCHAR2(1),
  excedentefixo VARCHAR2(1) DEFAULT 'N', valorlimitehora NUMBER(17,2), enc_desp VARCHAR2(1) DEFAULT 'N', percobexcedente NUMBER(3), limhoradesc NUMBER(9,2), valorbase NUMBER(17,2),
  valoratualizado NUMBER(17,2), moedalimitehora VARCHAR2(3), saldoinicialhora NUMBER(17,2), valorlimitefat NUMBER(17,2),
  CONSTRAINT pasta_pk PRIMARY KEY (cod_cliente, pasta));
CREATE TABLE ssjr.cad_multipayer_pasta (
  cod_cliente NUMBER(10) NOT NULL, pasta NUMBER(9) NOT NULL, cod_endereco NUMBER NOT NULL, percentual NUMBER(17,7), orgncodig NUMBER,
  rad VARCHAR2(1) DEFAULT 'N', dest_adquirente VARCHAR2(1) DEFAULT 'S', cod_endereco_dest NUMBER, exportacao VARCHAR2(1));
CREATE TABLE rcr.copiafatura (
  cfancodcliente NUMBER(10) NOT NULL, cfancodpasta NUMBER(9) NOT NULL, cfancodendereco NUMBER NOT NULL, cfacdescricao VARCHAR2(100) NOT NULL);

-- Two more LegalDesk 12 Matters of client 103 (c-holding) as the SISJURI sync files them, and a Payor of 103 that is another
-- Person (p-acme at its own address).
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente)
  VALUES ('pg-holding-acme', 'c-holding', '103/5', 'a-acme', 'p-acme', 'N');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-20', '0002', 'c-holding', '103', 'Due Diligence Fictícia', 'pt', 'pg-holding3', 'A', TIMESTAMP '2024-05-02 00:00:00 -03:00');
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura)
  VALUES ('m-21', '0003', 'c-holding', '103', 'Parecer Societário Fictício', 'pt', 'pg-holding3', 'A', TIMESTAMP '2024-06-03 00:00:00 -03:00');

-- A grandchild for the child-Matter rule (billing-arrangements §2 rule 16): m-22 is a child of m-3, itself a child of m-2, paid by
-- m-2's Payor (no Data Issue).
INSERT INTO ldesk.cad_caso (id_caso, codigo, id_cliente, cod_cliente, assunto, id_idiomarelatorio, id_clientepagador, situacao_juridica, data_abertura, id_caso_mae)
  VALUES ('m-22', '0005', 'c-acme-01', '100', 'Agravo Fictício', 'pt', 'pg-holding', 'A', TIMESTAMP '2023-03-01 00:00:00 -03:00', 'm-3');

-- Client 103: Casos 1 (m-12), 2 (m-20) and 3 (m-21) are a mother/child group under 1, a Misto with two Payors (p-acme 60,
-- p-holding 40) and two invoice copies (to address 1, p-holding's, and to an address that was never brought over). Caso 2 has the
-- mother's Payors, in another currency (arrangement-member-differs), without expenses. Caso 3 had Payors of its own in SISJURI
-- (one never brought over): as a child it still rides the mother's arrangement (group-member-own-payors); its flat-fee services
-- aren't billed, its expenses are grouped under a Caso that doesn't exist (billed with its fees), its 150% discount is refused.
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma, pastamaefilho, tpcobhora, tpcobfixo, tipocobexce, descpadrao,
  percobexcedente, limhoradesc, valorbase, valoratualizado)
  VALUES (103, 1, 'Reestruturação Societária Fictícia', 2, 'BRL', 'P', 1, 'S', 'S', 'V', 10, 3, 1, 30000, 31500.5);
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma, pastamaefilho, despesas, descpadrao)
  VALUES (103, 2, 'Due Diligence Fictícia', 2, 'USD', 'P', 1, 3, 5);
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma, pastamaefilho, tpcobhora, tpcobfixo, cobrartabelado, pastadespesa, descpadrao)
  VALUES (103, 3, 'Parecer Societário Fictício', 2, 'BRL', 'P', 1, 'N', 'S', 2, 8, 150);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 1, 5, 60);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 1, 2, 40);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 2, 5, 60);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 2, 2, 40);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 3, 2, 33.333);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (103, 3, 7, 66.667);
-- The group stopped billing expenses (ENC_DESP, all three Casos alike): its arrangement stops expenses and flat-fee services (BA §4.4).
UPDATE rcr.pasta SET enc_desp = 'S' WHERE cod_cliente = 103;
INSERT INTO rcr.copiafatura VALUES (103, 1, 1, 'Cópia para a holding fictícia');
INSERT INTO rcr.copiafatura VALUES (103, 1, 9, 'Cópia para endereço não trazido');

-- Client 100: Caso 4 (m-4) is billed by a LegalDesk 12 BackOffice rule and stays there; Caso 1 matches two LegalDesk 12 Matters
-- (m-1 and m-5, two branches of one client); Caso 99 has no LegalDesk 12 Matter.
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma) VALUES (100, 4, 'Consultoria Fictícia', 1, 'BRL', 'P');
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma) VALUES (100, 1, 'Caso Ambíguo Fictício', 1, 'BRL', 'P');
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma) VALUES (100, 99, 'Caso Sem Correspondente', 1, 'BRL', 'P');

-- Client 102: Caso 1 (m-7) alone, hourly with an overall cap, in dollars, split between two Payors (its LegalDesk 12 Matter has one):
-- its own arrangement takes the SISJURI Payors, and a re-run must not put the single legacy Payor back.
INSERT INTO ldesk.cad_clientepagador (id_clientepagador, id_cliente, codigo, id_pessoaend_contato, id_pessoa_pagador, padrao_cliente)
  VALUES ('pg-globex-acme', 'c-globex', '102/2', 'a-acme', 'p-acme', 'N');
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (102, 1, 1, 50);
INSERT INTO ssjr.cad_multipayer_pasta (cod_cliente, pasta, cod_endereco, percentual) VALUES (102, 1, 2, 50);
INSERT INTO rcr.pasta (cod_cliente, pasta, titulo, cod_endereco, moeda, idioma, valorlimitehora, moedalimitehora, saldoinicialhora, valorlimitefat)
  VALUES (102, 1, 'Assessoria Fictícia', 1, 'USD', 'I', 50000, 'USD', 45000, 10000);

-- LegalDesk 12's back-office preference (LDESK.SIS_PREFERENCIA, read by WebUtil/Context/MenuUtil.cs:911 and 1136): L, LegalDesk 12's
-- own BackOffice, so its billing rules (01-ldesk-synthetic.sql) bill. SisjuriArrangementsPreloadTests switches it to S, a SISJURI install.
INSERT INTO ldesk.sis_preferencia (id_preferencia, nome, descricao, tipo, valor, modulo) VALUES ('pref-backoffice', 'LD_BACKOFFICE', 'Back-office ativo (P/S/L)', 'O', 'L', 'Cadastro');

GRANT SELECT ON rcr.pasta TO ldesk;
-- SisjuriArrangementsPreloadTests turns a Misto into a Valor mínimo with an out-of-range LIMHORADESC, and back
GRANT UPDATE ON rcr.pasta TO ldesk;
GRANT SELECT ON ssjr.cad_multipayer_pasta TO ldesk;
-- SisjuriArrangementsPreloadTests moves a Caso's Payors to addresses that were never brought over, and back
GRANT UPDATE ON ssjr.cad_multipayer_pasta TO ldesk;
GRANT SELECT ON rcr.copiafatura TO ldesk;
COMMIT;
