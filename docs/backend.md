# Backend : mise en place et exploitation (US-020)

## Environnements

| | API | Base | Déclenchement |
|---|---|---|---|
| Test | service Render `alfariq-api-test` | projet Supabase de test | fusion sur `master` (`api.yml`) |
| Production | service Render `alfariq-api` | projet Supabase de production | lancement manuel de `api.yml` |

## Mise en place (une fois)

1. **Supabase** : créer deux projets (test, production). Pour chacun, noter l'URL de connexion (Project → Connect) : une pour l'API, une pour les migrations (compte `postgres` ou dédié, connexion directe ou « session pooler » ; le « transaction pooler » ne convient pas aux migrations).
2. **Render** : « New → Blueprint » sur le dépôt (`render.yaml`) crée les deux services. Saisir `DATABASE_URL` de chaque service. Récupérer le « Deploy Hook » de chaque service (Settings).
3. **GitHub** : Settings → Environments → créer `test` et `production` (approbation requise sur `production`). Dans chacun :
   - secret `MIGRATION_DATABASE_URL` ;
   - secret `RENDER_DEPLOY_HOOK_URL` ;
   - variable `API_URL` (par exemple `https://alfariq-api-test.onrender.com`) ;
   - côté site (GitHub Pages), variable de dépôt `PUBLIC_API_URL` avec la même adresse (US-022).
4. Activer *Secret scanning* et *Push protection* (Settings → Code security).
5. Supabase : activer la sécurité au niveau des lignes sur toute table créée plus tard ; le schéma `alfariq` n'est pas exposé à l'API REST de Supabase (Settings → API → Exposed schemas : ne pas l'ajouter).

## Développer en local

```bash
dotnet user-secrets set DATABASE_URL "postgresql://postgres:motdepasse@localhost:5432/alfariq" --project src/AlFariq.Api
dotnet run --project src/AlFariq.Api -- --migrate      # applique les migrations
dotnet run --project src/AlFariq.Api                   # http://localhost:5000/health
```

Nouvelle migration après une modification du modèle :

```bash
dotnet tool restore
dotnet ef migrations add NomDeLaMigration --project src/AlFariq.Infrastructure --startup-project src/AlFariq.Api
```

Ne jamais modifier une migration déjà appliquée dans un environnement.

## Exploitation

- **Synchronisation (US-022)** : `POST /sync`, protégé par le jeton Supabase. Variables de l'API : `Supabase__Url` (obligatoire pour la synchronisation) et, pour un ancien projet à clé partagée, `Supabase__JwtSecret`. Voir `docs/sync.md`.
- **Invitations (US-026)** : `POST /invitations`, `GET /invitations`, `DELETE /invitations/{id}`, `POST /invitations/accept`, `GET /invitations/joined`, `POST /invitations/preview` et la page d'aperçu publique `GET /i/{jeton}`. Variables de l'API : `Invitations__PublicUrl` (adresse publique de l'API, celle que porte le lien partagé ; sinon l'adresse de la requête) et `Invitations__AppUrl` (adresse de la PWA, vers laquelle mène la page d'aperçu, par exemple `https://masoltani.github.io/alfariq`). Les jetons sont stockés hachés, ne sont jamais journalisés (ne pas ajouter de journal du chemin de `/i/…`) et les points d'entrée ont une limite de débit (30 par minute). La migration `Invitations` doit être appliquée avant le déploiement.
- **Partage de l'équipe (US-067)** : `PUT` et `DELETE /invitations/shared/team/{équipe}`, `GET /invitations/joined/{adhésion}/team` et `DELETE /invitations/joined/{adhésion}`. Table `shared_snapshots` (migration `SharedSnapshots`, à appliquer avant le déploiement) : une copie JSON de 64 Ko au plus par organisateur et par équipe, lue seulement par ceux qui sont entrés par un lien de cette équipe. **US-068** : même table pour un match (`PUT` et `DELETE /invitations/shared/match/{match}`, `GET /invitations/joined/{adhésion}/match`), sans migration de plus.
- **Compte (US-032)** : `GET /account/export` (JSON, `no-store`) et `POST /account/delete` (`{ "confirm": true }`, connexion de moins de 10 minutes lue dans `amr`). La suppression écrit en une transaction (verrou par compte, transfert des équipes à leur premier organisateur) puis supprime l'utilisateur dans Supabase Auth : variable **`Supabase__ServiceRoleKey`** (clé `service_role`, secret : Render uniquement, jamais dans le dépôt ni l'appli). Sans elle, `POST /account/delete` répond 503 `unavailable` et ne touche à rien. Aucune migration.
- **Page publique d'un match (US-030)** : `GET /m/{jeton}` (sans compte, HTML avec balises Open Graph, `no-store`, 404 si le jeton est inconnu ou désactivé) ; `PUT`/`GET`/`DELETE /public/match/{match}` pour l'organisateur (`?renew=true` = nouveau lien). Table `public_matches` (migration `PublicMatches`, à appliquer avant le déploiement) : empreinte du jeton, contenu JSON, date ; écrite et lue par l'API seule (RLS sans politique).
- **Lecture sans effet (US-070, lot 4)** : `GET …/roster?peek=true` et `GET …/fixtures?peek=true` rendent l'état sans faire gérer l'effectif ou le calendrier par le serveur (vue vide et non gérée tant qu'aucun éditeur ne l'a ouvert). Aucune migration.
- **Calendrier partagé (US-070, lot 3)** : `GET`/`POST`/`PUT`/`DELETE` sous `/invitations/team/{équipe}/fixtures` et `/invitations/joined/{adhésion}/fixtures` ; `DELETE /invitations/team/{équipe}/fixtures` reprend le calendrier. Tables `team_fixtures` et `team_fixtures_state` (migration `TeamFixtures`, à appliquer avant le déploiement). Même contrôle de version que l'effectif.
- **Effectif partagé (US-070, lot 2)** : `GET`/`POST`/`PUT`/`DELETE` sous `/invitations/team/{équipe}/roster` (propriétaire) et `/invitations/joined/{adhésion}/roster` (président, entraîneur, organisateur) ; `DELETE /invitations/team/{équipe}/roster` reprend l'effectif. Tables `team_roster` et `team_roster_state` (migration `TeamRoster`, à appliquer avant le déploiement). Version par ligne vérifiée dans le `UPDATE`/`DELETE` : conflit = 409 `conflict`.
- **Journal (US-070, lot 1)** : `GET /invitations/journal` (propriétaire) et `GET /invitations/joined/{adhésion}/journal` (membre, sans les lignes de liens). Table `team_journal` (migration `TeamJournal`, à appliquer avant le déploiement), 200 lignes et 90 jours au plus par équipe ou match, écriture au mieux.
- **Finitions des liens (US-071)** : colonnes `role` et `starts_offset_minutes` sur `invitations` (migration `InvitationFinishing`, à appliquer avant le déploiement) ; purge des liens inutilisés expirés ou révoqués depuis plus de 7 jours à la lecture de la liste ; le rôle du lien ne monte jamais celui d'un membre vers le bas.
- **Rôles d'équipe (US-069)** : `PUT /invitations/team/{équipe}/members/{compte}/role` (propriétaire) et `POST /invitations/joined/{adhésion}/links` (président, entraîneur, organisateur). Table `team_roles` (migration `TeamRoles`, à appliquer avant le déploiement). Le rôle n'est jamais lu dans l'instantané publié.
- **Notifications (US-031)** : `GET /notifications`, `GET /notifications/unread`, `POST /notifications/read`. Table `notifications` (migration `Notifications`, à appliquer avant le déploiement) ; création à la volée, sans tâche planifiée.
- **Liaison joueur ↔ compte (US-028)** : pas de table ni de migration ; le compte des membres est renvoyé à l'organisateur de leurs liens, et la copie du match porte les comptes reliés.
- **Liste d'attente (US-029)** : `POST /invitations/shared/match/{match}/promote` (organisateur). Migration `WaitingList` (à appliquer avant le déploiement) ; comptage de places sous `pg_advisory_xact_lock`.
- **Réponses des invités (US-027)** : `POST /invitations/joined/{adhésion}/respond`. Table `rsvp_responses` (migration `Rsvp`, à appliquer avant le déploiement). Le retrait automatique des « peut-être » se fait à la lecture, sans tâche planifiée.
- **Santé** : `GET /health` (processus vivant, version, commit) ; `GET /health/ready` (base joignable et à jour, 503 sinon).
- **Journaux** : Render → service → Logs (une ligne JSON par événement). Une réponse d'erreur contient `traceId` : le rechercher dans les journaux.
- **Retour arrière** : redéployer le commit précédent depuis Render ; une migration s'annule par une nouvelle migration corrective.
- **Formule gratuite** : le service s'endort après inactivité ; la première requête met plusieurs secondes.
