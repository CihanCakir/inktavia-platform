namespace Aizen.Core.AI.Postgres;

/// <summary>Bound from <c>AizenAI:PgVector</c>.</summary>
public sealed class PgVectorOptions
{
    public const string SectionName = "AizenAI:PgVector";

    /// <summary>Connection string of a PostgreSQL that has the pgvector extension (0.8 or later).</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Schema of the two knowledge tables; interpolated into SQL, so it is validated.</summary>
    public string Schema { get; set; } = "ai_knowledge";

    /// <summary>Vector size of the embedding model. Changing it needs a new schema or a re-index.</summary>
    public int Dimensions { get; set; } = 1024;

    /// <summary>HNSW candidate list per query; higher improves recall and costs latency.</summary>
    public int EfSearch { get; set; } = 100;
}
