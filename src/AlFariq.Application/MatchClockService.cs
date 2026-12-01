using AlFariq.Domain;

namespace AlFariq.Application;

/// <summary>
/// Commandes du chronomètre d'un match (US-019). Le chrono n'est jamais lancé automatiquement et ne change jamais le
/// statut du match (RG-RES-05). Seuls les matchs de sports à événements ont un chrono.
/// </summary>
public sealed class MatchClockService
{
    private readonly IRepository<Match> _matches;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public MatchClockService(IRepository<Match> matches, TimeProvider clock)
    {
        _matches = matches;
        _clock = clock;
    }

    /// <summary>Lance le chrono.</summary>
    public Task<MatchClock> StartAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ChangeAsync(matchId, (clock, now) => clock.Start(now), cancellationToken);

    /// <summary>Met le chrono en pause.</summary>
    public Task<MatchClock> PauseAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ChangeAsync(matchId, (clock, now) => clock.Pause(now), cancellationToken);

    /// <summary>Reprend le chrono après une pause.</summary>
    public Task<MatchClock> ResumeAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ChangeAsync(matchId, (clock, now) => clock.Resume(now), cancellationToken);

    /// <summary>Arrête le chrono.</summary>
    public Task<MatchClock> StopAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ChangeAsync(matchId, (clock, now) => clock.Stop(now), cancellationToken);

    /// <summary>Remet le chrono à zéro ; les minutes déjà notées ne changent pas.</summary>
    public Task<MatchClock> ResetAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ChangeAsync(matchId, (_, _) => MatchClock.Empty, cancellationToken);

    /// <exception cref="KeyNotFoundException">Le match est introuvable.</exception>
    /// <exception cref="InvalidOperationException">Match annulé, ou commande impossible dans cet état.</exception>
    /// <exception cref="ArgumentException">Ce sport n'a pas de chronomètre.</exception>
    private async Task<MatchClock> ChangeAsync(
        Guid matchId, Func<MatchClock, DateTimeOffset, MatchClock> change, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var match = await _matches.GetAsync(matchId, cancellationToken: cancellationToken)
                ?? throw new KeyNotFoundException($"Aucun match actif avec l'identifiant {matchId}.");
            if (match.Status == MatchStatus.Cancelled)
            {
                throw new InvalidOperationException("Un match annulé n'a pas de chrono.");
            }

            if (!SportCatalog.CountsGoals(match.SportCode))
            {
                throw new ArgumentException("Ce sport n'a pas de chrono.", nameof(matchId));
            }

            match.Clock = change(match.Clock, _clock.GetUtcNow());
            await _matches.UpdateAsync(match, cancellationToken);
            return match.Clock;
        }
        finally
        {
            _writeGate.Release();
        }
    }
}
