# Aizen.Core.AI

Reusable AI building blocks for Aizen modules: knowledge ingestion and hybrid retrieval with citations, a
provider-neutral model gateway, versioned prompts, redaction of personal data, and cost/budget accounting.

| Project | Depends on | Purpose |
|---|---|---|
| `Aizen.Core.AI.Abstraction` | nothing | Contracts and options. Modules reference only this. |
| `Aizen.Core.AI` | Abstraction, Microsoft.Extensions 8.0 | Chunker, in-memory index, ingestion, hybrid retriever (RRF), grounding and citation check, prompt catalog, redactor, cost and budget, structured output parser, retrieval evaluator. |
| `Aizen.Core.AI.Postgres` | Npgsql | pgvector index (HNSW cosine + `tsvector`), scope filter inside SQL, schema script. |
| `Aizen.Core.AI.Gateway` | Microsoft.Extensions.AI.Abstractions | `IChatClient` decorator (budget, redaction, timeout, invocation record) and `IAizenEmbeddingService` over `IEmbeddingGenerator`. |

## Wiring

```csharp
builder.Services
    .AddAizenAI(builder.Configuration)                            // AizenAI section
    .AddAizenAIPgVectorKnowledgeIndex(builder.Configuration)      // AizenAI:PgVector
    .AddAizenAIGateway(builder.Configuration)                     // AizenAI:Gateway
    .AddAizenAIEmbeddings(sp => /* provider IEmbeddingGenerator<string, Embedding<float>> */)
    .AddAizenAIChatClient(sp => /* provider IChatClient */)
    .AddAizenAIPrompt(new PromptTemplate("mi.assessment", 1, "..."));
```

Run `PgVectorSchema.CreateScript(options)` once with a role that may `CREATE EXTENSION vector`.

## Rules the code enforces

- Access scope (`RetrievalScope`) is applied inside the index query, before ranking.
- Vectors are only compared with vectors from the same embedding model.
- No hit above the evidence threshold → `HasEvidence = false`; callers answer "no source found".
- Prompt rendering fails on missing or unused placeholders; published versions are immutable.
- Model output that is meant to be JSON is parsed strictly; an invalid result must not trigger a tool call.
- Every model call writes one `AiInvocationRecord` (no prompt or answer text), including failures.

## Tests

`tests/Aizen.Core.AI.UnitTests` runs without network or models (deterministic hashing embedder). The pgvector
round-trip test runs only when `AIZEN_AI_PGVECTOR_CONNECTION` points at a disposable database with pgvector 0.8+.

Verified with: `Microsoft.Extensions.AI.Abstractions` 10.11.0, `System.Text.Json` 10.0.13, `Npgsql` 8.0.4
(real `dotnet restore`/`build`/`test` on `net9.0`; all four projects compile, 92 passed + 1 skipped without
pgvector, 8 passed + 0 skipped against `pgvector/pgvector:pg16`).

Design and roadmap: `inktavia-docs/Semantic/` (private).
