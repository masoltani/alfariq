using AlFariq.Domain.Players;

namespace AlFariq.Domain;

/// <summary>Ce qu'une formation permet d'obtenir avec les joueurs d'une équipe (US-066).</summary>
/// <param name="Formation">La formation évaluée.</param>
/// <param name="Total">Somme des notes obtenues avec le meilleur placement (US-049).</param>
/// <param name="Max">Somme qu'obtiendrait un joueur noté au maximum à chaque emplacement.</param>
public sealed record FormationFit(Formation Formation, int Total, int Max);

/// <summary>Les formations d'un format, de la plus adaptée à la moins adaptée.</summary>
/// <param name="Fits">Les formations classées ; l'ordre du catalogue si aucun poste n'est noté.</param>
/// <param name="Recommended">La meilleure ; null si aucun joueur n'a de poste noté.</param>
public sealed record FormationRanking(IReadOnlyList<FormationFit> Fits, FormationFit? Recommended);

/// <summary>Classe les formations d'une équipe selon les notes de poste de ses joueurs (US-066).</summary>
public static class FormationAdvisor
{
    /// <summary>
    /// Classe les formations par total de notes décroissant ; à total égal, elles gardent l'ordre reçu. Un
    /// emplacement que personne ne peut tenir compte pour zéro. Le niveau perçu n'entre pas dans le calcul.
    /// </summary>
    public static FormationRanking Rank(IReadOnlyList<Formation> formations, IReadOnlyList<SlotCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(formations);
        ArgumentNullException.ThrowIfNull(candidates);

        var rated = candidates
            .Select(candidate => candidate with { Ratings = candidate.Ratings ?? [], WasOnPitch = false })
            .ToList();

        var fits = formations
            .Select(formation => new FormationFit(
                formation, formation.RatingTotal(rated), formation.PlayersPerSide * PlayerPosition.MaxRating))
            .OrderByDescending(fit => fit.Total)
            .ToList();

        var hasRatings = rated.Any(candidate => candidate.Ratings!.Count > 0);
        return new FormationRanking(fits, hasRatings && fits.Count > 0 ? fits[0] : null);
    }
}
