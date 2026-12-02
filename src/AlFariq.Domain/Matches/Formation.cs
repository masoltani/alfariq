using AlFariq.Domain.Players;

namespace AlFariq.Domain;

/// <summary>Un emplacement du terrain.</summary>
/// <param name="Index">Rang dans la formation, de l'arrière vers l'avant puis de gauche à droite ; enregistré avec les données.</param>
/// <param name="PositionCode">Poste de cet emplacement, code de <see cref="SportCatalog"/>.</param>
public sealed record FormationSlot(int Index, string PositionCode)
{
    /// <summary>À quel point un poste convient ici : 2 pour le même, 1 pour le même poste général, 0 sinon.</summary>
    public int Affinity(string? positionCode)
    {
        if (positionCode is null)
        {
            return 0;
        }

        if (positionCode == PositionCode)
        {
            return 2;
        }

        return SportCatalog.BaseOf(positionCode) == SportCatalog.BaseOf(PositionCode) ? 1 : 0;
    }

    /// <summary>
    /// La note qu'un joueur obtient à cet emplacement (US-049) : sa note pour le poste exact, sinon sa note pour le
    /// même poste général moins un (au minimum 1), la meilleure l'emportant ; 0 si aucun de ses postes ne convient.
    /// </summary>
    public int RatingFor(IReadOnlyList<PlayerPosition> ratings)
    {
        ArgumentNullException.ThrowIfNull(ratings);

        var best = 0;
        foreach (var rating in ratings)
        {
            var value = Affinity(rating.Code) switch
            {
                2 => rating.Rating,
                1 => Math.Max(PlayerPosition.MinRating, rating.Rating - 1),
                _ => 0,
            };
            best = Math.Max(best, value);
        }

        return best;
    }
}

/// <summary>Un joueur d'une équipe à répartir sur les emplacements d'une formation.</summary>
/// <param name="PlayerId">Identifiant du joueur.</param>
/// <param name="PositionCode">Son poste actuel pour ce match ; null s'il n'en a pas.</param>
/// <param name="WasOnPitch">Vrai s'il occupait déjà un emplacement.</param>
/// <param name="Ratings">
/// Ses postes favoris notés, limités au sport du match (US-049) ; null pour le comportement sans notes.
/// </param>
public sealed record SlotCandidate(
    Guid PlayerId, string? PositionCode, bool WasOnPitch, IReadOnlyList<PlayerPosition>? Ratings = null);

/// <summary>Une disposition d'une équipe sur le terrain, gardien compris.</summary>
/// <param name="Code">Nom usuel (« 4-4-2 »), unique pour un format et enregistré avec les données.</param>
/// <param name="Lines">Les lignes d'emplacements, de l'arrière vers l'avant, chacune de gauche à droite.</param>
public sealed record Formation(string Code, IReadOnlyList<IReadOnlyList<FormationSlot>> Lines)
{
    /// <summary>Tous les emplacements, dans l'ordre de leur rang.</summary>
    public IReadOnlyList<FormationSlot> Slots { get; } = Lines.SelectMany(line => line).ToList();

    public int PlayersPerSide => Slots.Count;

    public bool HasGoalkeeper => Slots.Any(slot => slot.PositionCode.EndsWith(".goalkeeper", StringComparison.Ordinal));

    /// <summary>
    /// Replace les joueurs quand on choisit cette formation : d'abord sur leur poste exact, puis sur le même poste
    /// général. Ceux qui étaient déjà sur le terrain passent en premier et prennent ensuite les places qui restent,
    /// sauf le but : personne ne devient gardien automatiquement. Les autres joueurs ne sont placés que si leur poste
    /// correspond.
    /// </summary>
    /// <remarks>
    /// Dès qu'un joueur porte ses postes notés (<see cref="SlotCandidate.Ratings"/>), le placement vise la plus
    /// grande somme de notes (US-049, <see cref="RatingFor"/>) ; à somme égale, les joueurs déjà sur le terrain,
    /// puis l'ordre de la liste, départagent. Les emplacements sans candidat restent libres, hors le cas des
    /// joueurs déjà sur le terrain qui gardent une place hors du but.
    /// </remarks>
    /// <returns>L'emplacement de chaque joueur placé.</returns>
    public IReadOnlyDictionary<Guid, int> Distribute(IReadOnlyList<SlotCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        if (candidates.Any(candidate => candidate.Ratings is not null))
        {
            return DistributeByRatings(candidates);
        }

        var ordered = candidates.OrderByDescending(candidate => candidate.WasOnPitch).ToList();
        var free = Slots.ToList();
        var placed = new Dictionary<Guid, int>();

        Fill((candidate, slot) => slot.Affinity(candidate.PositionCode) == 2);
        Fill((candidate, slot) => slot.Affinity(candidate.PositionCode) == 1);
        Fill((candidate, slot) => candidate.WasOnPitch && !IsGoalkeeper(slot));

        return placed;

        void Fill(Func<SlotCandidate, FormationSlot, bool> fits)
        {
            foreach (var candidate in ordered.Where(candidate => !placed.ContainsKey(candidate.PlayerId)))
            {
                var slot = free.FirstOrDefault(open => fits(candidate, open));
                if (slot is not null)
                {
                    placed[candidate.PlayerId] = slot.Index;
                    free.Remove(slot);
                }
            }
        }
    }

    /// <summary>
    /// Le total des notes obtenues par le meilleur placement des joueurs (US-066) ; un emplacement non rempli
    /// compte zéro.
    /// </summary>
    public int RatingTotal(IReadOnlyList<SlotCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var placed = Distribute(candidates);
        return candidates
            .Where(candidate => placed.ContainsKey(candidate.PlayerId))
            .Sum(candidate => Slots[placed[candidate.PlayerId]].RatingFor(candidate.Ratings ?? []));
    }

    private static bool IsGoalkeeper(FormationSlot slot) =>
        slot.PositionCode.EndsWith(".goalkeeper", StringComparison.Ordinal);

    private IReadOnlyDictionary<Guid, int> DistributeByRatings(IReadOnlyList<SlotCandidate> candidates)
    {
        // Le tri est stable : l'ordre reçu départage les joueurs de même situation.
        var ordered = candidates.ToList();
        var count = ordered.Count;
        var slotCount = Slots.Count;
        var masks = 1 << slotCount;

        var fit = new int[count, slotCount];
        for (var player = 0; player < count; player++)
        {
            var ratings = ordered[player].Ratings ?? [];
            for (var slot = 0; slot < slotCount; slot++)
            {
                fit[player, slot] = Slots[slot].RatingFor(ratings);
            }
        }

        // best[i, mask] : meilleur total en ayant examiné i joueurs et occupé les emplacements de mask.
        // Poids : la note d'abord, puis la présence sur le terrain, puis le rang dans la liste.
        var best = new long[count + 1, masks];
        var before = new int[count + 1, masks];
        var took = new int[count + 1, masks];
        for (var i = 0; i <= count; i++)
        {
            for (var mask = 0; mask < masks; mask++)
            {
                best[i, mask] = -1;
            }
        }

        best[0, 0] = 0;
        for (var player = 0; player < count; player++)
        {
            var bonus = (ordered[player].WasOnPitch ? 10_000L : 0L) + (count - player);
            for (var mask = 0; mask < masks; mask++)
            {
                var current = best[player, mask];
                if (current < 0)
                {
                    continue;
                }

                Improve(player + 1, mask, current, mask, -1);
                for (var slot = 0; slot < slotCount; slot++)
                {
                    if ((mask & (1 << slot)) == 0 && fit[player, slot] > 0)
                    {
                        Improve(
                            player + 1,
                            mask | (1 << slot),
                            current + (fit[player, slot] * 1_000_000L) + bonus,
                            mask,
                            slot);
                    }
                }
            }
        }

        var end = 0;
        for (var mask = 1; mask < masks; mask++)
        {
            if (best[count, mask] > best[count, end])
            {
                end = mask;
            }
        }

        var placed = new Dictionary<Guid, int>();
        var free = Slots.ToList();
        var state = end;
        for (var player = count; player > 0; player--)
        {
            var slot = took[player, state];
            if (slot >= 0)
            {
                placed[ordered[player - 1].PlayerId] = Slots[slot].Index;
                free.Remove(Slots[slot]);
            }

            state = before[player, state];
        }

        // Comme sans notes : un joueur déjà sur le terrain garde une place libre, jamais celle du gardien.
        foreach (var candidate in ordered.Where(candidate => candidate.WasOnPitch))
        {
            if (placed.ContainsKey(candidate.PlayerId))
            {
                continue;
            }

            var slot = free.FirstOrDefault(open => !IsGoalkeeper(open));
            if (slot is not null)
            {
                placed[candidate.PlayerId] = slot.Index;
                free.Remove(slot);
            }
        }

        return placed;

        void Improve(int targetRow, int targetMask, long value, int previousMask, int usedSlot)
        {
            if (value > best[targetRow, targetMask])
            {
                best[targetRow, targetMask] = value;
                before[targetRow, targetMask] = previousMask;
                took[targetRow, targetMask] = usedSlot;
            }
        }
    }
}
