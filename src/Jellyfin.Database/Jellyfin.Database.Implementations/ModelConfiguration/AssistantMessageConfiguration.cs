using Jellyfin.Database.Implementations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Jellyfin.Database.Implementations.ModelConfiguration;

/// <summary>
/// AssistantMessage configuration.
/// </summary>
public class AssistantMessageConfiguration : IEntityTypeConfiguration<AssistantMessage>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<AssistantMessage> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedOnAdd();
        builder.HasIndex(e => new { e.ConversationId, e.Id });
    }
}
