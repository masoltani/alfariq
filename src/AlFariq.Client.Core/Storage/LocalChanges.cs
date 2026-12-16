namespace AlFariq.Client.Core.Storage;

/// <summary>
/// Prévient que des données locales viennent d'être modifiées par l'utilisateur (dépôts, restauration d'une
/// sauvegarde). La synchronisation s'y abonne pour envoyer les modifications.
/// </summary>
public sealed class LocalChanges
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
