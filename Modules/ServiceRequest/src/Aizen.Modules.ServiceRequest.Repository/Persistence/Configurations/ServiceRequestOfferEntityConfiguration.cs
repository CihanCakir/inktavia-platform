using Aizen.Modules.ServiceRequest.Domain.Entities.Offer;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.ServiceRequest.Repository.Persistence.Configurations;

public sealed class ServiceRequestOfferEntityConfiguration : IEntityTypeConfiguration<ServiceRequestOfferEntity>
{
    public void Configure(EntityTypeBuilder<ServiceRequestOfferEntity> builder)
    {
        builder.ToTable("service_request_offers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TotalAmount).IsRequired().HasPrecision(18, 4);
        // BE-S11a — offer pricing nature; stored as int, default FixedPrice (=1) for every existing row → behaviour unchanged.
        builder.Property(x => x.OfferType).IsRequired().HasConversion<int>().HasDefaultValue(Aizen.Modules.ServiceRequest.Abstraction.Enum.OfferType.FixedPrice);
        builder.Property(x => x.CurrencyCode).IsRequired().HasMaxLength(10);
        builder.Property(x => x.Description).HasMaxLength(4000);
        builder.Property(x => x.ProviderNotes).HasMaxLength(2000);
        builder.Property(x => x.RejectionReason).HasMaxLength(1000);
        builder.Property(x => x.WithdrawalReason).HasMaxLength(1000);

        // Totals (computed by calculation service)
        builder.Property(x => x.Subtotal).HasPrecision(18, 2);
        builder.Property(x => x.TaxTotal).HasPrecision(18, 2);
        builder.Property(x => x.DiscountTotal).HasPrecision(18, 2);
        builder.Property(x => x.GrandTotal).HasPrecision(18, 2);

        // Per-category totals
        builder.Property(x => x.ServiceTotal).HasPrecision(18, 2);
        builder.Property(x => x.ProductTotal).HasPrecision(18, 2);
        builder.Property(x => x.LaborTotal).HasPrecision(18, 2);
        builder.Property(x => x.InstallationTotal).HasPrecision(18, 2);
        builder.Property(x => x.InspectionTotal).HasPrecision(18, 2);
        builder.Property(x => x.DeliveryTotal).HasPrecision(18, 2);
        builder.Property(x => x.EmergencyFeeTotal).HasPrecision(18, 2);
        builder.Property(x => x.OtherTotal).HasPrecision(18, 2);

        // ── Line economics aggregate (BE-S1) ───────────────────────────────────
        builder.Property(x => x.CommissionBaseTotal).HasPrecision(18, 4).IsRequired().HasDefaultValue(0m);

        // ── Customer discount funding aggregate (BE-S6) ──
        builder.Property(x => x.TotalCustomerDiscount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);
        builder.Property(x => x.TotalPlatformFundedDiscount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);
        builder.Property(x => x.TotalProviderFundedDiscount).HasPrecision(18, 2).IsRequired().HasDefaultValue(0m);

        // Phase-1 distance snapshot (nullable; matches the per-line travel distance precision).
        builder.Property(x => x.DistanceKm).HasPrecision(12, 3);

        // Commercial terms
        builder.Property(x => x.DepositValue).HasPrecision(18, 2);
        builder.Property(x => x.PaymentTermsNote).HasMaxLength(2000);
        builder.Property(x => x.WarrantyNote).HasMaxLength(2000);

        // Concurrency token — PostgreSQL xmin
        // UseXminAsConcurrencyToken() was removed from the Npgsql EF provider; this reproduces it exactly —
        // a shadow uint property mapped to the PostgreSQL system column xmin, configured as the row version.
        builder.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();

        builder.HasIndex(x => x.ServiceRequestId);
        builder.HasIndex(x => x.ProviderProfileId);
        builder.HasIndex(x => x.Status);
        builder.HasMany(x => x.Items).WithOne(x => x.Offer).HasForeignKey(x => x.ServiceRequestOfferId).OnDelete(DeleteBehavior.Cascade);

        // BE-S3b — offer-level FX rate snapshots (one per non-TRY source currency), replaced on re-submit.
        builder.HasMany(x => x.FxSnapshots).WithOne(x => x.Offer).HasForeignKey(x => x.ServiceRequestOfferId).OnDelete(DeleteBehavior.Cascade);
    }
}
