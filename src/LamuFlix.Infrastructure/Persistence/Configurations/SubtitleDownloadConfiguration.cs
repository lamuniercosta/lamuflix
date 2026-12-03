using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LamuFlix.Infrastructure.Persistence.Configurations;

public sealed class SubtitleDownloadConfiguration : IEntityTypeConfiguration<SubtitleDownloadRecord>
{
    public void Configure(EntityTypeBuilder<SubtitleDownloadRecord> builder)
    {
        builder.ToTable("subtitle_downloads");
        builder.HasKey(record => new { record.MovieId, record.RelativePath })
            .HasName("PK_subtitle_downloads");
        builder.Property(record => record.MovieId)
            .HasColumnName("movie_id")
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(record => record.RelativePath)
            .HasColumnName("relative_path")
            .IsRequired();
        builder.Property(record => record.ProviderId)
            .HasColumnName("provider_id")
            .IsRequired();
        builder.Property(record => record.ReleaseName)
            .HasColumnName("release_name");
        builder.Property(record => record.Language)
            .HasColumnName("language")
            .IsRequired();
        builder.Property(record => record.MatchesMovieHash)
            .HasColumnName("matches_movie_hash")
            .IsRequired();
        builder.Property(record => record.MatchPercent)
            .HasColumnName("match_percent");
        builder.Property(record => record.DownloadedAtUtc)
            .HasColumnName("downloaded_at_utc")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
    }
}
