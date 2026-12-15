using System.Globalization;
using System.Text;
using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Text;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace Aizen.Core.AI.Postgres;

/// <summary>
/// pgvector-backed <see cref="IKnowledgeIndex"/>: HNSW cosine search with iterative index scans (so scope filters
/// do not starve the result list) and <c>tsvector</c> keyword search over the folded text. Vectors are sent as
/// text and cast with <c>::vector</c>, so no extra Npgsql plugin is needed.
/// </summary>
public sealed class PgVectorKnowledgeIndex : IKnowledgeIndex
{
    private const string Columns =
        "chunk_id, document_id, document_version, source_key, title, heading_path, content, source_uri, language";

    private readonly NpgsqlDataSource _dataSource;
    private readonly PgVectorOptions _options;
    private readonly string _schema;

    public PgVectorKnowledgeIndex(NpgsqlDataSource dataSource, IOptions<PgVectorOptions> options)
    {
        _dataSource = dataSource;
        _options = options.Value;
        _schema = PgVectorSchema.QuotedSchema(_options);
    }

    public async Task<IndexedDocumentState?> GetDocumentStateAsync(string collection, string sourceKey, CancellationToken cancellationToken)
    {
        await using var command = _dataSource.CreateCommand(
            $"SELECT document_id, version, content_hash, embedding_model FROM {_schema}.knowledge_documents " +
            "WHERE collection = @collection AND source_key = @source_key");
        command.Parameters.AddWithValue("collection", collection);
        command.Parameters.AddWithValue("source_key", sourceKey);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new IndexedDocumentState(reader.GetGuid(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3))
            : null;
    }

    public async Task UpsertDocumentAsync(IndexedDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var chunk in document.Chunks) EnsureDimensions(chunk.Embedding);

        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Serialises writers of the same document; readers are not blocked.
        await using (var lockCommand = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", connection, transaction))
        {
            lockCommand.Parameters.AddWithValue("key", $"{document.Collection}\u001f{document.SourceKey}");
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var versionCommand = new NpgsqlCommand(
            $"SELECT version FROM {_schema}.knowledge_documents WHERE collection = @collection AND source_key = @source_key",
            connection, transaction))
        {
            versionCommand.Parameters.AddWithValue("collection", document.Collection);
            versionCommand.Parameters.AddWithValue("source_key", document.SourceKey);
            if (await versionCommand.ExecuteScalarAsync(cancellationToken) is int stored && stored >= document.Version)
                throw new InvalidOperationException(
                    $"Document '{document.SourceKey}' is already at version {stored}; version {document.Version} is stale.");
        }

        await using (var upsert = new NpgsqlCommand(
            $"""
            INSERT INTO {_schema}.knowledge_documents
                (collection, source_key, document_id, version, content_hash, embedding_model, updated_at)
            VALUES (@collection, @source_key, @document_id, @version, @content_hash, @embedding_model, now())
            ON CONFLICT (collection, source_key) DO UPDATE SET
                document_id = EXCLUDED.document_id, version = EXCLUDED.version, content_hash = EXCLUDED.content_hash,
                embedding_model = EXCLUDED.embedding_model, updated_at = now();
            DELETE FROM {_schema}.knowledge_chunks WHERE collection = @collection AND source_key = @source_key;
            """, connection, transaction))
        {
            upsert.Parameters.AddWithValue("collection", document.Collection);
            upsert.Parameters.AddWithValue("source_key", document.SourceKey);
            upsert.Parameters.AddWithValue("document_id", document.DocumentId);
            upsert.Parameters.AddWithValue("version", document.Version);
            upsert.Parameters.AddWithValue("content_hash", document.ContentHash);
            upsert.Parameters.AddWithValue("embedding_model", document.EmbeddingModel);
            await upsert.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var batch = new NpgsqlBatch(connection, transaction))
        {
            foreach (var chunk in document.Chunks)
            {
                var insert = new NpgsqlBatchCommand(
                    $"""
                    INSERT INTO {_schema}.knowledge_chunks
                        (chunk_id, collection, source_key, document_id, document_version, ordinal, title, heading_path,
                         content, search_text, language, source_uri, access_kind, owner_user_id, vessel_id,
                         embedding_model, embedding)
                    VALUES (@chunk_id, @collection, @source_key, @document_id, @document_version, @ordinal, @title,
                            @heading_path, @content, @search_text, @language, @source_uri, @access_kind, @owner_user_id,
                            @vessel_id, @embedding_model, @embedding::vector)
                    """);
                insert.Parameters.AddWithValue("chunk_id", chunk.ChunkId);
                insert.Parameters.AddWithValue("collection", document.Collection);
                insert.Parameters.AddWithValue("source_key", document.SourceKey);
                insert.Parameters.AddWithValue("document_id", document.DocumentId);
                insert.Parameters.AddWithValue("document_version", document.Version);
                insert.Parameters.AddWithValue("ordinal", chunk.Ordinal);
                insert.Parameters.AddWithValue("title", document.Title);
                insert.Parameters.AddWithValue("heading_path", chunk.HeadingPath);
                insert.Parameters.AddWithValue("content", chunk.Text);
                insert.Parameters.AddWithValue("search_text", chunk.SearchText);
                insert.Parameters.AddWithValue("language", document.Language);
                insert.Parameters.Add(Nullable("source_uri", NpgsqlDbType.Text, document.SourceUri));
                insert.Parameters.AddWithValue("access_kind", (short)document.Access.Kind);
                insert.Parameters.Add(Nullable("owner_user_id", NpgsqlDbType.Bigint, document.Access.OwnerUserId));
                insert.Parameters.Add(Nullable("vessel_id", NpgsqlDbType.Bigint, document.Access.VesselId));
                insert.Parameters.AddWithValue("embedding_model", document.EmbeddingModel);
                insert.Parameters.AddWithValue("embedding", ToVectorLiteral(chunk.Embedding));
                batch.BatchCommands.Add(insert);
            }

            if (batch.BatchCommands.Count > 0) await batch.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> DeleteDocumentAsync(string collection, string sourceKey, CancellationToken cancellationToken)
    {
        await using var command = _dataSource.CreateCommand(
            $"DELETE FROM {_schema}.knowledge_documents WHERE collection = @collection AND source_key = @source_key");
        command.Parameters.AddWithValue("collection", collection);
        command.Parameters.AddWithValue("source_key", sourceKey);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<IReadOnlyList<IndexMatch>> VectorSearchAsync(
        string collection,
        ReadOnlyMemory<float> queryEmbedding,
        string embeddingModel,
        RetrievalScope scope,
        int limit,
        CancellationToken cancellationToken)
    {
        EnsureDimensions(queryEmbedding);
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var settings = new NpgsqlCommand(
            "SELECT set_config('hnsw.ef_search', @ef, true), set_config('hnsw.iterative_scan', 'relaxed_order', true)",
            connection, transaction))
        {
            settings.Parameters.AddWithValue("ef", _options.EfSearch.ToString(CultureInfo.InvariantCulture));
            await settings.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand(
            $"""
            SELECT {Columns}, 1 - (embedding <=> @query::vector) AS score
            FROM {_schema}.knowledge_chunks
            WHERE collection = @collection AND embedding_model = @embedding_model AND {ScopeFilter}
            ORDER BY embedding <=> @query::vector
            LIMIT @limit
            """, connection, transaction);
        command.Parameters.AddWithValue("query", ToVectorLiteral(queryEmbedding));
        command.Parameters.AddWithValue("collection", collection);
        command.Parameters.AddWithValue("embedding_model", embeddingModel);
        command.Parameters.AddWithValue("limit", limit);
        AddScope(command.Parameters, scope);

        var matches = await ReadMatchesAsync(command, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return matches;
    }

    public async Task<IReadOnlyList<IndexMatch>> KeywordSearchAsync(
        string collection, string normalizedQuery, RetrievalScope scope, int limit, CancellationToken cancellationToken)
    {
        // Tokens contain only letters and digits, so joining them cannot inject tsquery syntax. OR keeps recall;
        // ts_rank_cd still ranks chunks that match more terms higher.
        var terms = SearchTextNormalizer.Tokenize(normalizedQuery).Distinct().ToArray();
        if (terms.Length == 0) return Array.Empty<IndexMatch>();

        await using var command = _dataSource.CreateCommand(
            $"""
            SELECT {Columns}, ts_rank_cd(search_vector, query)::float8 AS score
            FROM {_schema}.knowledge_chunks, to_tsquery('simple', @terms) AS query
            WHERE collection = @collection AND search_vector @@ query AND {ScopeFilter}
            ORDER BY score DESC
            LIMIT @limit
            """);
        command.Parameters.AddWithValue("terms", string.Join(" | ", terms));
        command.Parameters.AddWithValue("collection", collection);
        command.Parameters.AddWithValue("limit", limit);
        AddScope(command.Parameters, scope);
        return await ReadMatchesAsync(command, cancellationToken);
    }

    private const string ScopeFilter =
        "((@include_public AND access_kind = 1) " +
        "OR (@user_id::bigint IS NOT NULL AND access_kind = 2 AND owner_user_id = @user_id::bigint) " +
        "OR (access_kind = 3 AND vessel_id = ANY(@vessel_ids)))";

    private static void AddScope(NpgsqlParameterCollection parameters, RetrievalScope scope)
    {
        parameters.AddWithValue("include_public", scope.IncludePublic);
        parameters.Add(Nullable("user_id", NpgsqlDbType.Bigint, scope.UserId));
        parameters.Add(new NpgsqlParameter("vessel_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = scope.VesselIds.ToArray() });
    }

    private static async Task<IReadOnlyList<IndexMatch>> ReadMatchesAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        var matches = new List<IndexMatch>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            matches.Add(new IndexMatch(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8), reader.GetDouble(9)));
        }

        return matches;
    }

    private void EnsureDimensions(ReadOnlyMemory<float> vector)
    {
        if (vector.Length != _options.Dimensions)
            throw new ArgumentException($"Expected a {_options.Dimensions}-dimensional vector, got {vector.Length}.");
    }

    internal static string ToVectorLiteral(ReadOnlyMemory<float> vector)
    {
        var text = new StringBuilder(vector.Length * 10).Append('[');
        var span = vector.Span;
        for (var i = 0; i < span.Length; i++)
        {
            if (!float.IsFinite(span[i])) throw new ArgumentException("Vectors must contain finite numbers only.");
            if (i > 0) text.Append(',');
            text.Append(span[i].ToString("R", CultureInfo.InvariantCulture));
        }

        return text.Append(']').ToString();
    }

    private static NpgsqlParameter Nullable(string name, NpgsqlDbType type, object? value)
        => new(name, type) { Value = value ?? DBNull.Value };
}
