using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Knowledge;
using Aizen.Core.AI.Postgres;
using Aizen.Core.AI.Retrieval;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Aizen.Core.AI.UnitTests;

public sealed class PgVectorTests
{
    [Fact]
    public void Vectors_are_written_in_invariant_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try
        {
            PgVectorKnowledgeIndex.ToVectorLiteral(new[] { 0.5f, -1.25f, 3f }).Should().Be("[0.5,-1.25,3]");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Non_finite_values_are_rejected(float value)
    {
        var act = () => PgVectorKnowledgeIndex.ToVectorLiteral(new[] { value });
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Schema_script_uses_the_configured_dimensions()
        => PgVectorSchema.CreateScript(new PgVectorOptions { Schema = "ai_knowledge", Dimensions = 1024 })
            .Should().Contain("vector(1024)").And.Contain("USING hnsw (embedding vector_cosine_ops)");

    [Theory]
    [InlineData("ai_knowledge\"; DROP TABLE x; --", 1024)]
    [InlineData("AI", 1024)]
    [InlineData("ai_knowledge", 2001)]
    public void Schema_script_rejects_unsafe_options(string schema, int dimensions)
    {
        var act = () => PgVectorSchema.CreateScript(new PgVectorOptions { Schema = schema, Dimensions = dimensions });
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Runs only when AIZEN_AI_PGVECTOR_CONNECTION points at a disposable database with pgvector 0.8+.</summary>
    [PgVectorFact]
    public async Task Round_trip_against_a_real_pgvector_database()
    {
        var options = new PgVectorOptions
        {
            ConnectionString = Environment.GetEnvironmentVariable(PgVectorFactAttribute.Variable)!,
            Schema = $"ai_test_{Guid.NewGuid():N}"[..20],
            Dimensions = 64,
        };
        await using var dataSource = NpgsqlDataSource.Create(options.ConnectionString);
        await PgVectorSchema.EnsureCreatedAsync(dataSource, options, default);
        try
        {
            var index = new PgVectorKnowledgeIndex(dataSource, Options.Create(options));
            var embeddings = new HashingEmbeddingService();
            var ingestion = new KnowledgeIngestionService(index, embeddings, new MarkdownTextChunker(), TestOptions.Create());
            var retriever = new HybridKnowledgeRetriever(index, embeddings, TestOptions.Create());

            await ingestion.IngestAsync(new KnowledgeDocumentInput("manuals", "m:impeller", "Impeller", "Deniz suyu pompası impeller değişimi.", "tr", KnowledgeAccess.Public), default);
            await ingestion.IngestAsync(new KnowledgeDocumentInput("manuals", "v:7", "Tekne 7", "Impeller geçen sezon değişti.", "tr", KnowledgeAccess.ForVessel(7)), default);
            var updated = await ingestion.IngestAsync(new KnowledgeDocumentInput("manuals", "m:impeller", "Impeller", "Impeller her sezon değişir.", "tr", KnowledgeAccess.Public), default);

            var publicOnly = await retriever.RetrieveAsync(new RetrievalRequest("manuals", "impeller değişimi", RetrievalScope.PublicOnly), default);
            var withVessel = await retriever.RetrieveAsync(new RetrievalRequest("manuals", "impeller değişimi", new RetrievalScope(1, new long[] { 7 })), default);

            updated.Version.Should().Be(2);
            publicOnly.Hits.Should().ContainSingle().Which.DocumentVersion.Should().Be(2);
            withVessel.Hits.Select(h => h.SourceKey).Should().BeEquivalentTo("m:impeller", "v:7");

            (await ingestion.RetractAsync("manuals", "m:impeller", default)).Should().BeTrue();
            (await retriever.RetrieveAsync(new RetrievalRequest("manuals", "impeller", RetrievalScope.PublicOnly), default)).HasEvidence.Should().BeFalse();
        }
        finally
        {
            await using var drop = dataSource.CreateCommand($"DROP SCHEMA \"{options.Schema}\" CASCADE");
            await drop.ExecuteNonQueryAsync();
        }
    }
}

public sealed class PgVectorFactAttribute : FactAttribute
{
    public const string Variable = "AIZEN_AI_PGVECTOR_CONNECTION";

    public PgVectorFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to a disposable PostgreSQL database with pgvector 0.8+ to run this test.";
    }
}
