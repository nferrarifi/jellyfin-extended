using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// HiddenHomeItem configuration.
/// </summary>
public class HiddenHomeItemConfiguration : IEntityTypeConfiguration<HiddenHomeItem>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<HiddenHomeItem> builder)
    {
        builder.HasKey(e => new { e.UserId, e.ItemId, e.List });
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
