using AlFariq.Application.Auth;

namespace AlFariq.UI.Resources;

/// <summary>Clés de traduction des erreurs de compte.</summary>
public static class AuthLabels
{
    public static string ErrorKey(AuthError error) => error switch
    {
        AuthError.NotConfigured => "Account_Error_NotConfigured",
        AuthError.InvalidCredentials => "Account_Error_InvalidCredentials",
        AuthError.EmailNotConfirmed => "Account_Error_EmailNotConfirmed",
        AuthError.InvalidCode => "Account_Error_InvalidCode",
        AuthError.WeakPassword => "Account_Error_WeakPassword",
        AuthError.InvalidEmail => "Account_Error_InvalidEmail",
        AuthError.AccountExists => "Account_Error_AccountExists",
        AuthError.RateLimited => "Account_Error_RateLimited",
        AuthError.Offline => "Account_Error_Offline",
        AuthError.SessionExpired => "Account_Error_SessionExpired",
        _ => "Account_Error_Unknown",
    };
}
