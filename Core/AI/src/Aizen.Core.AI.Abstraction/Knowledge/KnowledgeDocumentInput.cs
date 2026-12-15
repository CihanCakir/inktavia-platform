namespace Aizen.Core.AI.Abstraction.Knowledge;

/// <summary>A document handed to ingestion. <see cref="SourceKey"/> identifies it across versions.</summary>
/// <param name="Collection">Index partition, for example "marine-manuals". Lower-case letters, digits and '-'.</param>
/// <param name="SourceKey">Stable id from the owning system, for example "vessel-doc:9812" or "manual:volvo-d2-40".</param>
/// <param name="Title">Shown in citations.</param>
/// <param name="Content">Plain text or Markdown. Extraction from PDF and scanning happen before this point.</param>
/// <param name="Language">BCP-47 tag such as "tr" or "en"; used for filtering and evaluation, not for tokenizing.</param>
/// <param name="SourceUri">Optional link shown with the citation. Never a pre-signed or private URL.</param>
public sealed record KnowledgeDocumentInput(
    string Collection,
    string SourceKey,
    string Title,
    string Content,
    string Language,
    KnowledgeAccess Access,
    string? SourceUri = null);
