namespace AlFariq.Domain;

/// <summary>
/// Les dates de la synchronisation (US-022) sont comparées à la microseconde, la précision de PostgreSQL : sans cela,
/// une date relue en base (tronquée) différerait de celle de l'appareil (au dix-millionième de seconde) et chaque
/// synchronisation croirait l'entité modifiée.
/// </summary>
public static class SyncTime
{
    private const long TicksPerMicrosecond = 10;

    public static DateTimeOffset Normalize(DateTimeOffset value) =>
        new(value.Ticks - (value.Ticks % TicksPerMicrosecond), value.Offset);

    public static DateTimeOffset? Normalize(DateTimeOffset? value) => value is { } date ? Normalize(date) : null;
}
