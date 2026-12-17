using AlFariq.Application.Sync;

namespace AlFariq.UI.Resources;

/// <summary>Clés de traduction de l'état de la synchronisation.</summary>
public static class SyncLabels
{
    /// <summary>
    /// La phrase qui décrit l'état. Le premier paramètre de chaque traduction est le nombre d'éléments en attente.
    /// </summary>
    public static string TextKey(SyncStatus status) => status.State switch
    {
        SyncState.Syncing => "Sync_Syncing",
        SyncState.Pending => "Sync_Pending",
        SyncState.AwaitingAttach => "Sync_AwaitingAttach",
        SyncState.Offline => status.Pending > 0 ? "Sync_OfflinePending" : "Sync_Offline",
        SyncState.Error => status.Problem switch
        {
            SyncProblem.Unauthorized => "Sync_Error_Unauthorized",
            SyncProblem.OtherAccount => "Sync_Error_OtherAccount",
            SyncProblem.Rejected => "Sync_Error_Rejected",
            SyncProblem.Server => "Sync_Error_Server",
            _ => "Sync_Error_Unexpected",
        },
        _ => "Sync_Synced",
    };

    /// <summary>Le suffixe de la classe CSS de l'indicateur.</summary>
    public static string Modifier(SyncStatus status) => status.State switch
    {
        SyncState.Error => "error",
        SyncState.Offline or SyncState.Pending or SyncState.AwaitingAttach => "pending",
        SyncState.Syncing => "syncing",
        _ => "synced",
    };
}
