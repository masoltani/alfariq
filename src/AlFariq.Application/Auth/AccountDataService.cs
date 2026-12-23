using System.Text.Json;
using System.Text.Json.Nodes;
using AlFariq.Application.Invitations;

namespace AlFariq.Application.Auth;

/// <summary>Le fichier d'export des données personnelles (US-032).</summary>
/// <param name="ServerIncluded">Faux quand le serveur n'a pas pu être lu : le fichier ne contient que l'appareil.</param>
public sealed record AccountExportFile(string FileName, string Content, bool ServerIncluded);

/// <summary>
/// Exporte « mes données » en un seul fichier lisible : ce que le serveur garde du compte et la sauvegarde de
/// l'appareil (US-032). Rien n'est noté comme sauvegardé : ce n'est pas une sauvegarde de rappel.
/// </summary>
public sealed class AccountDataService
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly IInvitationService _invitations;
    private readonly BackupService _backups;
    private readonly TimeProvider _clock;

    public AccountDataService(IInvitationService invitations, BackupService backups, TimeProvider clock)
    {
        _invitations = invitations;
        _backups = backups;
        _clock = clock;
    }

    public async Task<AccountExportFile> BuildExportAsync(CancellationToken cancellationToken = default)
    {
        var local = await _backups.ExportAsync(cancellationToken);
        JsonNode? server = null;
        if (_invitations.IsAvailable && _invitations.IsSignedIn)
        {
            var result = await _invitations.ExportAccountAsync(cancellationToken);
            if (result.Succeeded)
            {
                server = JsonNode.Parse(result.Value!);
            }
        }

        var now = _clock.GetUtcNow();
        var root = new JsonObject
        {
            ["exportedAt"] = now,
            ["serverIncluded"] = server is not null,
            ["server"] = server,
            ["device"] = JsonNode.Parse(local.Content),
        };
        var day = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return new AccountExportFile($"alfariq-mes-donnees-{day}.json", root.ToJsonString(Indented), server is not null);
    }
}
