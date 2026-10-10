using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace BrewBotApp.TestSupport.Schema;

public sealed record PostgresCatalogSnapshot(
    string ServerVersion,
    string Database,
    string User,
    JsonDocument Structure,
    string StructuralSha256
);

public static class PostgresCatalogExporter
{
    private const string exportSql = """
        SELECT jsonb_build_object(
            'tables', coalesce((
                SELECT jsonb_agg(jsonb_build_object(
                    'name', c.relname,
                    'columns', coalesce((
                        SELECT jsonb_agg(jsonb_build_object(
                            'name', a.attname,
                            'type', format_type(a.atttypid, a.atttypmod),
                            'nullable', NOT a.attnotnull,
                            'default', pg_get_expr(d.adbin, d.adrelid, false),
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
                            'referencedTable', referenced.relname,
                            'referencedColumns', coalesce((
                                SELECT jsonb_agg(a.attname ORDER BY cols.ordinality)
                                FROM unnest(k.confkey) WITH ORDINALITY AS cols(attnum, ordinality)
                                JOIN pg_attribute a ON a.attrelid = k.confrelid AND a.attnum = cols.attnum
                            ), '[]'::jsonb),
                            'match', CASE k.confmatchtype WHEN 'f' THEN 'FULL' WHEN 'p' THEN 'PARTIAL' ELSE 'SIMPLE' END,
                            'onUpdate', CASE k.confupdtype WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' ELSE 'NO ACTION' END,
                            'onDelete', CASE k.confdeltype WHEN 'r' THEN 'RESTRICT' WHEN 'c' THEN 'CASCADE' WHEN 'n' THEN 'SET NULL' WHEN 'd' THEN 'SET DEFAULT' ELSE 'NO ACTION' END,
                            'deferrable', k.condeferrable,
                            'initiallyDeferred', k.condeferred,
                            'validated', k.convalidated,
                            'definition', pg_get_constraintdef(k.oid, false)
                        ) ORDER BY k.conname)
                        FROM pg_constraint k
                        LEFT JOIN pg_class referenced ON referenced.oid = k.confrelid
                        WHERE k.conrelid = c.oid
                    ), '[]'::jsonb),
                    'indexes', coalesce((
                        SELECT jsonb_agg(jsonb_build_object(
                            'name', ci.relname,
                            'method', am.amname,
                            'keys', (
                                SELECT jsonb_agg(pg_get_indexdef(i.indexrelid, position, false) ORDER BY position)
                                FROM generate_series(1, i.indnkeyatts) AS key_positions(position)
                            ),
                            'definition', pg_get_indexdef(i.indexrelid),
                            'predicate', pg_get_expr(i.indpred, i.indrelid, false),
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
                WHERE n.nspname = @schema AND c.relkind IN ('r', 'p')
            ), '[]'::jsonb)
        )::text;
        """;

    public static async Task<PostgresCatalogSnapshot> ExportAsync(
        NpgsqlDataSource dataSource,
        string schema,
        CancellationToken cancellationToken = default
    )
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var info = new NpgsqlCommand(
            "SELECT current_setting('server_version'), current_database(), current_user",
            connection
        );
        await using var infoReader = await info.ExecuteReaderAsync(cancellationToken);
        await infoReader.ReadAsync(cancellationToken);
        var serverVersion = infoReader.GetString(0);
        var database = infoReader.GetString(1);
        var user = infoReader.GetString(2);
        await infoReader.CloseAsync();

        await using var command = new NpgsqlCommand(exportSql, connection);
        command.Parameters.AddWithValue("schema", schema);
        var raw =
            (string?)await command.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                $"PostgreSQL catalog export returned no document for schema '{schema}'."
            );
        var normalized = NormalizeSchema(raw, schema);
        var structure = JsonDocument.Parse(normalized);
        var hash = Convert
            .ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(structure.RootElement.GetRawText()))
            )
            .ToLowerInvariant();
        return new PostgresCatalogSnapshot(serverVersion, database, user, structure, hash);
    }

    private static string NormalizeSchema(string json, string schema)
    {
        var pattern = $@"(?<![A-Za-z0-9_])""?{Regex.Escape(schema)}""?\.";
        return Regex.Replace(json, pattern, "<schema>.", RegexOptions.CultureInvariant);
    }
}
