using System.Globalization;
using AlFariq.Application;
using AlFariq.Client.Core;
using AlFariq.Client.Core.Auth;
using AlFariq.Client.Core.Storage;
using AlFariq.Client.Core.Sync;
using AlFariq.Domain;
using AlFariq.UI;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services
    .AddAlFariqApplication()
    .AddAlFariqClientCore()
    .AddAlFariqAccount(new AuthOptions
    {
        // US-021 : adresse et clé publique du projet Supabase (wwwroot/appsettings.json, remplis au déploiement).
        SupabaseUrl = builder.Configuration["Supabase:Url"],
        PublishableKey = builder.Configuration["Supabase:PublishableKey"],

        // Page où Supabase renvoie après le lien d'un e-mail (à autoriser dans « Redirect URLs »).
        RedirectUrl = builder.HostEnvironment.BaseAddress + "compte/lien",
    })
    // US-022 : adresse de l'API de synchronisation (wwwroot/appsettings.json, remplie au déploiement).
    // Sans elle, pas de synchronisation.
    .AddAlFariqSync(new SyncOptions { ApiUrl = builder.Configuration["Api:Url"] })
    .AddLocalRepository<Profile>(LocalSchema.ProfilesStore)
    .AddLocalRepository<Player>(LocalSchema.PlayersStore)
    .AddLocalRepository<Match>(LocalSchema.MatchesStore)
    .AddLocalRepository<MatchParticipant>(LocalSchema.MatchParticipantsStore)
    .AddLocalRepository<MatchSide>(LocalSchema.MatchSidesStore)
    .AddLocalRepository<MatchEvent>(LocalSchema.MatchEventsStore)
    .AddLocalRepository<Team>(LocalSchema.TeamsStore)
    .AddLocalRepository<TeamMember>(LocalSchema.TeamMembersStore)
    .AddAlFariqUi();

var host = builder.Build();

// US-018 : langue et calendrier viennent de la page (choix enregistré, sinon langue de l'appareil, sinon français).
var language = AppLanguage.Default;
try
{
    language = AppLanguage.From(await host.Services.GetRequiredService<IJSRuntime>().InvokeAsync<string>(
        "alfariqLanguage.current"));
}
catch (JSException)
{
    // Script de langue absent : français.
}

try
{
    DateFormatter.Calendar = DateFormatter.ParseCalendar(
        await host.Services.GetRequiredService<IJSRuntime>().InvokeAsync<string>("alfariqLanguage.calendar"));
}
catch (JSException)
{
    // Calendrier grégorien par défaut.
}

var culture = language.CreateCulture();
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;
CultureInfo.CurrentCulture = culture;
CultureInfo.CurrentUICulture = culture;

await host.RunAsync();
