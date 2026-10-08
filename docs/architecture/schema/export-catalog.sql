-- Read-only schema metadata export. No domain rows or credentials.
-- Runner MUST verify the exact owned test database before executing this file.
-- psql variables: schema (for example: brew). No connection credentials belong here.
BEGIN READ ONLY;
SELECT jsonb_build_object(
    'database', current_database(),
    'server_version', current_setting('server_version'),
    'schema', :'schema',
    'tables', coalesce((
        SELECT jsonb_agg(jsonb_build_object(
            'name', c.relname,
            'columns', coalesce((
                SELECT jsonb_agg(jsonb_build_object(
                    'name', a.attname,
                    'type', format_type(a.atttypid, a.atttypmod),
                    'nullable', NOT a.attnotnull,
                    'default_or_generated', pg_get_expr(d.adbin, d.adrelid),
                    'generated', a.attgenerated,
                    'identity', a.attidentity,
                    'order', a.attnum
                ) ORDER BY a.attnum)
                FROM pg_attribute a
                LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
                WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
            ), '[]'::jsonb),
            'constraints', coalesce((
                SELECT jsonb_agg(jsonb_build_object(
                    'name', k.conname,
                    'type', k.contype,
                    'columns', coalesce((
                        SELECT jsonb_agg(a.attname ORDER BY cols.ordinality)
                        FROM unnest(k.conkey) WITH ORDINALITY AS cols(attnum, ordinality)
                        JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = cols.attnum
                    ), '[]'::jsonb),
                    'referenced_table', (SELECT relname FROM pg_class WHERE oid = k.confrelid),
                    'referenced_columns', coalesce((
                        SELECT jsonb_agg(a.attname ORDER BY cols.ordinality)
                        FROM unnest(k.confkey) WITH ORDINALITY AS cols(attnum, ordinality)
                        JOIN pg_attribute a ON a.attrelid = k.confrelid AND a.attnum = cols.attnum
                    ), '[]'::jsonb),
                    'match', CASE k.confmatchtype WHEN 'f' THEN 'FULL' WHEN 'p' THEN 'PARTIAL' ELSE 'SIMPLE' END,
                    'on_update', CASE k.confupdtype WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' ELSE 'NO ACTION' END,
                    'on_delete', CASE k.confdeltype WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' ELSE 'NO ACTION' END,
                    'definition', pg_get_constraintdef(k.oid, false),
                    'validated', k.convalidated,
                    'deferrable', k.condeferrable,
                    'initially_deferred', k.condeferred
                ) ORDER BY k.conname)
                FROM pg_constraint k WHERE k.conrelid = c.oid
            ), '[]'::jsonb),
            'indexes', coalesce((
                SELECT jsonb_agg(jsonb_build_object(
                    'name', ci.relname,
                    'method', am.amname,
                    'definition', pg_get_indexdef(i.indexrelid),
                    'keys', (
                        SELECT jsonb_agg(pg_get_indexdef(i.indexrelid, key_positions.position, false) ORDER BY key_positions.position)
                        FROM generate_series(1, i.indnkeyatts) AS key_positions(position)
                    ),
                    'predicate', pg_get_expr(i.indpred, i.indrelid),
                    'unique', i.indisunique,
                    'primary', i.indisprimary,
                    'valid', i.indisvalid,
                    'ready', i.indisready
                ) ORDER BY ci.relname)
                FROM pg_index i
                JOIN pg_class ci ON ci.oid = i.indexrelid
                JOIN pg_am am ON am.oid = ci.relam
                WHERE i.indrelid = c.oid
            ), '[]'::jsonb),
            'triggers', coalesce((
                SELECT jsonb_agg(jsonb_build_object('name', t.tgname, 'definition', pg_get_triggerdef(t.oid, false)) ORDER BY t.tgname)
                FROM pg_trigger t WHERE t.tgrelid = c.oid AND NOT t.tgisinternal
            ), '[]'::jsonb)
        ) ORDER BY c.relname)
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = :'schema' AND c.relkind IN ('r', 'p')
    ), '[]'::jsonb)
);
COMMIT;
