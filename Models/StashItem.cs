using System;

namespace MoonUI;

public enum StashItemType
{
    Text,
    File
}

public sealed class StashItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public StashItemType Type { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
}
