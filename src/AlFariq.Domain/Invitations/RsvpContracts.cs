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

    /// <summary>« Je viens » reçu alors que le match est complet : en liste d'attente, avec un rang (US-029).</summary>
    Waiting,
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

/// <summary>Combien de personnes l'organisateur vient de faire passer de la liste d'attente à « Je viens » (US-029).</summary>
public sealed record PromotedResult(int Promoted);

/// <summary>Un joueur et sa réponse, tels que les autres invités les voient si l'organisateur l'a décidé.</summary>
public sealed record RsvpEntry(string Name, RsvpResponse Response, int? WaitingRank = null);

/// <summary>Les réponses à un match, du point de vue d'un invité.</summary>
/// <param name="MyResponse">Ma réponse ; null si je n'ai pas répondu.</param>
/// <param name="MaybeDeadline">
/// Avant quand un « peut-être » doit être confirmé ou retiré ; null si l'organisateur ne demande rien.
/// </param>
/// <param name="Answers">Qui a répondu quoi ; null si l'organisateur ne montre pas les réponses aux invités.</param>
/// <param name="Waiting">Le nombre de personnes en liste d'attente (US-029).</param>
/// <param name="WaitingRank">Mon rang dans la liste d'attente, à partir de 1 ; null si je n'y suis pas.</param>
public sealed record MatchRsvp(
    RsvpResponse? MyResponse,
    int Yes,
    int Maybe,
    int No,
    DateTimeOffset? MaybeDeadline,
    IReadOnlyList<RsvpEntry>? Answers,
    int Waiting = 0,
    int? WaitingRank = null);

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
        (RsvpResponse.Waiting, RsvpAnswer.Withdraw) => RsvpResponse.Withdrawn,
        _ => null,
    };

    /// <summary>Les réponses d'où l'on peut aller vers <paramref name="next"/> : sert à écrire sans course.</summary>
    public static RsvpResponse[] Sources(RsvpResponse next) => next switch
    {
        RsvpResponse.Yes => [RsvpResponse.Maybe],
        RsvpResponse.Withdrawn => [RsvpResponse.Yes, RsvpResponse.Maybe, RsvpResponse.Waiting],
        _ => [],
    };

    /// <summary>Vrai si la réponse est définitive.</summary>
    public static bool IsFinal(RsvpResponse response) =>
        response is RsvpResponse.No or RsvpResponse.Withdrawn or RsvpResponse.Removed;

    /// <summary>
    /// Les places que les invités peuvent prendre : celles que l'organisateur n'a pas déjà données aux joueurs inscrits.
    /// </summary>
    public static int Capacity(MatchSnapshot match) => match.PlacesLeft;

    /// <summary>
    /// Les rangs d'attente (à partir de 1), du plus ancien au plus récent ; l'égalité se départage par identifiant pour que
    /// le rang ne change pas d'un appel à l'autre.
    /// </summary>
    public static IReadOnlyDictionary<Guid, int> WaitingRanks(IEnumerable<(Guid UserId, RsvpResponse Response, DateTimeOffset AnsweredAt)> records) =>
        records
            .Where(record => record.Response == RsvpResponse.Waiting)
            .OrderBy(record => record.AnsweredAt)
            .ThenBy(record => record.UserId)
            .Select((record, index) => (record.UserId, Rank: index + 1))
            .ToDictionary(item => item.UserId, item => item.Rank);

    /// <summary>Le moment limite d'un « peut-être » ; null si l'organisateur ne demande rien.</summary>
    public static DateTimeOffset? MaybeDeadline(MatchSnapshot match) => match.MaybeAction == MaybeAction.None
        ? null
        : match.StartsAt.AddHours(-match.MaybeHoursBefore);
}
