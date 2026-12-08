using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Prestige.Api.Domain;

namespace Prestige.Api.Data.Configurations;

public sealed class CatalogSourceConfiguration : IEntityTypeConfiguration<CatalogSource>
{
    public void Configure(EntityTypeBuilder<CatalogSource> builder)
    {
        builder.ToTable("CatalogSource", table =>
        {
            table.HasCheckConstraint("CK_CatalogSource_Item", """
                ("ItemType" = 'track' AND "TrackId" = "ItemId" AND "TrackId" IS NOT NULL AND "AlbumId" IS NULL AND "ArtistId" IS NULL) OR
                ("ItemType" = 'album' AND "AlbumId" = "ItemId" AND "AlbumId" IS NOT NULL AND "TrackId" IS NULL AND "ArtistId" IS NULL) OR
                ("ItemType" = 'artist' AND "ArtistId" = "ItemId" AND "ArtistId" IS NOT NULL AND "TrackId" IS NULL AND "AlbumId" IS NULL)
                """);
            table.HasCheckConstraint("CK_CatalogSource_Position", """
                ("ItemType" = 'track' AND "DiscNumber" IS NOT NULL AND "DiscNumber" > 0 AND "TrackNumber" IS NOT NULL AND "TrackNumber" > 0) OR
                ("ItemType" <> 'track' AND "DiscNumber" IS NULL AND "TrackNumber" IS NULL)
                """);
        });
        builder.HasKey(source => new { source.Provider, source.ItemType, source.ExternalId });
        builder.Property(source => source.Provider).HasMaxLength(32);
        builder.Property(source => source.ItemType).HasMaxLength(6);
        builder.Property(source => source.ExternalId).HasMaxLength(100);
        builder.Property(source => source.ItemId).HasMaxLength(50);
        builder.Property(source => source.SourceUrl).HasMaxLength(255);
        builder.Property(source => source.License).HasMaxLength(32);
        builder.Property(source => source.ContentHash).HasMaxLength(64);
        builder.HasIndex(source => new { source.Provider, source.ItemType, source.ItemId }).IsUnique();
        builder.HasOne<Track>().WithMany().HasForeignKey(source => source.TrackId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Album>().WithMany().HasForeignKey(source => source.AlbumId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Artist>().WithMany().HasForeignKey(source => source.ArtistId).OnDelete(DeleteBehavior.Restrict);
    }
}
