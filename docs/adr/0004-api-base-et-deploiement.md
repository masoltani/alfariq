# ADR 0004 — API, base et déploiement

Statut : proposé — 03/12/2026 (US-020)

## Contexte

- Le client est une PWA hors ligne d'abord (ADR 0001, 0002) ; le serveur n'arrive que pour le compte et la synchronisation (US-021/022).
- Un seul développeur : le déploiement doit être automatique, les secrets hors du dépôt, les erreurs retrouvables.
- Choix déjà posés dans les spécifications techniques : API ASP.NET Core en Docker sur Render, PostgreSQL sur Supabase via EF Core + Npgsql.

## Décision

- **Un seul dépôt.** Les projets `AlFariq.Infrastructure` et `AlFariq.Api` rejoignent la solution ; le domaine est partagé avec le client (mêmes règles en local et sur le serveur). Le déploiement de la PWA (GitHub Pages) et celui de l'API sont deux workflows distincts : `deploy.yml` publie explicitement `AlFariq.Web`.
- **Le client ne dépend pas de l'API.** Aucune référence de `AlFariq.Web` vers l'API ; hors ligne et sans compte, l'appli fonctionne comme avant.
- **Base** : schéma `alfariq` (non exposé par l'API REST de Supabase), table d'historique `alfariq.__EFMigrationsHistory`. Migrations EF Core versionnées dans `AlFariq.Infrastructure/Migrations`.
- **Migrations appliquées par la CI**, jamais au démarrage de l'API : commande `dotnet run --project src/AlFariq.Api -- --migrate`, avec `MIGRATION_DATABASE_URL` (compte pouvant modifier le schéma). À l'exécution, l'API utilise `DATABASE_URL` (compte aux droits limités). Les deux acceptent l'URL `postgresql://…` fournie par Supabase.
- **Santé** : `/health` ne touche pas la base (sinon une coupure de la base ferait redémarrer le service) et renvoie version, environnement et commit ; `/health/ready` vérifie la connexion et l'absence de migration en attente (503 sinon).
- **Déploiement** : `api.yml` — analyse de secrets (gitleaks), tests, migrations, appel du « deploy hook » Render avec le commit, puis attente que `/health` renvoie ce commit. Environnements GitHub `test` (à chaque fusion sur `master`) et `production` (lancement manuel, approbation possible).
- **Secrets** : jamais dans le dépôt. Render (variables `sync: false` de `render.yaml`) et secrets des environnements GitHub ; en local, `dotnet user-secrets` ou variable d'environnement.
- **Journaux et erreurs** : une ligne JSON par événement sur la sortie standard (consultable dans Render), erreurs en `ProblemDetails` avec `traceId`. Le suivi d'erreurs externe (Sentry) reste à décider.

## Alternatives écartées

- Dépôt séparé pour l'API : domaine à publier en paquet, deux versions à synchroniser, pour un seul développeur.
- Migrations au démarrage : plusieurs instances en concurrence, compte à droits élevés présent au runtime, échec de démarrage au lieu d'un échec de CI.
- Bundle `dotnet ef migrations bundle` : un outil de plus, et pas de conversion de l'URL Supabase.
- `/health` qui interroge la base : redémarrages en cascade lors d'une indisponibilité de la base.

## Conséquences

- Premier déploiement : créer les projets Supabase et les services Render, renseigner les secrets (`docs/backend.md`).
- Formule gratuite de Render : démarrage à froid de plusieurs secondes ; la CI attend jusqu'à 10 minutes.
- Toute modification du modèle exige `dotnet ef migrations add` ; un test échoue sinon.
- La migration initiale et son instantané ont été écrits à la main (sans SDK) : à régénérer avec `dotnet ef` au premier poste équipé si le test du modèle échoue.
