namespace AlFariq.Domain.Players;

/// <summary>Un poste favori d'un joueur avec la note qu'il s'y donne (US-048).</summary>
public sealed class PlayerPosition
{
    /// <summary>Note minimale d'un poste.</summary>
    public const int MinRating = 1;

    /// <summary>Note maximale d'un poste.</summary>
    public const int MaxRating = 5;

    /// <summary>Note donnée par défaut, y compris au poste unique d'un joueur créé avant US-048.</summary>
    public const int DefaultRating = 3;

    public PlayerPosition()
    {
    }

    public PlayerPosition(string code, int rating = DefaultRating)
    {
        Code = code;
        Rating = rating;
    }

    /// <summary>Code du poste, comme <c>football.goalkeeper</c>.</summary>
    public string Code { get; set; } = "";

    /// <summary>De <see cref="MinRating"/> à <see cref="MaxRating"/>.</summary>
    public int Rating { get; set; } = DefaultRating;

    public static bool IsValidRating(int rating) => rating is >= MinRating and <= MaxRating;
}
