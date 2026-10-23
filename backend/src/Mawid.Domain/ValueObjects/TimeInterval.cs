namespace Mawid.Domain.ValueObjects;

public readonly record struct TimeInterval(TimeOnly Start, TimeOnly End);
