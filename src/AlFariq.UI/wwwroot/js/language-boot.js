// Langue d'affichage (US-018). Script classique, chargé avant le premier affichage : il choisit la langue, règle
// `lang` et `dir` de la page et traduit les rares textes qui existent avant le démarrage de l'appli.
(function () {
  var KEY = "alfariq.language";
  var DIRECTIONS = { fr: "ltr", en: "ltr", ar: "rtl" };
  var CULTURES = { fr: "fr-FR", en: "en-GB", ar: "ar" };
  var STARTUP = {
    fr: { loading: "Chargement...", error: "Une erreur est survenue.", reload: "Recharger", close: "Fermer" },
    en: { loading: "Loading...", error: "Something went wrong.", reload: "Reload", close: "Close" },
    ar: { loading: "جارٍ التحميل...", error: "حدث خطأ.", reload: "إعادة التحميل", close: "إغلاق" },
  };

  function base(name) {
    return String(name || "").split("-")[0].toLowerCase();
  }

  function stored() {
    try {
      var value = localStorage.getItem(KEY);
      return DIRECTIONS[value] ? value : null;
    } catch (e) {
      return null;
    }
  }

  // Choix enregistré, sinon langue de l'appareil si elle est prise en charge, sinon français.
  function resolve() {
    var saved = stored();
    if (saved) {
      return saved;
    }
    var preferred = (navigator.languages && navigator.languages.length) ? navigator.languages : [navigator.language];
    for (var i = 0; i < preferred.length; i++) {
      if (DIRECTIONS[base(preferred[i])]) {
        return base(preferred[i]);
      }
    }
    return "fr";
  }

  function apply(code) {
    var root = document.documentElement;
    root.setAttribute("lang", code);
    root.setAttribute("dir", DIRECTIONS[code]);
  }

  function translateStartup(code) {
    var texts = STARTUP[code];
    var targets = document.querySelectorAll("[data-startup]");
    for (var i = 0; i < targets.length; i++) {
      var text = texts[targets[i].getAttribute("data-startup")];
      if (text) {
        if (targets[i].hasAttribute("aria-label")) {
          targets[i].setAttribute("aria-label", text);
        } else {
          targets[i].textContent = text;
        }
      }
    }
  }

  var CALENDAR_KEY = "alfariq.calendar";

  function storedCalendar() {
    try {
      return localStorage.getItem(CALENDAR_KEY) === "hijri" ? "hijri" : "gregorian";
    } catch (e) {
      return "gregorian";
    }
  }

  var calendar = storedCalendar();
  var current = resolve();
  apply(current);
  document.addEventListener("DOMContentLoaded", function () { translateStartup(current); });

  window.alfariqLanguage = {
    /** Code de la langue en cours (« fr », « en », « ar »). */
    current: function () { return current; },
    /** Culture .NET à appliquer, pour Blazor.start({ applicationCulture }). */
    culture: function () { return CULTURES[current]; },
    /** Calendrier d'affichage des dates : « gregorian » (par défaut) ou « hijri ». */
    calendar: function () { return calendar; },
    storeCalendar: function (key) {
      calendar = key === "hijri" ? "hijri" : "gregorian";
      try {
        localStorage.setItem(CALENDAR_KEY, calendar);
      } catch (e) {
        // Stockage indisponible : le choix ne vaut que jusqu'au rechargement.
      }
    },
    /** Retient un choix de l'utilisateur et l'applique à la page. */
    store: function (code) {
      if (!DIRECTIONS[code]) {
        return;
      }
      try {
        localStorage.setItem(KEY, code);
      } catch (e) {
        // Stockage indisponible : le choix ne vaut que jusqu'au rechargement.
      }
      current = code;
      apply(code);
    },
  };
})();
