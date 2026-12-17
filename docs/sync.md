# Synchronisation hors ligne / en ligne (US-022)

La synchronisation envoie les modifications faites sur l'appareil (hors ligne comprises) vers le compte, et reçoit celles des autres appareils. Elle ne fait rien sans compte connecté ni adresse d'API : l'appli reste alors entièrement locale.

## Mise en place (une fois par environnement)

1. **API (Render)** : variable `Supabase__Url` = adresse du projet Supabase du même environnement (`https://xxxx.supabase.co`, sans `/auth/v1`). Sans elle, l'API refuse tous les jetons.
   - Projet Supabase récent (clés de signature asymétriques, le cas par défaut) : rien d'autre, les clés publiques sont lues à `{Supabase__Url}/auth/v1/.well-known/jwks.json`.
   - Ancien projet qui signe encore avec le « JWT secret » partagé (HS256) : variable `Supabase__JwtSecret` (Supabase → Project Settings → JWT Keys → Legacy JWT secret). C'est un secret : jamais dans le dépôt.
2. **Migration** : `20261216000000_SyncTables` crée les tables `sync_records`, `sync_cursors` et `sync_conflicts` dans le schéma `alfariq`. Elle part avec la CI de l'API (`api.yml`), comme les précédentes.
3. **Site (GitHub Pages)** : variable de dépôt `PUBLIC_API_URL` (Settings → Secrets and variables → Actions → Variables) = adresse de l'API de test, par exemple `https://alfariq-api-test.onrender.com`. Puis relancer le déploiement du site. Sans elle, la synchronisation est désactivée.
4. **CORS** : l'origine `https://masoltani.github.io` est déjà autorisée par `render.yaml`.

## Comment ça marche

- **Un seul appel** : `POST /sync` (jeton Supabase en `Authorization: Bearer`). Il envoie les changements de l'appareil et rend ce que les autres appareils ont modifié depuis le curseur de l'appareil.
- **Documents JSON** : chaque entité locale (joueurs, matchs, inscriptions, équipes, buts, profil) est gardée telle quelle, une ligne par entité et par compte. Un nouveau type d'entité doit être ajouté à `SyncStores` (un test le vérifie).
- **File d'attente** : il n'y a pas de file à part. Une entité est « à envoyer » quand sa date de modification diffère de celle que le serveur a confirmée. Rien ne se perd si l'appli ferme entre une modification et son envoi. Les entités partent de la plus ancienne modification à la plus récente, par lots de 100 ; plusieurs modifications de la même entité sont envoyées en une fois, dans son dernier état.
- **Quand** : au démarrage, à la connexion, au retour du réseau, 3 secondes après une modification, toutes les 3 minutes, et à la demande (« Relancer »).
- **Idempotence** : l'identifiant de l'entité vient de l'appareil. Rejouer un envoi (réponse perdue, nouvel essai) donne « déjà enregistré » : ni doublon, ni nouvelle version.
- **Conflits** : la dernière modification gagne. À date égale mais contenu différent, la version du serveur l'emporte, partout. Un conflit n'existe que si l'appareil ignorait la version du serveur. La version perdante est écrite dans `sync_conflicts` (avec le contenu écarté, pour pouvoir la retrouver) et dans les journaux ; l'appareil garde aussi un journal local des versions qu'il a perdues (50 dernières).
- **Horloge** : une date plus avancée de plus de 5 minutes que l'heure du serveur est ramenée à cette heure (sinon un appareil dont l'horloge avance gagnerait tous les conflits). Les dates sont comparées à la microseconde, la précision de PostgreSQL.
- **Suppressions** : logiques (`DeletedAt`). Une suppression est une modification comme une autre et se propage.
- **Reprise** : le serveur donne à chaque enregistrement un numéro de version propre au compte, attribué sous verrou (un envoi à la fois par compte) : un appareil ne manque donc jamais un enregistrement. Si le serveur est « en retard » sur l'appareil (base vidée ou restaurée), il l'indique ; l'appareil renvoie alors tout et repart du début.

## Ce que montre l'indicateur

Une barre en haut de l'appli (et une carte dans la page Compte) :

| État | Sens |
|---|---|
| Synchronisé | Tout est à jour. |
| En attente d'envoi : n | Des modifications vont partir. |
| Synchronisation… | Un échange est en cours. |
| Hors ligne | Le serveur est injoignable ; tout est gardé et partira au retour du réseau. |
| Erreur | Cause affichée : connexion refusée, données d'un autre compte, données refusées, serveur en panne. |

« Relancer » relance tout de suite. « Actualiser » apparaît quand un autre appareil a modifié des données : la page affichée est rechargée (les pages déjà ouvertes ne se mettent pas à jour toutes seules, pour ne pas perdre une saisie en cours).

## Limites connues

- **Premier compte (US-023)** : si l'appareil contient des données, l'appli propose de les rattacher au compte. Tant que l'utilisateur n'a pas accepté, rien ne part ni n'arrive ; « Plus tard » laisse la proposition dans la page Compte. Un appareil sans données est rattaché d'office. Les identifiants sont conservés et les données locales ne sont pas effacées : un envoi interrompu reprend là où il s'est arrêté, sans doublon.
- **Un seul compte par appareil** : un appareil rattaché refuse de se synchroniser avec un autre compte (erreur « données d'un autre compte ») : se reconnecter avec le premier.
- **Profils créés séparément (US-024)** : une fois tout reçu, ils sont fusionnés en un seul, avec une seule fiche « moi » ; les inscriptions et les événements de match suivent. Le profil le plus ancien est gardé, la modification la plus récente l'emporte champ par champ, et la visibilité la plus restrictive est conservée.
- **Restauration d'une sauvegarde** (US-015) : les entités restaurées partent vers le compte comme toute modification, mais une version plus ancienne que celle du compte est écartée (la plus récente gagne). Les entités absentes du fichier restauré ne sont pas supprimées du compte.
- **Mise à jour des autres appareils** : par interrogation (toutes les 3 minutes, au retour du réseau, à la demande), pas en temps réel. Les notifications poussées viendront avec les versions mobiles.
- **Serveur gratuit** : Render endort l'API après inactivité ; le premier échange peut prendre une minute (délai d'attente de 90 secondes).
- **Précision** : l'état des tables `sync_*` n'a pas d'entités EF Core ; les évolutions de ces tables passent par des migrations écrites en SQL.
