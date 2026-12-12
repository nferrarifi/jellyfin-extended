using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// ItemTrackPreference configuration.
/// </summary>
public class ItemTrackPreferenceConfiguration : IEntityTypeConfiguration<ItemTrackPreference>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<ItemTrackPreference> builder)
    {
        builder.HasKey(e => new { e.UserId, e.ItemId });
        builder.HasIndex(e => e.ItemId);
        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Item)
            .WithMany()
            .HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
