namespace AlFariq.Domain;

/// <summary>La confirmation explicite de la suppression d'un compte (US-032).</summary>
/// <param name="Confirm">Vrai : la personne a compris que c'est définitif.</param>
public sealed record DeleteAccountRequest(bool Confirm);

/// <summary>Ce que la suppression a fait des équipes et matchs que le compte partageait.</summary>
/// <param name="TeamsTransferred">Équipes reprises par un organisateur.</param>
/// <param name="TeamsStopped">Équipes dont le partage s'est arrêté, faute d'organisateur pour les reprendre.</param>
/// <param name="MatchesStopped">Matchs partagés dont le partage s'est arrêté.</param>
public sealed record AccountDeleted(int TeamsTransferred, int TeamsStopped, int MatchesStopped);
