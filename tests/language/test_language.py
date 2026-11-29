"""Test du choix de langue au démarrage (US-018) dans un vrai Chromium (Playwright).

Vérifie, avec le VRAI index.html et le VRAI language-boot.js du dépôt : langue de l'appareil prise en charge ou non,
choix enregistré prioritaire, `lang` et `dir` de la page, textes de démarrage traduits, enregistrement d'un choix,
valeur inconnue ignorée, stockage indisponible, culture donnée à Blazor.

Usage : python3 tests/language/test_language.py   (dépendance : playwright ; chromium installé)
"""
import http.server, pathlib, socketserver, sys, threading
from playwright.sync_api import sync_playwright

REPO = pathlib.Path(__file__).resolve().parents[2]
INDEX = REPO / "src/AlFariq.Web/wwwroot/index.html"
BOOT = REPO / "src/AlFariq.UI/wwwroot/js/language-boot.js"


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        path = self.path.split("?")[0]
        if path == "/":
            body, kind = INDEX.read_bytes(), "text/html; charset=utf-8"
        elif path == "/_content/AlFariq.UI/js/language-boot.js":
            body, kind = BOOT.read_bytes(), "text/javascript"
        else:
            self.send_response(404)
            self.end_headers()
            return
        self.send_response(200)
        self.send_header("Content-Type", kind)
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass


failures = []


def check(name, condition, detail=""):
    print(("OK   " if condition else "FAIL ") + name + (f"  [{detail}]" if detail and not condition else ""))
    if not condition:
        failures.append(name)


STATE = """() => ({
  lang: document.documentElement.getAttribute('lang'),
  dir: document.documentElement.getAttribute('dir'),
  current: window.alfariqLanguage.current(),
  culture: window.alfariqLanguage.culture(),
  loading: document.querySelector('[data-startup=loading]').textContent,
  reload: document.querySelector('[data-startup=reload]').textContent,
  close: document.querySelector('.dismiss').getAttribute('aria-label'),
})"""

with socketserver.TCPServer(("127.0.0.1", 0), Handler) as server:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{server.server_address[1]}/"

    with sync_playwright() as p:
        browser = p.chromium.launch()

        def open_page(locale, stored=None, block_storage=False):
            context = browser.new_context(locale=locale)
            if stored is not None:
                context.add_init_script(f"localStorage.setItem('alfariq.language', '{stored}')")
            if block_storage:
                context.add_init_script(
                    "Object.defineProperty(window, 'localStorage', { get() { throw new Error('bloqué'); } })")
            page = context.new_page()
            page.on("pageerror", lambda e: None)  # Blazor n'existe pas dans cette page de test
            page.goto(url)
            return context, page

        for locale, code, direction, culture in [
            ("ar-EG", "ar", "rtl", "ar"),
            ("en-US", "en", "ltr", "en-GB"),
            ("fr-FR", "fr", "ltr", "fr-FR"),
            ("de-DE", "fr", "ltr", "fr-FR"),
        ]:
            context, page = open_page(locale)
            state = page.evaluate(STATE)
            check(f"appareil « {locale} » : langue {code}", state["current"] == code, state)
            check(f"appareil « {locale} » : lang={code} dir={direction}",
                  state["lang"] == code and state["dir"] == direction, state)
            check(f"appareil « {locale} » : culture {culture}", state["culture"] == culture, state)
            context.close()

        context, page = open_page("ar-EG")
        state = page.evaluate(STATE)
        check("textes de démarrage en arabe",
              state["loading"] == "جارٍ التحميل..." and state["reload"] == "إعادة التحميل" and state["close"] == "إغلاق",
              state)
        context.close()

        context, page = open_page("en-US")
        state = page.evaluate(STATE)
        check("textes de démarrage en anglais", state["loading"] == "Loading..." and state["reload"] == "Reload", state)
        context.close()

        context, page = open_page("ar-EG", stored="fr")
        check("le choix enregistré passe avant la langue de l'appareil",
              page.evaluate(STATE)["current"] == "fr")
        context.close()

        context, page = open_page("fr-FR", stored="klingon")
        check("une valeur enregistrée inconnue est ignorée", page.evaluate(STATE)["current"] == "fr")
        context.close()

        context, page = open_page("fr-FR")
        page.evaluate("window.alfariqLanguage.store('ar')")
        state = page.evaluate(STATE)
        check("store('ar') : langue et sens d'écriture appliqués", state["current"] == "ar" and state["dir"] == "rtl", state)
        check("store('ar') : choix enregistré", page.evaluate("localStorage.getItem('alfariq.language')") == "ar")
        page.evaluate("window.alfariqLanguage.store('xx')")
        check("store('xx') : ignoré", page.evaluate(STATE)["current"] == "ar")
        page.reload()
        check("après rechargement, le choix est conservé", page.evaluate(STATE)["current"] == "ar")
        context.close()

        context, page = open_page("fr-FR")
        check("calendrier : grégorien par défaut", page.evaluate("window.alfariqLanguage.calendar()") == "gregorian")
        page.evaluate("window.alfariqLanguage.storeCalendar('hijri')")
        check("calendrier : hijri choisi", page.evaluate("window.alfariqLanguage.calendar()") == "hijri")
        check("calendrier : choix enregistré", page.evaluate("localStorage.getItem('alfariq.calendar')") == "hijri")
        page.reload()
        check("calendrier : conservé après rechargement", page.evaluate("window.alfariqLanguage.calendar()") == "hijri")
        page.evaluate("window.alfariqLanguage.storeCalendar('lunaire')")
        check("calendrier : valeur inconnue = grégorien", page.evaluate("window.alfariqLanguage.calendar()") == "gregorian")
        context.close()

        context, page = open_page("fr-FR")
        page.evaluate("localStorage.setItem('alfariq.calendar', 'n importe quoi')")
        page.reload()
        check("calendrier : valeur enregistrée inconnue = grégorien",
              page.evaluate("window.alfariqLanguage.calendar()") == "gregorian")
        page.evaluate("window.alfariqLanguage.store('ar')")
        check("calendrier : indépendant de la langue", page.evaluate("window.alfariqLanguage.calendar()") == "gregorian")
        context.close()

        context, page = open_page("en-US", block_storage=True)
        check("stockage indisponible : calendrier grégorien", page.evaluate("window.alfariqLanguage.calendar()") == "gregorian")
        page.evaluate("window.alfariqLanguage.storeCalendar('hijri')")
        check("stockage indisponible : le calendrier vaut pour la session",
              page.evaluate("window.alfariqLanguage.calendar()") == "hijri")
        context.close()

        context, page = open_page("en-US", block_storage=True)
        check("stockage indisponible : langue de l'appareil, sans erreur", page.evaluate(STATE)["current"] == "en")
        page.evaluate("window.alfariqLanguage.store('ar')")
        check("stockage indisponible : le choix vaut pour la session", page.evaluate(STATE)["dir"] == "rtl")
        context.close()

        browser.close()

print()
print("TOUS LES CONTRÔLES PASSENT" if not failures else f"{len(failures)} échec(s)")
sys.exit(1 if failures else 0)
