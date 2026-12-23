using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.ServiceRequest.Repository.Persistence;

// A snapshot of the published event. An acknowledgement deletes the payload.
// Reuse the same event identity if RabbitMQ confirms but the process dies before deletion.
public sealed class PublishedRequestOutbox
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public required string Payload { get; init; }
    public DateTime AvailableUtc { get; init; } = DateTime.UtcNow;
    public Guid? Lease { get; init; }
    public int Attempts { get; init; }
}

public sealed class PublishedRequestOutboxMapping : IEntityTypeConfiguration<PublishedRequestOutbox>
{
    public void Configure(EntityTypeBuilder<PublishedRequestOutbox> row)
    {
        row.ToTable("published_request_outbox", "servicerequest");
        row.HasKey(x => x.EventId);
        row.Property(x => x.EventId).ValueGeneratedNever();
        row.Property(x => x.Payload).IsRequired();
        row.HasIndex(x => new { x.AvailableUtc, x.EventId });
    }
}
