using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// ItemMatchSuggestion configuration.
/// </summary>
public class ItemMatchSuggestionConfiguration : IEntityTypeConfiguration<ItemMatchSuggestion>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<ItemMatchSuggestion> builder)
    {
        builder.HasKey(e => e.ItemId);
        builder.HasOne(e => e.Item)
            .WithMany()
            .HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
