namespace CloudflareOne_Fluent.Services;

internal sealed class PauseSchedule
{
    internal DateTimeOffset? Until { get; private set; }
    internal bool IsActive => Until.HasValue;
    internal void Start(DateTimeOffset now, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(1)) throw new ArgumentOutOfRangeException(nameof(duration));
        Until = now + duration;
    }
    internal bool IsDue(DateTimeOffset now) => Until is { } deadline && now >= deadline;
    internal void Cancel() => Until = null;
}
