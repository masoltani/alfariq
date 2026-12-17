using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Qui pourra voir le profil (US-024), du plus restrictif au plus ouvert.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProfileVisibility>))]
public enum ProfileVisibility
{
    Private,
    Teams,
    Public,
}

/// <summary>Profil local de la personne qui utilise l'appareil (US-004). Il n'y en a qu'un.</summary>
public sealed class Profile : Entity
{
    public const int MaxNicknameLength = 40;

    public const int MaxBioLength = 280;

    private List<string> _otherSportCodes = [];

    /// <summary>Nom ou pseudo (obligatoire, pas forcément unique).</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Sport par défaut (code de <see cref="SportCatalog"/>).</summary>
    public string SportCode { get; set; } = SportCatalog.FootballCode;

    /// <summary>Poste préféré dans ce sport ; null si aucune préférence.</summary>
    public string? PreferredPositionCode { get; set; }

    /// <summary>Présentation libre (US-024) ; null si vide.</summary>
    public string? Bio { get; set; }

    /// <summary>Autres sports pratiqués, en plus de <see cref="SportCode"/>.</summary>
    public List<string> OtherSportCodes
    {
        get => _otherSportCodes;
        set => _otherSportCodes = value ?? [];
    }

    /// <summary>Privé tant que la personne n'en décide pas autrement. Les rôles, eux, ne sont pas sur le profil.</summary>
    public ProfileVisibility Visibility { get; set; } = ProfileVisibility.Private;
}
