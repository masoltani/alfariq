# ADR 0006 — Synchronisation : documents JSON, dernière modification gagnante

Statut : proposé — 16/12/2026 (US-022)

## Contexte

- Le client est hors ligne d'abord (ADR 0002) : les données vivent dans IndexedDB, un document JSON par entité, avec identifiant créé côté client, dates en UTC et suppression logique.
- Un seul développeur, un serveur gratuit qui s'endort, des appareils qui coupent le réseau n'importe quand.
- Les écrans qui lisent les données par compte (statistiques, matchs publics, équipes) viendront plus tard et pourront avoir besoin de tables relationnelles.

## Décision

- **Documents JSON génériques côté serveur** : une table `sync_records` (compte, magasin, identifiant, contenu `jsonb`, dates, version), qui reflète les magasins locaux. L'API ne connaît pas la forme des entités ; seul l'identifiant du contenu est vérifié. Ajouter un champ à une entité ne demande aucune migration. Les tables relationnelles viendront avec les fonctions qui en ont besoin (partage, matchs publics), alimentées depuis ces documents ou à leur place.
- **SQL direct (Npgsql) plutôt qu'EF Core** pour ces tables : verrou par compte (`SELECT … FOR UPDATE`), `jsonb` et ordre de version sont plus simples et plus sûrs à écrire en SQL, et la migration n'a pas besoin d'un modèle EF à tenir à jour. La logique est derrière `ISyncStore`, ce qui permet de la tester avec une version en mémoire.
- **Un seul appel `POST /sync`** : envoi des changements puis réception des nouveautés. Moins d'allers-retours avec un serveur qui met du temps à se réveiller.
- **Pas de file d'attente persistante** : l'état « à envoyer » se déduit de l'écart entre chaque entité et la version que le serveur a confirmée. Pas de seconde écriture à garder cohérente avec la première, donc rien à perdre si l'appli ferme entre les deux ; les modifications répétées d'une même entité partent ensemble.
- **Idempotence par identifiant et date** : l'envoi est un « crée ou remplace » ; rejouer la même version est reconnu et ne change rien.
- **Dernière modification gagnante**, comparée à la microseconde, avec la version du serveur pour départager une égalité (même résultat sur tous les appareils). Une date de modification trop en avance sur l'horloge du serveur est ramenée à son heure. Un conflit n'est constaté que si l'appareil ignorait la version du serveur (il envoie la date qu'il connaît) ; la version perdue est conservée dans `sync_conflicts`.
- **Numéros de version par compte, attribués sous verrou** : le curseur d'un appareil (« j'ai tout reçu jusqu'à n ») est fiable, sans rien manquer à cause d'écritures simultanées.
- **L'API valide les jetons de Supabase** (signature par les clés publiques JWKS, ou clé partagée HS256 pour un ancien projet ; émetteur, audience `authenticated`, durée). Elle n'intervient toujours pas dans la connexion (ADR 0005). L'utilisateur est le `sub` du jeton ; chaque requête ne voit que les lignes de ce compte.
- **Sécurité des tables** : RLS activée sans politique et droits retirés aux rôles publics de Supabase ; seule l'API y accède, et son filtre par compte est la règle d'accès.
- **Données d'un autre compte** : un appareil rattaché à un compte refuse de se synchroniser avec un autre, plutôt que de mélanger les données de deux personnes.

## Alternatives écartées

- **Un schéma relationnel complet par entité** : beaucoup de migrations et de code pour six types encore en mouvement, sans besoin de requête côté serveur à ce stade.
- **File d'opérations (journal d'envoi)** : exige une écriture atomique avec l'entité, que le stockage du navigateur ne donne pas ici ; elle double les cas d'erreur.
- **Fusion champ par champ (CRDT)** : trop lourd pour des fiches de joueurs et de matchs modifiées surtout par une personne ; la dernière modification gagnante suffit et se comprend.
- **Horloge logique ou version par entité fournie par le serveur** : plus robuste que les dates, mais impose un aller-retour avant chaque modification hors ligne ; à reconsidérer si les conflits deviennent fréquents.
- **PostgREST de Supabase depuis le client** : écarté dès l'ADR de l'API (contrôles dans l'API, pas dans des règles de base).

## Conséquences

- La détection des modifications repose sur `UpdatedAt` : tout code qui écrit une entité doit passer par le dépôt (qui le met à jour). La restauration de sauvegarde le respecte.
- Les écrans déjà ouverts ne se rafraîchissent pas seuls quand un autre appareil modifie des données : bouton « Actualiser ».
- Les tables `sync_*` sont créées par une migration écrite en SQL (hors modèle EF) ; toute évolution suit le même chemin.
- Le premier rattachement des données locales au compte demande l'accord de l'utilisateur (US-023) ; il n'y a pas de migration à part, c'est la synchronisation ordinaire une fois l'appareil rattaché.
