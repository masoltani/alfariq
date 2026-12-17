namespace AlFariq.Application;

/// <summary>Réunit les profils d'une même personne créés sur des appareils différents (US-024).</summary>
public interface IProfileMerger
{
    /// <summary>
    /// Garde un seul profil et une seule fiche « moi ». Sans doublon, ne fait rien. Peut être relancé après une
    /// interruption. Renvoie vrai si des données ont changé.
    /// </summary>
    Task<bool> MergeAsync(CancellationToken cancellationToken = default);
}
