using Microsoft.EntityFrameworkCore;
using Prestige.Api.Data.Configurations;
using Prestige.Api.Domain;

namespace Prestige.Api.Data
{
    public class PrestigeContext : DbContext
    {
        public PrestigeContext(DbContextOptions<PrestigeContext> options)
            : base(options)
        {
        }

        protected PrestigeContext(DbContextOptions options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<UserIdentity> UserIdentities { get; set; }
        public DbSet<CollectionEntry> CollectionEntries { get; set; }
        public DbSet<CatalogSource> CatalogSources { get; set; }
        public DbSet<Track> Tracks { get; set; }
        public DbSet<Album> Albums { get; set; }
        public DbSet<Artist> Artists { get; set; }
        public DbSet<UserTrack> UserTracks { get; set; }
        public DbSet<UserAlbum> UserAlbums { get; set; }
        public DbSet<UserArtist> UserArtists { get; set; }
        public DbSet<Image> Images { get; set; }
        public DbSet<Friendship> Friendships { get; set; }
        public DbSet<ImportHistory> ImportHistories { get; set; }
        public DbSet<UserConsent> UserConsents { get; set; }
        public DbSet<ConsentEvent> ConsentEvents { get; set; }
        public DbSet<Rating> Ratings { get; set; }
        public DbSet<RatingCategory> RatingCategories { get; set; }
        public DbSet<RatingComparison> RatingComparisons { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (Database.IsSqlServer()) modelBuilder.Ignore<CatalogSource>();
            else modelBuilder.ApplyConfiguration(new CatalogSourceConfiguration());
            modelBuilder.ApplyConfiguration(new UserConfiguration());
            modelBuilder.ApplyConfiguration(new UserIdentityConfiguration());
            if (Database.IsSqlServer())
            {
                // Account deletion is a Catalog/PostgreSQL feature; preserve the legacy model.
                modelBuilder.Entity<UserIdentity>().Property(identity => identity.UserId).IsRequired();
                modelBuilder.Entity<UserIdentity>().HasOne(identity => identity.User).WithMany()
                    .HasForeignKey(identity => identity.UserId).OnDelete(DeleteBehavior.Cascade);
            }
            modelBuilder.ApplyConfiguration(new CollectionEntryConfiguration());
            modelBuilder.ApplyConfiguration(new UserTrackConfiguration());
            modelBuilder.ApplyConfiguration(new UserAlbumConfiguration());
            modelBuilder.ApplyConfiguration(new UserArtistConfiguration());
            modelBuilder.ApplyConfiguration(new TrackConfiguration());
            modelBuilder.ApplyConfiguration(new AlbumConfiguration());
            modelBuilder.ApplyConfiguration(new ArtistConfiguration());
            modelBuilder.ApplyConfiguration(new ImageConfiguration());
            modelBuilder.ApplyConfiguration(new FriendshipConfiguration());
            modelBuilder.ApplyConfiguration(new ImportHistoryConfiguration());
            modelBuilder.ApplyConfiguration(new UserConsentConfiguration());
            modelBuilder.ApplyConfiguration(new ConsentEventConfiguration());
            modelBuilder.ApplyConfiguration(new RatingConfiguration());
            modelBuilder.ApplyConfiguration(new RatingCategoryConfiguration());
            modelBuilder.ApplyConfiguration(new RatingComparisonConfiguration());
            if (!Database.IsSqlServer())
            {
                // Enforce ownership even for an in-flight request that outlives account deletion.
                modelBuilder.Entity<UserConsent>().HasOne<User>().WithOne()
                    .HasForeignKey<UserConsent>(consent => consent.UserId).OnDelete(DeleteBehavior.Cascade);
                modelBuilder.Entity<ImportHistory>().HasOne<User>().WithMany()
                    .HasForeignKey(history => history.UserId).OnDelete(DeleteBehavior.Cascade);
            }
        }
    }
}
