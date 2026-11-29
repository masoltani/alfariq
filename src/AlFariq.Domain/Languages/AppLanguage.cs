using System.Globalization;

namespace AlFariq.Domain;

/// <summary>Une langue d'affichage de l'appli (US-018).</summary>
/// <param name="Code">Code court (« fr », « en », « ar »), identique à celui du journal des changements.</param>
/// <param name="NativeName">Nom de la langue, écrit dans cette langue.</param>
/// <param name="CultureName">Culture .NET utilisée pour les dates et les ressources.</param>
public sealed record AppLanguage(string Code, string NativeName, string CultureName)
{
    public static AppLanguage French { get; } = new("fr", "Français", "fr-FR");

    public static AppLanguage English { get; } = new("en", "English", "en-GB");

    public static AppLanguage Arabic { get; } = new("ar", "العربية", "ar");

    /// <summary>Les langues proposées ; le français est la langue de référence et de repli.</summary>
    public static IReadOnlyList<AppLanguage> All { get; } = [French, English, Arabic];

    public static AppLanguage Default => French;

    /// <summary>Écrite de droite à gauche.</summary>
    public bool IsRightToLeft => ChangelogLanguages.IsRightToLeft(Code);

    /// <summary>« ltr » ou « rtl », pour l'attribut <c>dir</c>.</summary>
    public string Direction => IsRightToLeft ? "rtl" : "ltr";

    /// <summary>La langue d'un code ou d'une culture (« fr », « ar-EG »…) ; le français si elle est inconnue.</summary>
    public static AppLanguage From(string? codeOrCulture) =>
        All.First(language => language.Code == ChangelogLanguages.FromCulture(codeOrCulture));

    /// <summary>
    /// La culture à appliquer. Les dates restent grégoriennes : certaines cultures arabes utilisent un autre calendrier
    /// par défaut, qui sera un réglage à part.
    /// </summary>
    public CultureInfo CreateCulture()
    {
        var culture = new CultureInfo(CultureName);
        if (culture.DateTimeFormat.Calendar is GregorianCalendar)
        {
            return culture;
        }

        culture = (CultureInfo)culture.Clone();
        try
        {
            culture.DateTimeFormat.Calendar = new GregorianCalendar();
        }
        catch (ArgumentOutOfRangeException)
        {
            // Calendrier non proposé par cette culture : on garde le sien.
        }

        return culture;
    }
}
