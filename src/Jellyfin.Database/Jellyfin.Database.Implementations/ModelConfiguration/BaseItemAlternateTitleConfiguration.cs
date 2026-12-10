using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// BaseItemAlternateTitle configuration.
/// </summary>
public class BaseItemAlternateTitleConfiguration : IEntityTypeConfiguration<BaseItemAlternateTitle>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<BaseItemAlternateTitle> builder)
    {
        builder.HasKey(e => new { e.ItemId, e.Title });
        builder.HasOne(e => e.Item)
            .WithMany(e => e.AlternateTitles)
            .HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
