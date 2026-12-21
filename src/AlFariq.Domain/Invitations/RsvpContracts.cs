using System.Text.Json.Serialization;

namespace AlFariq.Domain;

/// <summary>Ce que l'invité répond (US-027).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RsvpAnswer>))]
public enum RsvpAnswer
{
    /// <summary>« Je viens. »</summary>
    Yes,

    /// <summary>« Peut-être » : à confirmer ou à retirer avant le délai de l'organisateur.</summary>
    Maybe,

    /// <summary>« Je ne viens pas » : définitif.</summary>
    No,

    /// <summary>Se retirer après avoir confirmé, ou après un « peut-être » : définitif, la place est libérée.</summary>
    Withdraw,
}

/// <summary>La réponse telle que le serveur la garde.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RsvpResponse>))]
public enum RsvpResponse
{
    Yes,
    Maybe,
    No,

    /// <summary>Retiré par le joueur lui-même.</summary>
    Withdrawn,

    /// <summary>Retiré automatiquement : le « peut-être » n'a pas été confirmé avant le délai.</summary>
    Removed,
}

/// <summary>Ce que l'organisateur veut quand un « peut-être » approche du délai.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MaybeAction>))]
public enum MaybeAction
{
    /// <summary>Rappeler le joueur (dans l'appli ; les notifications push viendront plus tard).</summary>
    Remind,

    /// <summary>Retirer le joueur automatiquement.</summary>
    Remove,

    /// <summary>Ne rien faire.</summary>
    None,
}

/// <summary>Répond à l'invitation à un match.</summary>
public sealed record RespondRequest(RsvpAnswer Answer);

/// <summary>Un joueur et sa réponse, tels que les autres invités les voient si l'organisateur l'a décidé.</summary>
public sealed record RsvpEntry(string Name, RsvpResponse Response);

/// <summary>Les réponses à un match, du point de vue d'un invité.</summary>
/// <param name="MyResponse">Ma réponse ; null si je n'ai pas répondu.</param>
/// <param name="MaybeDeadline">
/// Avant quand un « peut-être » doit être confirmé ou retiré ; null si l'organisateur ne demande rien.
/// </param>
/// <param name="Answers">Qui a répondu quoi ; null si l'organisateur ne montre pas les réponses aux invités.</param>
public sealed record MatchRsvp(
    RsvpResponse? MyResponse,
    int Yes,
    int Maybe,
    int No,
    DateTimeOffset? MaybeDeadline,
    IReadOnlyList<RsvpEntry>? Answers);

/// <summary>Les règles des réponses (US-027).</summary>
public static class RsvpRules
{
    public const int MinMaybeHours = 1;
    public const int MaxMaybeHours = 168;
    public const int DefaultMaybeHours = 24;

    /// <summary>
    /// La réponse qui en résulte, ou null si ce changement n'est pas permis : on peut répondre une première fois,
    /// confirmer un « peut-être », se retirer après « Je viens » ou « Peut-être ». Un refus, un retrait et un retrait
    /// automatique sont définitifs : il faut une autre invitation.
    /// </summary>
    public static RsvpResponse? Next(RsvpResponse? current, RsvpAnswer answer) => (current, answer) switch
    {
        (null, RsvpAnswer.Yes) => RsvpResponse.Yes,
        (null, RsvpAnswer.Maybe) => RsvpResponse.Maybe,
        (null, RsvpAnswer.No) => RsvpResponse.No,
        (RsvpResponse.Maybe, RsvpAnswer.Yes) => RsvpResponse.Yes,
        (RsvpResponse.Maybe, RsvpAnswer.Withdraw) => RsvpResponse.Withdrawn,
        (RsvpResponse.Yes, RsvpAnswer.Withdraw) => RsvpResponse.Withdrawn,
        _ => null,
    };

    /// <summary>Les réponses d'où l'on peut aller vers <paramref name="next"/> : sert à écrire sans course.</summary>
    public static RsvpResponse[] Sources(RsvpResponse next) => next switch
    {
        RsvpResponse.Yes => [RsvpResponse.Maybe],
        RsvpResponse.Withdrawn => [RsvpResponse.Yes, RsvpResponse.Maybe],
        _ => [],
    };

    /// <summary>Vrai si la réponse est définitive.</summary>
    public static bool IsFinal(RsvpResponse response) =>
        response is RsvpResponse.No or RsvpResponse.Withdrawn or RsvpResponse.Removed;

    /// <summary>Le moment limite d'un « peut-être » ; null si l'organisateur ne demande rien.</summary>
    public static DateTimeOffset? MaybeDeadline(MatchSnapshot match) => match.MaybeAction == MaybeAction.None
        ? null
        : match.StartsAt.AddHours(-match.MaybeHoursBefore);
}
