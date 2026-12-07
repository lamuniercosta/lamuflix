using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LamuFlix.Infrastructure.Persistence.Configurations;

public sealed class MarkedTitleRecommendationConfiguration : IEntityTypeConfiguration<MarkedTitleRecommendationRecord>
{
    public void Configure(EntityTypeBuilder<MarkedTitleRecommendationRecord> builder)
    {
        builder.ToTable("marked_title_recommendations");
        builder.HasKey(record => new { record.MarkedTmdbId, record.RecommendedTmdbId })
            .HasName("PK_marked_title_recommendations");
        builder.Property(record => record.MarkedTmdbId)
            .HasColumnName("marked_tmdb_id")
            .HasColumnType("integer")
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(record => record.RecommendedTmdbId)
            .HasColumnName("recommended_tmdb_id")
            .HasColumnType("integer")
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(record => record.Title)
            .HasColumnName("title")
            .HasColumnType("text")
            .IsRequired();
        builder.Property(record => record.ReleaseYear)
            .HasColumnName("release_year")
            .HasColumnType("integer");
        builder.Property(record => record.PosterPath)
            .HasColumnName("poster_path")
            .HasColumnType("text");
    }
}
