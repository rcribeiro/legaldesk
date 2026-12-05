-- Reads the migrated schema of one Tenant and the platform catalog as one JSON document, for render.mjs.
-- Structure only (pg_catalog): never a row of data. psql -v schemas='platform,tenant_demo'.
WITH s AS (
  SELECT n.oid, n.nspname FROM pg_namespace n
  WHERE n.nspname = ANY (string_to_array(:'schemas', ','))
), t AS (
  SELECT c.oid, s.nspname AS schema, c.relname AS name
  FROM pg_class c JOIN s ON s.oid = c.relnamespace
  WHERE c.relkind IN ('r', 'p') AND c.relname NOT LIKE '\_\_ef\_migrations%'
)
SELECT json_build_object(
  'tables', COALESCE((SELECT json_agg(json_build_object(
    'schema', t.schema,
    'name', t.name,
    'columns', (SELECT json_agg(json_build_object(
        'name', a.attname,
        'type', format_type(a.atttypid, a.atttypmod),
        'nullable', NOT a.attnotnull) ORDER BY a.attnum)
      FROM pg_attribute a WHERE a.attrelid = t.oid AND a.attnum > 0 AND NOT a.attisdropped),
    'primaryKey', (SELECT json_agg(a.attname ORDER BY k.ord)
      FROM pg_constraint c CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY k(attnum, ord)
      JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
      WHERE c.conrelid = t.oid AND c.contype = 'p'),
    'foreignKeys', (SELECT json_agg(json_build_object(
        'name', c.conname,
        'columns', (SELECT json_agg(a.attname ORDER BY k.ord) FROM unnest(c.conkey) WITH ORDINALITY k(attnum, ord)
          JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum),
        'refSchema', rn.nspname,
        'refTable', rc.relname,
        'refColumns', (SELECT json_agg(a.attname ORDER BY k.ord) FROM unnest(c.confkey) WITH ORDINALITY k(attnum, ord)
          JOIN pg_attribute a ON a.attrelid = c.confrelid AND a.attnum = k.attnum),
        'onDelete', c.confdeltype) ORDER BY c.conname)
      FROM pg_constraint c JOIN pg_class rc ON rc.oid = c.confrelid JOIN pg_namespace rn ON rn.oid = rc.relnamespace
      WHERE c.conrelid = t.oid AND c.contype = 'f'),
    'uniqueIndexes', (SELECT json_agg(json_build_object(
        'name', ic.relname,
        'columns', (SELECT json_agg(pg_get_indexdef(i.indexrelid, k, true) ORDER BY k)
          FROM generate_series(1, i.indnkeyatts) k),
        'where', pg_get_expr(i.indpred, i.indrelid)) ORDER BY ic.relname)
      FROM pg_index i JOIN pg_class ic ON ic.oid = i.indexrelid
      WHERE i.indrelid = t.oid AND i.indisunique AND NOT i.indisprimary),
    'checks', (SELECT json_agg(json_build_object('name', c.conname, 'definition', pg_get_constraintdef(c.oid)) ORDER BY c.conname)
      FROM pg_constraint c WHERE c.conrelid = t.oid AND c.contype = 'c')
  ) ORDER BY t.schema, t.name) FROM t), '[]'::json)
);
