using LamuFlix.Infrastructure.Persistence.Converters;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LamuFlix.Infrastructure.Persistence.Configurations;

public sealed class OutsideLibraryChoiceConfiguration : IEntityTypeConfiguration<OutsideLibraryChoiceRecord>
{
    public void Configure(EntityTypeBuilder<OutsideLibraryChoiceRecord> builder)
    {
        builder.ToTable(
            "outside_library_choices",
            table => table.HasCheckConstraint(
                "ck_outside_library_choices_choice",
                "choice in ('liked', 'watched', 'not-interested')"));
        builder.HasKey(choice => choice.TmdbId)
            .HasName("PK_outside_library_choices");
        builder.Property(choice => choice.TmdbId)
            .HasColumnName("tmdb_id")
            .ValueGeneratedNever()
            .IsRequired();
        builder.Property(choice => choice.Choice)
            .HasColumnName("choice")
            .HasColumnType("varchar(32)")
            .HasConversion(new OutsideLibraryChoiceConverter())
            .IsRequired();
        builder.Property(choice => choice.Title)
            .HasColumnName("title")
            .HasColumnType("text");
        builder.Property(choice => choice.ReleaseYear)
            .HasColumnName("release_year")
            .HasColumnType("integer");
        builder.Property(choice => choice.PosterPath)
            .HasColumnName("poster_path")
            .HasColumnType("text");
        builder.Property(choice => choice.RecordedAtUtc)
            .HasColumnName("recorded_at_utc")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
    }
}
