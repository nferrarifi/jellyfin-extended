using System;
using Jellyfin.Database.Implementations.Enums;

namespace Jellyfin.Database.Implementations.Entities;

/// <summary>
/// An item a user removed from one of their home page lists, such as Continue Watching or Next Up. The item is left
/// out of that list until the user starts or finishes watching it again.
/// </summary>
public class HiddenHomeItem
{
    /// <summary>
    /// Gets or Sets the id of the user who hid the item.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or Sets the user who hid the item.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets or Sets the id of the hidden item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or Sets the hidden item.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or Sets the list the item was removed from.
    /// </summary>
    public HomeListKind List { get; set; }

    /// <summary>
    /// Gets or Sets the date the item was hidden.
    /// </summary>
    public DateTime DateHidden { get; set; }
}
