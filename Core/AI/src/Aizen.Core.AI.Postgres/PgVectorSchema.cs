using System.Text.RegularExpressions;
using Npgsql;

namespace Aizen.Core.AI.Postgres;

/// <summary>
/// DDL for the knowledge tables. Access, model and document fields are copied onto every chunk so the scope and
/// model filters run on the same table as the HNSW index. <c>CREATE EXTENSION vector</c> usually needs a database
/// owner or superuser, so run <see cref="EnsureCreatedAsync"/> (or the SQL from <see cref="CreateScript"/>) once
/// with such a role, not from the application user.
/// </summary>
public static partial class PgVectorSchema
{
    public static string CreateScript(PgVectorOptions options)
    {
        var s = QuotedSchema(options);
        if (options.Dimensions is < 1 or > 2000)
            throw new ArgumentOutOfRangeException(nameof(options), "HNSW indexes support up to 2000 dimensions.");

        return $"""
            CREATE EXTENSION IF NOT EXISTS vector;
            CREATE SCHEMA IF NOT EXISTS {s};

            CREATE TABLE IF NOT EXISTS {s}.knowledge_documents (
                collection      text        NOT NULL,
                source_key      text        NOT NULL,
                document_id     uuid        NOT NULL,
                version         integer     NOT NULL,
                content_hash    text        NOT NULL,
                embedding_model text        NOT NULL,
                updated_at      timestamptz NOT NULL DEFAULT now(),
                PRIMARY KEY (collection, source_key)
            );

            CREATE TABLE IF NOT EXISTS {s}.knowledge_chunks (
                chunk_id         uuid        PRIMARY KEY,
                collection       text        NOT NULL,
                source_key       text        NOT NULL,
                document_id      uuid        NOT NULL,
                document_version integer     NOT NULL,
                ordinal          integer     NOT NULL,
                title            text        NOT NULL,
                heading_path     text        NOT NULL,
                content          text        NOT NULL,
                search_text      text        NOT NULL,
                search_vector    tsvector    GENERATED ALWAYS AS (to_tsvector('simple', search_text)) STORED,
                language         text        NOT NULL,
                source_uri       text        NULL,
                access_kind      smallint    NOT NULL,
                owner_user_id    bigint      NULL,
                vessel_id        bigint      NULL,
                embedding_model  text        NOT NULL,
                embedding        vector({options.Dimensions}) NOT NULL,
                FOREIGN KEY (collection, source_key)
                    REFERENCES {s}.knowledge_documents (collection, source_key) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS knowledge_chunks_embedding_hnsw
                ON {s}.knowledge_chunks USING hnsw (embedding vector_cosine_ops);
            CREATE INDEX IF NOT EXISTS knowledge_chunks_search_gin
                ON {s}.knowledge_chunks USING gin (search_vector);
            CREATE INDEX IF NOT EXISTS knowledge_chunks_source
                ON {s}.knowledge_chunks (collection, source_key);
            """;
    }

    public static async Task EnsureCreatedAsync(NpgsqlDataSource dataSource, PgVectorOptions options, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(CreateScript(options));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    internal static string QuotedSchema(PgVectorOptions options)
    {
        if (!SchemaPattern().IsMatch(options.Schema))
            throw new ArgumentException("Schema must be lower-case letters, digits and '_' (at most 63).", nameof(options));
        return $"\"{options.Schema}\"";
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex SchemaPattern();
}
