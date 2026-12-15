using Aizen.Core.AI.Abstraction.Embeddings;
using Aizen.Core.AI.Abstraction.Knowledge;
using Aizen.Core.AI.Abstraction.Retrieval;
using Aizen.Core.AI.Knowledge;
using Aizen.Core.AI.Retrieval;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class KnowledgePipelineTests
{
    private const string Collection = "marine-manuals";

    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly HashingEmbeddingService _embeddings = new();

    private KnowledgeIngestionService Ingestion(Action<Abstraction.Settings.AizenAiOptions>? configure = null)
        => new(_index, _embeddings, new MarkdownTextChunker(), TestOptions.Create(configure));

    private HybridKnowledgeRetriever Retriever(Action<Abstraction.Settings.AizenAiOptions>? configure = null)
        => new(_index, _embeddings, TestOptions.Create(configure));

    private static KnowledgeDocumentInput Doc(string key, string title, string content, KnowledgeAccess? access = null)
        => new(Collection, key, title, content, "tr", access ?? KnowledgeAccess.Public);

    // ── Ingestion ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task New_document_is_chunked_embedded_and_stored_as_version_one()
    {
        var result = await Ingestion().IngestAsync(
            Doc("manual:impeller", "Impeller bakımı", "# Değişim\nİmpeller her sezon değiştirilir.\n\n# Kontrol\nKanat çatlağı aranır."),
            CancellationToken.None);

        result.Status.Should().Be(IngestionStatus.Created);
        result.Version.Should().Be(1);
        result.ChunkCount.Should().Be(2);
        _embeddings.Inputs.Should().OnlyContain(i => i.Purpose == EmbeddingPurpose.Document && i.Text.StartsWith("Impeller bakımı\n"));
        _embeddings.Inputs[1].Text.Should().Contain("Kontrol");
    }

    [Fact]
    public async Task Same_content_is_not_embedded_again()
    {
        var ingestion = Ingestion();
        var doc = Doc("manual:a", "Başlık", "İçerik metni.");
        var first = await ingestion.IngestAsync(doc, CancellationToken.None);
        var calls = _embeddings.Calls;

        var second = await ingestion.IngestAsync(doc with { Content = "İçerik metni.\r\n" }, CancellationToken.None);

        second.Should().Be(first with { ChunkCount = 0, Status = IngestionStatus.Unchanged });
        _embeddings.Calls.Should().Be(calls);
    }

    [Fact]
    public async Task Changed_content_creates_a_new_version_that_replaces_the_old_chunks()
    {
        var ingestion = Ingestion();
        var first = await ingestion.IngestAsync(Doc("manual:a", "Başlık", "Eski prosedür anlatımı."), CancellationToken.None);
        var second = await ingestion.IngestAsync(Doc("manual:a", "Başlık", "Yeni prosedür anlatımı."), CancellationToken.None);

        second.Status.Should().Be(IngestionStatus.Updated);
        second.DocumentId.Should().Be(first.DocumentId);
        second.Version.Should().Be(2);

        var hits = await Retriever().RetrieveAsync(new RetrievalRequest(Collection, "eski prosedür", RetrievalScope.PublicOnly), CancellationToken.None);
        hits.Hits.Should().OnlyContain(h => h.DocumentVersion == 2 && !h.Text.Contains("Eski"));
    }

    [Fact]
    public async Task A_new_embedding_model_forces_re_embedding()
    {
        await Ingestion().IngestAsync(Doc("manual:a", "Başlık", "Metin."), CancellationToken.None);
        var other = new HashingEmbeddingService("other-model", 64);

        var result = await new KnowledgeIngestionService(_index, other, new MarkdownTextChunker(), TestOptions.Create())
            .IngestAsync(Doc("manual:a", "Başlık", "Metin."), CancellationToken.None);

        result.Status.Should().Be(IngestionStatus.Updated);
        other.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Retracted_document_can_no_longer_be_retrieved()
    {
        await Ingestion().IngestAsync(Doc("manual:a", "Antifouling", "Zehirli boya iki yılda bir yenilenir."), CancellationToken.None);

        (await Ingestion().RetractAsync(Collection, "manual:a", CancellationToken.None)).Should().BeTrue();
        var result = await Retriever().RetrieveAsync(new RetrievalRequest(Collection, "antifouling boya", RetrievalScope.PublicOnly), CancellationToken.None);

        result.HasEvidence.Should().BeFalse();
        result.Hits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Marine Manuals", "k")]
    [InlineData("marine_manuals", "k")]
    [InlineData("marine-manuals", "")]
    public async Task Invalid_keys_are_rejected(string collection, string sourceKey)
    {
        var act = () => Ingestion().IngestAsync(
            new KnowledgeDocumentInput(collection, sourceKey, "t", "c", "tr", KnowledgeAccess.Public), CancellationToken.None);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Oversized_content_is_rejected_before_embedding()
    {
        var act = () => Ingestion(o => o.Ingestion.MaxContentChars = 10)
            .IngestAsync(Doc("manual:a", "t", new string('a', 11)), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
        _embeddings.Calls.Should().Be(0);
    }

    // ── Access scope ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Private_documents_are_only_returned_to_their_scope()
    {
        var ingestion = Ingestion();
        await ingestion.IngestAsync(Doc("public:1", "Genel yakıt filtresi", "Yakıt filtresi 250 saatte bir değişir."), CancellationToken.None);
        await ingestion.IngestAsync(Doc("owner:42", "Ahmet'in notu", "Yakıt filtresi geçen ay değişti.", KnowledgeAccess.ForOwner(42)), CancellationToken.None);
        await ingestion.IngestAsync(Doc("vessel:7", "Tekne 7 servis kaydı", "Yakıt filtresi bu teknede ters takılmıştı.", KnowledgeAccess.ForVessel(7)), CancellationToken.None);

        async Task<string[]> Keys(RetrievalScope scope)
            => (await Retriever().RetrieveAsync(new RetrievalRequest(Collection, "yakıt filtresi", scope, 10), CancellationToken.None))
                .Hits.Select(h => h.SourceKey).OrderBy(k => k).ToArray();

        (await Keys(RetrievalScope.PublicOnly)).Should().Equal("public:1");
        (await Keys(new RetrievalScope(42))).Should().Equal("owner:42", "public:1");
        (await Keys(new RetrievalScope(43, new long[] { 7 }))).Should().Equal("public:1", "vessel:7");
        (await Keys(new RetrievalScope(42, new long[] { 7 }, includePublic: false))).Should().Equal("owner:42", "vessel:7");
        (await Keys(new RetrievalScope(99, new long[] { 8 }, includePublic: false))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    public void Scope_rejects_invalid_ids(long id)
    {
        Action user = () => _ = new RetrievalScope(id);
        Action vessel = () => _ = new RetrievalScope(1, new[] { id });
        user.Should().Throw<ArgumentOutOfRangeException>();
        vessel.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Vectors_from_another_model_are_never_compared()
    {
        await Ingestion().IngestAsync(Doc("manual:a", "Pervane", "Pervane balansı."), CancellationToken.None);

        var matches = await _index.VectorSearchAsync(
            Collection, new float[64], "different-model", RetrievalScope.PublicOnly, 10, CancellationToken.None);

        matches.Should().BeEmpty();
    }

    // ── Hybrid retrieval ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Keyword_and_vector_hits_are_fused_and_numbered()
    {
        var ingestion = Ingestion();
        await ingestion.IngestAsync(Doc("m:impeller", "Impeller", "Deniz suyu pompası impeller değişimi."), CancellationToken.None);
        await ingestion.IngestAsync(Doc("m:anode", "Anot", "Çinko anot korozyona karşı korur."), CancellationToken.None);
        await ingestion.IngestAsync(Doc("m:oil", "Yağ", "Motor yağı ve filtre değişimi."), CancellationToken.None);

        var result = await Retriever().RetrieveAsync(
            new RetrievalRequest(Collection, "IMPELLER degisimi", RetrievalScope.PublicOnly, 2), CancellationToken.None);

        result.HasEvidence.Should().BeTrue();
        result.Hits.Should().HaveCount(2);
        result.Hits[0].SourceKey.Should().Be("m:impeller");
        result.Hits[0].KeywordRank.Should().Be(1);
        result.Hits[0].VectorRank.Should().Be(1);
        result.Hits.Select(h => h.Marker).Should().Equal("S1", "S2");
        result.Hits.Should().BeInDescendingOrder(h => h.FusedScore);
        _embeddings.Inputs.Last().Purpose.Should().Be(EmbeddingPurpose.Query);
    }

    [Fact]
    public async Task Weak_vector_only_matches_are_not_evidence()
    {
        await Ingestion().IngestAsync(Doc("m:a", "Yelken", "Yelken bezi bakımı."), CancellationToken.None);

        var result = await Retriever(o => o.Retrieval.MinVectorScore = 0.99)
            .RetrieveAsync(new RetrievalRequest(Collection, "tamamen alakasız soru", RetrievalScope.PublicOnly), CancellationToken.None);

        result.HasEvidence.Should().BeFalse();
        result.Hits.Should().BeEmpty();
    }

    [Fact]
    public async Task Keyword_matches_can_be_excluded_from_evidence()
    {
        await Ingestion().IngestAsync(Doc("m:a", "Yelken", "Yelken bezi bakımı."), CancellationToken.None);

        var result = await Retriever(o => { o.Retrieval.MinVectorScore = 1.01; o.Retrieval.KeywordMatchIsEvidence = false; })
            .RetrieveAsync(new RetrievalRequest(Collection, "yelken", RetrievalScope.PublicOnly), CancellationToken.None);

        result.HasEvidence.Should().BeFalse();
    }

    [Fact]
    public async Task One_document_cannot_take_every_slot()
    {
        var ingestion = Ingestion(o => o.Chunking = new ChunkingOptions { MaxChars = 200, OverlapChars = 0 });
        var longManual = string.Join("\n\n", Enumerable.Range(1, 8).Select(i => $"# Bölüm {i}\nSintine pompası kontrol adımı {i}."));
        await ingestion.IngestAsync(Doc("m:long", "Sintine el kitabı", longManual), CancellationToken.None);
        await ingestion.IngestAsync(Doc("m:short", "Sintine notu", "Sintine pompası şamandıra kontrolü."), CancellationToken.None);

        var result = await Retriever().RetrieveAsync(
            new RetrievalRequest(Collection, "sintine pompası kontrol", RetrievalScope.PublicOnly, 5), CancellationToken.None);

        result.Hits.Count(h => h.SourceKey == "m:long").Should().Be(2);
        result.Hits.Should().Contain(h => h.SourceKey == "m:short");
    }

    [Theory]
    [InlineData("", 5)]
    [InlineData("soru", 0)]
    [InlineData("soru", 51)]
    public async Task Invalid_requests_are_rejected(string query, int topK)
    {
        var act = () => Retriever().RetrieveAsync(new RetrievalRequest(Collection, query, RetrievalScope.PublicOnly, topK), CancellationToken.None);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void Reciprocal_rank_fusion_rewards_agreement()
    {
        var scores = ReciprocalRankFusion.Fuse(new[] { new[] { "a", "b", "c" }, new[] { "c", "a" } }, 60);

        scores["a"].Should().BeApproximately(1.0 / 61 + 1.0 / 62, 1e-12);
        scores["c"].Should().BeApproximately(1.0 / 63 + 1.0 / 61, 1e-12);
        scores["b"].Should().BeApproximately(1.0 / 62, 1e-12);
        scores.OrderByDescending(x => x.Value).Select(x => x.Key).Should().Equal("a", "c", "b");
    }
}
