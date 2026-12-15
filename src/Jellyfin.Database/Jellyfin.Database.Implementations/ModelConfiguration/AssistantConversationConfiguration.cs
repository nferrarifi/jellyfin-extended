using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// AssistantConversation configuration.
/// </summary>
public class AssistantConversationConfiguration : IEntityTypeConfiguration<AssistantConversation>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AssistantConversation> builder)
    {
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => new { e.UserId, e.ItemId }).IsUnique();
        builder.HasIndex(e => new { e.UserId, e.SeriesId });
        builder.HasIndex(e => new { e.UserId, e.SeasonId });
        builder.HasIndex(e => e.ItemId);
        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Item)
            .WithMany()
            .HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Messages)
            .WithOne(e => e.Conversation)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
