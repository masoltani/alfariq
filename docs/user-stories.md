# AlFariq — User stories

Version 0.1 — 22/11/2026
Statut : brouillon à valider

---

## 1. Comment lire ce document

### 1.1 Principes de découpage

- Les user stories (US) sont **numérotées et classées dans l'ordre de développement prévu**. Une US ne dépend que d'US de numéro inférieur (sauf mention contraire). Exception : les US-033 à US-039 (équipe, convocations, saisons) puis les US-048, US-049 et US-066 (postes notés et formations) ont reçu les premiers numéros libres mais se développent en R0, avant R1 ; l'US-025 dépend des premières. De même, les US-067 à US-071 (partage des données après invitation) ont reçu les premiers numéros libres mais se développent en R1 juste après l'US-026 et avant l'US-027, qui dépend de l'US-068.
- Le développement avance par **releases (R0 à R6)**. Chaque release est utilisable seule et apporte de la valeur.
- **R0 est un MVP 100 % hors ligne** : aucun compte, aucun serveur, les données restent sur l'appareil. Il permet de tester l'utilité réelle du produit auprès de vrais utilisateurs sans dépendre de l'infrastructure.
- **R1 ajoute les comptes, la synchronisation et les invitations de joueurs réels** : c'est le vrai début du côté « social » de l'appli.
- Les US de R0 et R1 sont détaillées avec critères d'acceptation. Les US des releases suivantes sont volontairement plus courtes : elles seront détaillées juste avant leur développement.
- Les US marquées **[Enabler]** sont techniques. Elles ne sont pas visibles par l'utilisateur mais conditionnent les suivantes.

### 1.2 Format

> **US-xxx — Titre**
> En tant que *[rôle]*, je veux *[action]* afin de *[bénéfice]*.
> Priorité : M (Must) / S (Should) / C (Could) — Taille : S / M / L — Dépend de : US-xxx
> Critères d'acceptation : liste de comportements vérifiables.

Tailles indicatives pour un seul développeur : **S** = environ 1 à 2 jours, **M** = 3 à 5 jours, **L** = plus d'une semaine (à redécouper avant de commencer).

### 1.3 Définition de « terminé » (DoD)

Une US est terminée quand :
1. Les critères d'acceptation sont vérifiés (manuellement ou par test).
2. Le comportement **hors ligne** est vérifié lorsque l'US touche des données (R0 : toujours hors ligne ; ensuite : mode avion testé).
3. Les textes sont en français via des ressources de traduction (pas de texte en dur).
4. L'écran est utilisable sur mobile (360 px de large) et au clavier.
5. Les tests automatisés pertinents sont écrits et la CI est verte.
6. Le déploiement sur l'environnement de test fonctionne.

### 1.4 Rôles utilisés

Les rôles ne sont pas des types de compte fixes mais des **rôles contextuels** (voir spécifications fonctionnelles) :

| Rôle | Description |
|---|---|
| **Utilisateur** | Toute personne qui utilise l'appli, avec ou sans compte. |
| **Joueur** | Participe à un match ou à une séance. |
| **Organisateur** | Crée et gère un match ou une séance. |
| **Entraîneur** | Gère la composition, les séances et les retours d'une équipe. |
| **Président d'équipe** | Gère les membres et les rôles d'une équipe. |
| **Visiteur** | Personne sans compte qui consulte un lien partagé. |

---

## 2. Vue d'ensemble des releases

| Release | Thème | Contenu principal | Connexion requise |
|---|---|---|---|
| **R0** | MVP hors ligne « Match entre potes » | Joueurs, match, équipes, score, historique, stats simples, partage WhatsApp, sauvegarde, langues (français, anglais, arabe), cartons, remplacements, buts contre son camp et chronomètre facultatif, match d'une seule équipe, équipe locale avec convocations, composition, statistiques, saison et calendrier (US-033 à US-039), postes favoris notés, attribution automatique et formations recommandées (US-048, US-049, US-066) | Non |
| **R1** | Comptes et invitations | Compte, synchronisation, équipes, invitations, partage lecture seule des équipes et matchs (US-067 à US-071), RSVP, liste d'attente, remplaçants | Oui (avec repli hors ligne) |
| **R2** | Organisation | Terrains, réservations, matchs privés/publics, rappels | Oui |
| **R3** | Évaluations et retours | Postes, compétences, notes et commentaires, retours entre joueurs | Oui |
| **R4** | Entraînements et compétitions | Séances, ligues/coupes, classements, statistiques avancées | Oui |
| **R5** | Médias, confiance, finition | Photos, validation de profil, notifications push, relecture des traductions, administration | Oui |
| **R6** | Applications natives | Mobile (notifications, localisation), desktop (organisateurs) | Oui |

---

## 3. Release R0 — MVP hors ligne

**Objectif :** un organisateur peut, depuis son téléphone et sans compte, préparer un match entre amis (joueurs, équipes équilibrées, composition), partager la composition dans un groupe WhatsApp, saisir le score et retrouver l'historique. Tout fonctionne sans réseau après la première visite.

**Critère de réussite de la release :** des utilisateurs réels organisent au moins 3 matchs de suite avec l'appli et la réutilisent sans qu'on le leur demande.

### US-001 — [Enabler] Socle de l'application installable
En tant que développeur, je veux un squelette d'application PWA (structure de solution, navigation, thème, service worker, manifeste) afin de pouvoir livrer des fonctionnalités rapidement et installables.
Priorité : M — Taille : M
Critères d'acceptation :
- L'appli s'ouvre dans le navigateur et peut être installée sur l'écran d'accueil (Android et iOS).
- Après une première visite en ligne, l'appli s'ouvre en mode avion.
- Une nouvelle version déployée est détectée et l'utilisateur est invité à recharger.
- La solution est découpée en projets (voir spécifications techniques) et la CI compile et exécute les tests.

### US-002 — [Enabler] Stockage local et accès aux données
En tant que développeur, je veux une couche de stockage local (IndexedDB) derrière une interface de dépôt (repository) afin de pouvoir remplacer ou compléter le stockage plus tard (synchronisation).
Priorité : M — Taille : M — Dépend de : US-001
Critères d'acceptation :
- Les entités sont identifiées par des GUID générés côté client et portent `CreatedAt`, `UpdatedAt`, `DeletedAt` (suppression logique).
- Un mécanisme de migration de schéma local existe (version de base locale).
- L'appli demande le stockage persistant au navigateur lorsque c'est possible.
- Des tests couvrent la création, la lecture, la modification et la suppression logique.

### US-003 — Indicateur d'état et écran d'accueil
En tant qu'utilisateur, je veux voir en un coup d'œil si l'appli est hors ligne et retrouver mes prochains matchs sur l'accueil afin de savoir où j'en suis.
Priorité : S — Taille : S — Dépend de : US-001
Critères d'acceptation :
- Un bandeau discret indique l'état hors ligne et disparaît au retour du réseau.
- L'accueil affiche le prochain match (s'il existe), un bouton « Créer un match » et l'accès aux joueurs.
- Un état vide explicite guide le premier lancement.

**Note (US-003)** : tant que les matchs n'existent pas, l'accueil lit `IUpcomingMatchQuery` (implémentation vide à l'époque) et « Créer un match » ouvrait une page d'attente (`/matchs/nouveau`). US-006 a fourni la lecture réelle (`UpcomingMatchQuery`) et le formulaire.

### US-004 — Créer mon profil local
En tant qu'utilisateur, je veux saisir mon nom ou pseudo, mon sport par défaut et mon poste préféré afin de personnaliser l'appli sans créer de compte.
Priorité : M — Taille : S — Dépend de : US-002
Critères d'acceptation :
- Le profil est créé en moins de 30 secondes (seul le pseudo est obligatoire).
- Le sport par défaut est « Football » ; la liste de sports est extensible.
- Le profil local est modifiable et persiste après fermeture de l'appli.
- Je suis ajouté automatiquement à mon répertoire de joueurs.

**Note (US-004)** : le catalogue des sports et des postes est dans `SportCatalog` (domaine). Le joueur « moi » est lié au profil par `Player.ProfileId` ; son nom et son poste sont réécrits à chaque enregistrement du profil. US-005 décidera s'il peut être modifié, archivé ou supprimé depuis le répertoire.

### US-005 — Gérer mon répertoire de joueurs
En tant qu'organisateur, je veux ajouter, modifier, archiver et retrouver des joueurs (nom, poste préféré, niveau perçu optionnel) afin de composer rapidement mes matchs.
Priorité : M — Taille : M — Dépend de : US-002
Critères d'acceptation :
- On peut ajouter un joueur avec seulement un prénom ou un pseudo.
- Le niveau perçu est une valeur de 1 à 5, facultative.
- Un joueur archivé n'apparaît plus dans les sélections mais reste visible dans l'historique des matchs passés.
- La recherche et le tri par nom fonctionnent sur au moins 200 joueurs sans ralentissement visible.
- Les doublons de nom déclenchent un avertissement, pas un blocage.

**Note (US-005)** : le joueur « moi » tient son nom et son poste du profil ; seul son niveau se modifie dans le répertoire, et il ne s'archive pas. Les futures sélections (US-007) utilisent `PlayerService.ListSelectableAsync` ; l'historique retrouve un joueur avec `FindAsync`, même archivé. La suppression d'un joueur (RG-JOU-04) et les notes privées (RG-JOU-01) ne sont pas dans cette US.

### US-006 — Créer un match
En tant qu'organisateur, je veux créer un match avec date, heure, lieu (texte libre), sport, format (par exemple 5 contre 5, 7 contre 7, 11 contre 11) et durée afin de préparer la rencontre.
Priorité : M — Taille : M — Dépend de : US-005
Critères d'acceptation :
- Les champs date, heure et format sont obligatoires ; le lieu et les notes sont facultatifs.
- Le format fixe le nombre de joueurs par équipe et reste modifiable.
- Un match est créé à l'état « Planifié ».
- On peut modifier, dupliquer et supprimer (suppression logique) un match.
- « Dupliquer » préremplit un nouveau match (même lieu, même format, mêmes joueurs, date + 7 jours).

**Note (US-006)** : les joueurs d'un match sont des entités `MatchParticipant` ; US-007 ajoutera leur sélection. La duplication reprend le sport, le format, la durée, l'heure et le lieu à J+7, ainsi que les joueurs non archivés (inscrits à l'enregistrement de la copie) ; les notes ne sont pas reprises. Un match reste « à venir » tant qu'il n'est pas terminé (début + durée).

### US-007 — Choisir les joueurs d'un match
En tant qu'organisateur, je veux sélectionner les joueurs présents depuis mon répertoire (et en ajouter un à la volée) afin de savoir qui joue.
Priorité : M — Taille : S — Dépend de : US-006
Critères d'acceptation :
- La sélection se fait en quelques taps (cases à cocher, recherche).
- Un compteur indique « X joueurs sur Y attendus ».
- L'ajout rapide d'un joueur depuis cet écran l'ajoute aussi au répertoire.
- Un avertissement apparaît si le nombre de joueurs est inférieur ou supérieur au format, sans bloquer.

**Note (US-007)** : le nombre de joueurs attendus est le double du format (`Match.ExpectedPlayers`). La sélection (`/matchs/{id}/joueurs`, `SquadService`) est enregistrée à chaque case cochée ; retirer un joueur supprime logiquement son inscription. Un joueur archivé reste sur les matchs où il est inscrit, mais ne s'ajoute pas à un autre. Les statuts de participant (RG-PRS-01) ne sont pas dans cette US.

### US-008 — Composer les équipes à la main
En tant qu'organisateur, je veux répartir les joueurs entre deux équipes (A et B) afin de définir la composition du match.
Priorité : M — Taille : M — Dépend de : US-007
Critères d'acceptation :
- Chaque joueur est assigné à l'équipe A, à l'équipe B, ou reste « non assigné ».
- On peut nommer et colorer chaque équipe.
- On peut déplacer un joueur d'une équipe à l'autre en un geste (glisser-déposer ou bouton).
- Un joueur ne peut pas être dans deux équipes en même temps.
- La composition est enregistrée automatiquement.

**Note (US-008)** : l'équipe d'un joueur est `MatchParticipant.Side` (un seul champ, donc jamais deux équipes) ; le nom et la couleur sont dans `MatchSide`, créé à la première personnalisation (`LineupService`, `/matchs/{id}/equipes`). Le déplacement se fait par boutons A / B ; le glisser-déposer n'est pas fourni. Un joueur retiré du match perd son équipe. La duplication d'un match ne reprend pas la composition. L'annulation de la dernière action (RG-COM-06) n'est pas dans cette US.

### US-009 — Proposer des équipes équilibrées
En tant qu'organisateur, je veux qu'une suggestion de répartition équilibrée soit calculée à partir du niveau perçu afin de gagner du temps et d'éviter les débats.
Priorité : S — Taille : M — Dépend de : US-008
Critères d'acceptation :
- Le calcul se fait localement, sans réseau.
- L'écart total de niveau entre les deux équipes est minimal et les effectifs diffèrent d'au plus un joueur.
- Les joueurs sans niveau reçoivent un niveau par défaut (3) et un avertissement l'indique.
- L'organisateur peut verrouiller certains joueurs dans une équipe avant de relancer le calcul.
- Un bouton « Autre proposition » donne une répartition différente d'un score équivalent.
- La suggestion n'est jamais appliquée sans validation.

**Note (US-009)** : le calcul est dans le domaine (`TeamBalancer`), exact et local ; l'écran `/matchs/{id}/equipes/proposition` n'enregistre rien avant « Appliquer ». Il cherche d'abord le plus petit écart de niveau, puis, à écart égal, sépare les joueurs d'un même poste (RG-EQU-07, étendue à tous les postes du sport du match, gardiens d'abord). « Autre proposition » garde la tolérance de 1 point (RG-EQU-05) : le niveau total étant fixe, les écarts possibles vont de 2 en 2, l'écart reste donc identique. Échanger les deux équipes ne compte pas comme une autre proposition. Les verrous valent pour la visite de l'écran et ne sont pas enregistrés. Le niveau combiné aux évaluations (RG-EQU-01, à partir de R3) n'est pas dans cette US.

### US-010 — Attribuer des postes et visualiser la composition
En tant qu'organisateur, je veux affecter un poste à chaque joueur et voir la composition sur un terrain schématique afin d'avoir une vue claire de l'équipe.
Priorité : S — Taille : L — Dépend de : US-008
Critères d'acceptation :
- Le catalogue de postes du football est fourni (gardien, défenseur, milieu, attaquant, avec variantes).
- Quelques formations prédéfinies existent selon le format (par exemple 4-4-2 en 11 contre 11, 2-2-1 en 5 contre 5).
- Un joueur peut être placé sur un emplacement du terrain et remplacé par un autre.
- Le visuel reste lisible sur un écran de téléphone en mode portrait.
- Les postes sont optionnels : la composition sans postes reste valide.

**Note (US-010)** : le catalogue ajoute des variantes aux quatre postes du football (`SportCatalog`) ; l'équilibrage (US-009) les compte comme leur poste général. Les formations sont dans `FormationCatalog` : 2-1-1, 1-2-1 et 2-2-1 (sans gardien attitré, 2-2-1 faisant cinq joueurs) en 5 contre 5 ; 2-3-1, 3-2-1 et 2-2-2 en 7 contre 7 ; 4-4-2, 4-3-3, 4-2-3-1 et 3-5-2 en 11 contre 11. Sur le terrain (`/matchs/{id}/equipes/terrain`, une équipe à la fois), le poste vient de l'emplacement (`MatchParticipant.Slot`, `MatchSide.FormationCode`) ; placer un joueur déjà sur le terrain échange les deux places. Sans formation (autre sport, format libre ou par choix), un poste se donne joueur par joueur. Changer un joueur d'équipe libère son emplacement. Si le format du match change, la formation enregistrée n'est plus appliquée. Le glisser-déposer et l'annulation (RG-COM-06) ne sont pas dans cette US.

### US-011 — Partager la composition
En tant qu'organisateur, je veux partager la composition (image ou texte) vers WhatsApp ou une autre appli afin d'informer tout le monde sans qu'ils aient l'appli.
Priorité : M — Taille : M — Dépend de : US-008
Critères d'acceptation :
- Un bouton « Partager » utilise le partage natif de l'appareil lorsqu'il est disponible.
- Un repli « Copier le texte » existe lorsque le partage natif est indisponible.
- Le texte contient date, heure, lieu, équipes et joueurs, lisible dans WhatsApp.
- Une image de la composition est générée localement.

**Note (US-011)** : l'écran `/matchs/{id}/partage` montre le message et l'image avant l'envoi. La même carte (`LineupCardBuilder`) donne les deux ; elle ne contient ni les niveaux (RG-JOU-06) ni les notes du match. Le partage passe par `IShareService` (navigateur : `share.js`) ; l'image est dessinée sur un canevas (`lineup-image.js`), avec le terrain pour une équipe qui a une formation et des joueurs placés. « Copier le texte » reste proposé même quand le partage natif existe ; sans partage de fichiers, l'image se télécharge. Texte et image se partagent séparément. La page de match en ligne est l'US-030.

### US-012 — Saisir le résultat d'un match
En tant qu'organisateur, je veux saisir le score et, si je le souhaite, les buteurs afin de garder une trace des résultats.
Priorité : M — Taille : M — Dépend de : US-008
Critères d'acceptation :
- Le score de chaque équipe se saisit en deux taps (boutons + et −).
- Les buteurs et passeurs sont facultatifs.
- Le statut du match passe à « Terminé » et le résultat reste modifiable.
- Un match peut être « Annulé » avec un motif facultatif.
- Les buts saisis par joueur sont cohérents avec le score (avertissement en cas d'écart).

**Note (US-012)** : la saisie est sur `/matchs/{id}/resultat` (`ResultService`). Le match passe « Terminé » à la validation, pas au premier tap (RG-RES-05) ; le score est porté par `MatchSide.Score`. Les buts et passes sont des `MatchEvent` (magasin `match_events`, migration 5) désignés par match et joueur, sans minute pour l'instant ; seuls les joueurs d'une équipe comptent. Buteurs et passeurs ne sont proposés que pour le football, le futsal et le handball. L'écart est signalé par équipe dès qu'au moins un but y est attribué. Seul un match « Planifié » s'annule ; il peut être rétabli, et un résultat saisi par erreur peut être effacé. Le sport et le format d'un match terminé sont figés (RG-MAT-02).

### US-013 — Historique des matchs
En tant qu'utilisateur, je veux consulter la liste de mes matchs passés et à venir, filtrer par statut et ouvrir le détail afin de retrouver une rencontre.
Priorité : M — Taille : S — Dépend de : US-012
Critères d'acceptation :
- Deux onglets : « À venir » et « Passés ».
- Le détail d'un match affiche équipes, composition, score et buteurs.
- Un match peut être retrouvé par date ou par nom de joueur.

**Note (US-013)** : la liste `/matchs` filtre les deux onglets à la fois par nom de joueur (partie du nom, sans tenir compte de la casse ni des accents) et par jour affiché (`MatchSearch`, `MatchHistoryService`) ; les joueurs archivés ou supprimés restent trouvables sur leurs matchs (RG-JOU-03 et 04). Le filtre par statut ne propose que les statuts présents dans l'onglet et n'apparaît que s'il y en a au moins deux ; un match passé sans résultat reste « Planifié ». L'onglet et la recherche sont gardés tant que l'application est ouverte (`MatchListState`). La fiche présente la composition comme le partage : formation dès qu'un joueur est placé, titulaires depuis le gardien, puis remplaçants ; le terrain dessiné reste sur son écran. Le filtrage se fait en mémoire, sans index IndexedDB à ce stade.

### US-014 — Statistiques de base
En tant qu'utilisateur, je veux voir mes statistiques et celles de mes joueurs (matchs joués, victoires, nuls, défaites, buts) afin de mesurer l'évolution.
Priorité : S — Taille : M — Dépend de : US-012
Critères d'acceptation :
- Les statistiques sont calculées à partir de l'historique, sans donnée dupliquée.
- Un classement des joueurs par victoires ou par buts est disponible.
- On peut filtrer sur une période.
- Les statistiques ne prennent en compte que les matchs « Terminés ».

**Note (US-014)** : `/statistiques` (depuis l'accueil et les joueurs) montre « Mes statistiques » puis le classement ; `/statistiques/joueurs/{id}` détaille un joueur. Tout est recalculé à partir des matchs, équipes, scores et buteurs (`StatsCalculator`, `StatisticsService`), sans nouveau magasin. Un joueur a joué s'il est dans une équipe d'un match « Terminé » (RG-STA-04) ; un match terminé sans équipes est signalé et ne compte pas, y compris dans la présence (matchs joués sur matchs comptés). Périodes (RG-STA-05) : depuis le début, mois en cours, saison en cours (1er juillet – 30 juin) ou dates au choix, bornes comprises. Classement par victoires ou par buts ; à égalité, le moins de matchs joués passe devant, puis les ex æquo partagent leur place. Tous les sports sont additionnés.

### US-015 — Exporter et importer mes données
En tant qu'utilisateur, je veux sauvegarder toutes mes données dans un fichier et les restaurer afin de ne rien perdre si mon navigateur efface le stockage ou si je change d'appareil.
Priorité : M — Taille : M — Dépend de : US-002
Critères d'acceptation :
- L'export génère un fichier JSON versionné contenant toutes les entités.
- L'import vérifie la version, signale les conflits et propose « Fusionner » ou « Remplacer ».
- Un rappel invite à sauvegarder après un certain nombre de matchs saisis ou de jours sans export.
- Un fichier invalide est refusé avec un message clair, sans modifier les données existantes.

**Note (US-015)** : écran `/sauvegarde` (depuis « Plus », le rappel de l'accueil et, sans profil, « J'ai déjà une sauvegarde »). Le fichier JSON porte `application`, `formatVersion` (1), `appVersion`, `exportedAt` et les six listes d'entités, supprimées comprises ; les préférences (thème, nouveautés lues) n'en font pas partie. Téléchargement en `.json` ; le partage envoie le même contenu en `.txt`, Chrome refusant de partager un `.json`. Tout changement des données enregistrées doit augmenter `BackupCodec.FormatVersion` et garder la lecture des versions précédentes. Un fichier est vérifié en entier avant tout (50 Mo au plus) et l'écriture se fait en une seule transaction IndexedDB. **Fusionner** : pour un joueur ou le profil, la dernière modification l'emporte (celle de l'appareil à égalité), mais le joueur de la personne de l'appareil ne peut pas être délié ni modifié par le fichier d'une autre personne ; un match est gardé en entier avec ses inscriptions, équipes et buts, pour ne pas doubler les buts ; une suppression plus récente reste appliquée. Deux profils différents : celui de l'appareil est gardé et il faut dire, sans réponse présélectionnée, si l'autre est la même personne (son historique rejoint alors le joueur de l'appareil) ou une autre (elle devient un joueur ordinaire). Deux joueurs de même nom restent distincts. **Remplacer** : annonce ce qui sera perdu, puis demande confirmation. **Rappel** : après 5 matchs saisis depuis la dernière sauvegarde, ou 14 jours sans sauvegarde avec des données modifiées ; « Plus tard » le reporte de 7 jours. Une sauvegarde est comptée au tap sur « Télécharger » ou après un partage réussi.

### US-016 — Paramètres de base
En tant qu'utilisateur, je veux régler la langue (français pour commencer), le thème clair/sombre et mon sport par défaut afin d'adapter l'appli.
Priorité : C — Taille : S — Dépend de : US-004
Critères d'acceptation :
- Le thème suit par défaut celui de l'appareil et peut être forcé.
- Tous les textes passent par des ressources de traduction.
- Un lien « À propos » indique la version et le mode de stockage des données.

### US-017 — Versionnement et journal des changements
En tant qu'utilisateur, je veux voir la version que j'utilise et lire ce qui a changé depuis ma dernière visite afin de comprendre les nouveautés et de savoir si mon appli est à jour ; en tant que développeur, je veux une source unique pour la version et pour le journal afin de publier sans oubli.
Priorité : S — Taille : S — Dépend de : US-001 (la sélection de la langue d'affichage vient avec US-018)
Critères d'acceptation :
- La version suit le **versionnement sémantique** (`MAJEUR.MINEUR.CORRECTIF`, avant 1.0 : chaque lot de fonctionnalités incrémente le numéro mineur) et est définie **en un seul endroit** (`Directory.Build.props`). L'écran « À propos » l'affiche, sans suffixe de build.
- Le journal des changements est un **fichier unique et versionné** (`changelog.json`), embarqué dans l'appli : il s'affiche **sans réseau**. Chaque entrée porte une version, une date (AAAA-MM-JJ) et des changements classés en *Nouveautés*, *Améliorations* ou *Corrections*.
- Chaque changement est rédigé en **français (obligatoire), anglais et arabe (facultatifs pour l'instant)**. Un texte absent dans la langue d'affichage est remplacé par le français, balisé avec sa langue et son sens d'écriture (`lang`, `dir`) pour s'afficher correctement, y compris en arabe (de droite à gauche).
- Un écran « Nouveautés » liste les versions de la plus récente à la plus ancienne et repère la version installée. Il est accessible depuis « À propos ».
- Après une mise à jour, un bandeau discret propose de voir les nouveautés (une seule fois par version, fermable). Il n'apparaît **jamais au premier lancement**, ni quand le journal ne contient rien de nouveau depuis la dernière version vue.
- Des contrôles automatiques échouent si : une version est invalide ou en double, les entrées ne sont pas classées, une date est invalide, un texte français manque, une langue inconnue apparaît, ou si la **dernière entrée du journal ne correspond pas à la version de l'appli**.

**Analyse (US-017)**
- *Pourquoi maintenant :* R0 sera testé par de vrais utilisateurs ; leur dire ce qui change (et savoir quelle version ils ont quand ils font un retour) vaut mieux que de le découvrir par hasard. Le mécanisme de mise à jour (US-001) existe déjà ; cette US lui donne un sens lisible.
- *Source unique :* un seul fichier de journal, lu par l'appli et vérifié en test. Un `CHANGELOG.md` séparé divergerait tôt ou tard ; il pourra être généré à partir du JSON si besoin (notes de version GitHub).
- *Langues :* l'interface reste en français jusqu'à US-018, mais les données du journal sont prêtes pour l'anglais et l'arabe. Les traductions arabes et anglaises sont à faire relire avant publication (hors R0, le français fait foi).
- *Hors périmètre :* notes de version envoyées par notification (R5), journal côté serveur (R1), numéro de build ou identifiant de commit affiché (utile au support, à ajouter si besoin).
- *Risques :* oublier de mettre à jour le journal (couvert par le contrôle de cohérence) ; bandeau jugé intrusif (limité à une fois par version, fermable) ; stockage du « dernier numéro vu » effacé par le navigateur (le bandeau ne s'affiche alors pas : sans gravité).

### US-018 — Langues (français, anglais, arabe) et calendrier grégorien ou hijri
En tant qu'utilisateur (testeur de culture ou d'environnement différent), je veux utiliser l'appli en français, en anglais ou en arabe, et voir les dates au format grégorien ou hijri afin de la comprendre et de l'utiliser naturellement.
Priorité : S — Taille : L (à livrer en deux lots : 1. langues et écriture de droite à gauche, 2. calendrier hijri) — Dépend de : US-016, US-017
Critères d'acceptation :
- Une carte « Langue » sur la page « Plus » propose Français, English et العربية (chaque langue est écrite dans sa propre langue). Au premier lancement, l'appli suit la langue de l'appareil si elle est prise en charge, sinon le français ; le choix est modifiable à tout moment et s'applique immédiatement, sans perte de données.
- Tous les textes de l'interface existent dans les trois langues, y compris les messages d'erreur, les noms de sports, de postes et de formations, le journal des changements et le message de partage de la composition. Un contrôle automatique échoue si une clé française manque en anglais ou en arabe, ou si un texte contient une clé brute.
- En arabe, l'écran passe de droite à gauche : la page porte `lang` et `dir` (`rtl`), la mise en page utilise des propriétés logiques (début/fin, pas gauche/droite), les icônes directionnelles sont inversées, les éléments qui doivent rester de gauche à droite (scores, numéros, horaires, pseudos latins) ne sont pas déformés. L'écran reste utilisable sur 320 px, sans défilement horizontal ni élément coupé.
- Un réglage « Calendrier » propose Grégorien (par défaut) ou Hijri. Il change l'affichage de toutes les dates (liste et détail des matchs, filtres de période, statistiques, rappel de sauvegarde, journal des changements, message de partage) ; les noms de mois suivent la langue d'affichage.
- Le calendrier hijri est le calendrier civil Umm al-Qura. Les dates restent **enregistrées en grégorien (UTC)** : changer de calendrier ou de langue ne modifie aucune donnée, ni le fichier de sauvegarde, ni les statistiques.
- La saisie d'une date reste grégorienne ; avec le calendrier hijri, la date hijri correspondante s'affiche sous le champ pour confirmer le jour choisi.
- La langue et le calendrier sont enregistrés sur l'appareil et ne font pas partie du fichier de sauvegarde (comme le thème). Un texte absent d'une langue s'affiche en français (jamais de clé brute), marqué avec sa langue et son sens d'écriture.
- Le français reste inchangé et sert de référence : les tests existants passent sans modification.

**Note (US-018, lot 1)** : la langue est choisie par `language-boot.js` avant le démarrage de Blazor (choix enregistré, sinon langue de l'appareil, sinon français), qui règle `lang` et `dir` puis donne la culture à `Blazor.start`. Changer de langue enregistre le choix et recharge l'appli (`LanguageService`). Les traductions sont dans `Strings.en.resx` et `Strings.ar.resx` ; un test vérifie que chaque texte français y figure avec les mêmes paramètres. 
**Note (US-018, lot 2)** : le calendrier d'affichage (`gregorian` par défaut, ou `hijri`) est lu comme la langue, au démarrage, et changer de réglage recharge l'appli. Toute date affichée passe par `DateFormatter` (domaine) : en hijri, il calcule le jour avec `UmAlQuraCalendar`, utilise ses propres noms de mois (fr, en, ar) et ajoute l'ère (H, AH, هـ) ; hors des bornes du calendrier (1900-2077), la date s'affiche en grégorien. `DateEcho` rappelle la date hijri sous les champs de date, qui restent grégoriens.

**Analyse (US-018)**
- *Pourquoi en R0 :* les testeurs viennent d'environnements et de cultures différents ; un retour fiable suppose qu'ils comprennent l'appli. Cela remplace la partie « anglais et arabe » de US-073 (R5), qui garde la relecture et les autres langues.
- *Calendrier :* le moteur .NET sait calculer le calendrier Umm al-Qura (`UmAlQuraCalendar`), sans réseau ni bibliothèque. C'est un calendrier calculé : le début d'un mois peut différer d'un jour de l'observation locale de la lune ; l'écran du réglage l'indique. Tout le reste de l'appli (saison de statistiques du 1er juillet au 30 juin, tri, périodes) continue de raisonner en grégorien.
- *Lots :* le lot 1 (langues, droite à gauche) est le plus gros du travail et la majeure partie du risque visuel ; le lot 2 (hijri) est un affichage seul et peut suivre.
- *Traductions :* anglais et arabe sont produits par Claude et doivent être relus par des locuteurs natifs avant de s'appuyer dessus ; le français fait foi (cf. US-073).
- *Hors périmètre :* saisie directe d'une date hijri, correction manuelle de ±1 jour, chiffres arabes-indiens (٠١٢٣, les chiffres latins sont gardés), autres langues, détection de la langue côté serveur.
- *Risques :* mise en page en arabe (largeur des textes, ordre des éléments, texte mêlé latin/arabe) ; date hijri lue sans le savoir (le calendrier est nommé dans l'affichage) ; décalage d'un jour avec l'observation de la lune (indiqué ; correction manuelle possible plus tard).

### US-019 — Cartons, remplacements, buts contre son camp, minutes et chronomètre
En tant qu'organisateur, je veux noter les cartons jaunes et rouges, les remplacements, les buts contre son camp et, si je le souhaite, la minute de chaque événement (y compris des buts et des passes), avec un chronomètre que je lance seulement si je le veux, afin de garder une trace complète du déroulement d'un match.
Priorité : C — Taille : L (à livrer en trois lots : 1. minutes, cartons et buts contre son camp, 2. remplacements et statistiques, 3. chronomètre) — Dépend de : US-012, US-010, US-014, US-015
Critères d'acceptation :
- Sur la saisie du résultat d'un match, je peux ajouter un **carton jaune**, un **carton rouge**, un **remplacement** ou un **but contre son camp** en trois taps au plus : type, joueur (ou joueur sortant puis entrant), minute facultative. Tout reste facultatif, comme les buts et les passes.
- Un **but contre son camp** (CSC) est noté pour le joueur qui l'a marqué, sans passeur. Il compte pour l'**autre équipe** dans la comparaison avec le score (avertissement d'écart, RG-RES-03) et n'est **pas** un but du joueur dans ses statistiques : il a son propre compteur.
- La **minute est facultative** pour tous les événements, buts et passes compris. Elle se **choisit librement** (champ numérique et boutons + et −) ou se laisse vide. C'est un nombre entier de 1 à la durée du match augmentée de 30 minutes (temps additionnel). Un événement sans minute reste valable.
- Un **chronomètre** est proposé, mais **jamais lancé automatiquement** : l'organisateur le démarre (« Lancer le chrono ») s'il le souhaite, puis peut le mettre en pause (mi-temps), le reprendre et l'arrêter. Tant qu'il tourne, la minute courante est **proposée par défaut** pour chaque événement saisi ; elle reste modifiable ou effaçable. Sans chrono lancé, aucune minute n'est proposée.
- Le chrono se calcule à partir de l'heure de démarrage et des pauses enregistrées : il reste juste si l'écran se verrouille, si l'appli passe en arrière-plan ou si elle est fermée puis rouverte, et il fonctionne hors ligne. Il ne change pas le statut du match (RG-RES-05) : le match devient « Terminé » à la validation du résultat, comme avant. La minute N est la N-ième minute de jeu (de 0 min 00 s à 0 min 59 s : minute 1).
- Un remplacement désigne un joueur **sortant** et un joueur **entrant** de la même équipe ; l'entrant doit être un remplaçant de cette équipe (inscrit au match, hors du terrain), le sortant un joueur placé. L'événement ne modifie pas la composition enregistrée.
- Les événements s'affichent sous forme de **liste chronologique** dans le détail du match (par minute, puis ceux sans minute dans l'ordre de saisie), avec le nom du joueur, son équipe et un symbole accompagné d'un texte (jamais la couleur seule). Chaque événement se **modifie et se supprime**.
- Les cartons, les remplacements et les buts contre son camp sont proposés pour le football, le futsal et le handball ; les buts et les passes gardent leurs règles actuelles. Les autres sports n'ont pas ces événements ni de chronomètre.
- Des **avertissements non bloquants** signalent une incohérence : un deuxième carton jaune au même joueur (proposer le carton rouge), un événement d'un joueur après son carton rouge, un joueur déjà remplacé qui revient en jeu, une minute au-delà de la durée prévue. L'organisateur peut les ignorer.
- Les **statistiques** d'un joueur (US-014) affichent ses cartons jaunes et rouges, ses buts contre son camp et ses remplacements (entrées et sorties), sur la même période et avec les mêmes matchs « Terminés » que le reste ; le classement « par buts » ignore les buts contre son camp.
- Les événements et l'état du chronomètre sont inclus dans la **sauvegarde** (US-015) : le format passe à la version 2, et une sauvegarde de version 1 reste importable. Ils suivent leur match à la fusion, comme les buts.
- Tous les textes existent en français, en anglais et en arabe ; l'écran est utilisable sur 320 px, sans défilement horizontal, avec des cibles d'au moins 44 px, et en écriture de droite à gauche.
- Les résultats déjà saisis (buts, passes, sans minute) restent valables et inchangés.

**Analyse (US-019)**
- *Existant :* `MatchEvent` porte déjà une minute facultative (jamais saisie) et seuls deux types : but et passe. Il faut deux types de carton, un type but contre son camp, un type remplacement et, pour celui-ci, un second joueur (l'entrant) ; chaque événement reste désigné par match et joueur, donc il suit le joueur s'il change d'équipe.
- *Buts contre son camp :* le score reste saisi par équipe (boutons + et −) ; le CSC n'ajoute rien tout seul, il entre seulement dans le contrôle d'écart : les buts attribués à une équipe sont ceux de ses joueurs plus les CSC de l'adversaire. Les statistiques de buts et le classement continuent de ne compter que les vrais buts.
- *Chronomètre :* l'état (heure de démarrage, pauses, arrêt) est enregistré avec le match ; la minute est calculée à l'affichage à partir des horodatages, jamais à partir d'un compteur qui tournerait en arrière-plan (les navigateurs suspendent les minuteries d'une page cachée). Un chrono oublié en marche ne change rien aux données : on peut l'arrêter plus tard, ou saisir les minutes à la main. Maintenir l'écran allumé n'est proposé que si le navigateur le permet.
- *Données et migration :* nouveaux types d'événement et champ facultatif pour le second joueur ; aucun changement de schéma IndexedDB nécessaire si le nouveau champ est facultatif, mais le format de sauvegarde augmente (un ancien appareil doit refuser une sauvegarde v2 plutôt que d'ignorer des événements).
- *Pourquoi en R0 :* c'est la suite naturelle de la saisie du résultat, que les testeurs demandent vite ; ils gardent ainsi l'historique complet d'un match.
- *Choix à valider :* effacer le résultat (RG existante) efface aussi les cartons, remplacements et buts contre son camp (le chrono est remis à zéro) ; les remplacements ne changent pas la composition enregistrée ; cartons, remplacements, CSC et chrono ne sont proposés que pour football, futsal et handball ; la minute maximale est la durée du match plus 30 minutes ; le chrono n'est lancé que sur demande.
- *Hors périmètre :* sanctions propres au handball (exclusion de 2 minutes, carton bleu), carton blanc, suspensions entre matchs, classement des joueurs par cartons, temps additionnel affiché à part (« 45+2 »), décompte à rebours, alarmes de fin de période, minuteur d'exclusion.
- *Risques :* l'écran de saisie du résultat devient long sur téléphone (le découper en onglets « Score », « Buteurs », « Cartons et remplacements ») ; un remplacement incohérent avec la composition (avertissement plutôt que blocage, car la saisie se fait après coup) ; un chrono mal remis en marche après la mi-temps (la pause doit rester visible et réversible) ; une sauvegarde v2 ouverte dans une appli qui n'est pas à jour (message clair « version plus récente »).

**Note (US-019, lot 1)** : les buts, passes, buts contre son camp (`OwnGoal`) et cartons (`YellowCard`, `RedCard`) sont des `MatchEvent` avec une minute facultative (1 à durée + 30). L'écran `/matchs/{id}/evenements` les ajoute, les modifie et les supprime ; la liste de la fiche du match suit l'ordre du jeu, puis les événements sans minute dans l'ordre de saisie (`MatchEvents.Chronological`). Les cases + et − de l'écran du résultat continuent de gérer buts et passes sans minute ; l'enregistrement du résultat ne touche ni aux minutes ni aux cartons. Un but contre son camp est noté pour le joueur fautif mais compte pour l'équipe adverse dans l'avertissement d'écart (`GoalsCredited`) ; il n'est pas un but dans les statistiques. Les avertissements (`MatchEvents.Warnings`) ne bloquent jamais. Sauvegarde en format 2 ; le format 1 reste lisible. Restent à faire : remplacements et statistiques (lot 2), chronomètre (lot 3).

**Note (US-019, lot 2)** : le remplacement est un `MatchEvent` de type `Substitution` : `PlayerId` est le sortant et `ReplacementPlayerId` l'entrant. Les deux doivent jouer dans la même équipe ; quand l'équipe a des joueurs placés sur le terrain (US-010), le sortant doit être placé et l'entrant doit être un remplaçant ; sans placement, tous les joueurs de l'équipe sont admis. L'événement ne modifie jamais la composition. Si l'un des deux quitte les équipes, l'événement n'est plus listé. Les statistiques (`Appearance`, `PlayerStats`) comptent cartons jaunes et rouges, buts contre son camp, sorties et entrées ; un but contre son camp n'est toujours pas un but du joueur. Le format de sauvegarde reste en version 2 (un remplacement sans entrant est refusé à l'import). Reste à faire : chronomètre (lot 3).

**Note (US-019, lot 3)** : le chronomètre est enregistré avec le match (`Match.Clock`, un `MatchClock`) sous forme de périodes de marche (heure de démarrage, heure de pause) : aucun compteur ne tourne, le temps écoulé est calculé à l'affichage, donc il reste juste en arrière-plan, écran verrouillé ou appli rouverte, et fonctionne hors ligne. États : jamais lancé (état de départ), en cours, en pause, arrêté ; un chrono arrêté ne se reprend pas, il se remet à zéro. `MatchClockService` porte les commandes ; elles ne changent pas le statut du match. La minute N est la N-ième minute de jeu (0 min 00 s à 0 min 59 s : minute 1) ; tant que le chrono tourne, `MatchEvents.SuggestedMinute` la propose, plafonnée à la dernière minute acceptée, et elle suit le chrono tant qu'on ne l'a pas modifiée (la changer, l'effacer ou utiliser + et − la fixe). « Effacer le résultat » remet le chrono à zéro ; remettre le chrono à zéro ne touche pas aux minutes déjà notées. La sauvegarde (format 2) contient le chrono ; un chrono incohérent est refusé à l'import. Modifier le chrono réécrit le match, donc date sa dernière modification.

### US-033 — Match d'une seule équipe contre un adversaire
En tant qu'organisateur ou entraîneur, je veux créer un match où seule mon équipe est composée, face à un adversaire dont je ne gère pas les joueurs, afin de suivre mes matchs sans équipe B vide.
Priorité : M — Taille : M — Dépend de : US-008, US-012, US-019
Critères d'acceptation :
- À la création d'un match, je choisis entre « Deux équipes » (comme aujourd'hui, par défaut) et « Mon équipe contre un adversaire ». Dans le second cas, je peux nommer et colorer l'adversaire ; sans nom, il s'appelle « Adversaire ».
- En mode « une équipe », seule l'équipe A a des joueurs : l'adversaire n'en a pas et on ne peut pas lui en affecter. Le nombre de joueurs attendus est celui du format (et non son double).
- L'écran des équipes n'affiche que mon équipe (composition, formation, postes, remplaçants de l'US-010) ; la répartition en deux équipes, l'équilibrage automatique (US-009) et le déplacement entre équipes ne sont pas proposés.
- Le score des deux côtés se saisit (US-012). Les buts, passes, buts contre son camp, cartons, remplacements, minutes et le chronomètre (US-019) ne concernent que mes joueurs ; un but contre son camp d'un de mes joueurs compte pour l'adversaire. L'avertissement d'écart entre score et buteurs ne porte que sur mon équipe.
- Le résultat, l'historique, la recherche par joueur (US-013) et les statistiques individuelles (US-014) comptent ces matchs comme les autres : mes joueurs ont joué, gagné ou perdu selon le score.
- Un match peut passer de « Deux équipes » à « Mon équipe contre un adversaire » seulement si l'équipe B n'a aucun joueur ; sinon un message demande de les retirer d'abord. Le passage inverse est toujours possible.
- Dupliquer un match (US-006) garde le mode ; le nom de l'adversaire n'est pas repris.
- Les matchs existants restent des matchs à deux équipes, sans changement. La sauvegarde (US-015) contient le mode ; un fichier sans ce champ s'importe comme un match à deux équipes.
- Tous les textes existent en français, en anglais et en arabe ; l'écran est utilisable sur 320 px, avec des cibles d'au moins 44 px, et en écriture de droite à gauche.
- Dans « À propos », je choisis quels types de match sont proposés à la création : les deux (par défaut), « Deux équipes » seulement, ou « Mon équipe contre un adversaire » seulement. Le réglage est propre à l'appareil et ne change aucun match existant.

**Note (US-033)** : `Match.Mode` (`MatchMode` : `TwoTeams` par défaut, `SingleTeam`) est enregistré en texte ; un match ou un fichier sans ce champ reste à deux équipes, sans migration et sans changer la version de la sauvegarde. L'adversaire est le côté B tel qu'il existe déjà (`MatchSide` : nom et couleur), sans joueur : `LineupService` refuse d'y affecter un joueur, de lui donner une formation ou d'y placer quelqu'un, et `TeamLineup.IsOpponent` le désigne pour l'affichage (« Adversaire » sans nom). `MatchLineup.Teams` ne contient que l'équipe A dans ce mode ; les écrans des équipes, du terrain, des événements, du résultat et du partage s'en servent. Le score des deux côtés se saisit ; les buts contre son camp de mes joueurs comptent déjà pour l'autre côté, et les statistiques, comptant par joueur, n'ont pas changé. `MatchService.UpdateAsync` refuse de passer à une seule équipe tant que le côté B a des joueurs. Le réglage des types proposés (`MatchModeChoice`) est un réglage de l'appareil, comme le thème (`MatchModeSettings`, stockage local du navigateur) ; le mode d'un match existant reste proposé à la modification même s'il n'est plus autorisé. La carte de partage de la composition ne montre que mon équipe ; le nom de l'adversaire dans le titre de la carte reste à faire (US-039).

### US-034 — Créer et gérer mon équipe
En tant qu'entraîneur ou président d'équipe, je veux créer mon équipe et son effectif afin de retrouver le même groupe d'un match à l'autre.
Priorité : M — Taille : M — Dépend de : US-005, US-006, US-033
Critères d'acceptation :
- Je crée une équipe avec un nom (obligatoire), un sport (celui des paramètres par défaut), une couleur et un format habituel (joueurs par équipe). Un nom déjà pris par une équipe active déclenche un avertissement, sans blocage.
- Son effectif est choisi dans mon répertoire (cases à cocher, recherche) ; je peux ajouter un nouveau joueur à la volée, qui rejoint aussi le répertoire. Un joueur peut être dans plusieurs équipes.
- La fiche de l'équipe liste l'effectif avec le poste préféré de chacun, et donne accès à ses matchs et à ses statistiques (US-037).
- Retirer un joueur de l'effectif ne le supprime ni du répertoire ni des matchs passés.
- Je peux modifier, archiver et restaurer une équipe. Une équipe archivée n'est plus proposée à la création d'un match mais reste dans l'historique. La suppression logique n'est possible que sans match associé.
- Je peux désigner une équipe principale, présélectionnée à la création d'un match.
- À la création d'un match, je peux choisir une de mes équipes : le côté A reprend son nom, sa couleur et son format. Le mode « Mon équipe contre un adversaire » (US-033) est alors proposé d'office, sans l'imposer.
- Un match garde le nom et la couleur de l'équipe tels qu'ils étaient au moment du match si l'équipe est renommée ensuite.
- Les équipes font partie de la sauvegarde (US-015) : le format passe à la version 3, les versions 1 et 2 restent importables, et la fusion se fait par identifiant, la modification la plus récente l'emportant.
- Tous les textes existent en trois langues ; l'écran est utilisable sur 320 px, avec des cibles d'au moins 44 px, et en écriture de droite à gauche.

**Note (US-034)** : `Team` (nom, sport, couleur, format, archivée, principale) et `TeamMember` (équipe, joueur du répertoire) sont de nouvelles entités avec les champs communs ; l'effectif est une entité séparée, comme les inscriptions aux matchs, pour limiter les conflits de synchronisation. `Match.TeamId` rattache un match à une équipe ; le côté A reprend alors le nom et la couleur de l'équipe dans son `MatchSide` à la création (`TeamService.ApplyToMatchAsync`), donc une équipe renommée ensuite ne change pas ses matchs passés. À la création, la liste « Mon équipe » propose les équipes non archivées, la principale est présélectionnée (sauf à la duplication), et le mode « Mon équipe contre un adversaire » est choisi d'office quand le réglage de l'appareil le permet. Une seule équipe active est principale ; archiver une équipe lui retire ce rang. Supprimer est refusé tant qu'un match lui est associé (le message propose d'archiver). La sauvegarde passe à la version 3 (`teams` et `members`) ; les versions 1 et 2 s'importent sans équipes. La fusion à l'import garde la dernière modification de chaque équipe et de chaque ligne d'effectif, sans rapport de conflit. Deux nouveaux magasins locaux (migration 6) sont synchronisés comme les autres (`SyncStores`). La fusion des profils de l'US-024 reporte les lignes d'effectif du joueur « moi » en double. Écrans : `equipes` (liste), `equipes/nouvelle`, `equipes/{id}` (fiche : effectif, matchs) et `equipes/{id}/modifier`, depuis « Plus ». Restent à faire : le lien vers les statistiques de l'équipe (US-037) et la modification de l'équipe d'un match existant.

### US-035 — Convoquer les joueurs d'un match et reprendre la convocation
En tant qu'entraîneur, je veux convoquer des joueurs de mon équipe pour un match, garder l'historique de mes convocations et reprendre au besoin la même convocation et la même composition pour le match suivant afin de gagner du temps.
Priorité : M — Taille : M — Dépend de : US-034, US-033
Critères d'acceptation :
- Sur un match lié à mon équipe, « Convoquer » liste l'effectif avec des cases à cocher et un bouton « Tout l'effectif ». Un joueur hors effectif peut être ajouté (il rejoint alors l'effectif si je le souhaite).
- Un compteur indique « X convoqués pour Y joueurs du format » ; un avertissement apparaît s'il y en a moins que le format, sans bloquer.
- Les convoqués sont les joueurs inscrits au match du côté de mon équipe : la convocation se retrouve dans l'écran des joueurs (US-007) et dans la composition.
- Après le match, je peux marquer chaque convoqué « Présent » ou « Absent » ; sans marque, il reste « Convoqué ». Les réponses des joueurs eux-mêmes viendront avec les invitations (US-027).
- L'historique est conservé : la fiche d'un joueur et celle de l'équipe indiquent combien de fois il a été convoqué, présent, absent, titulaire, remplaçant ou non utilisé.
- « Reprendre depuis un match précédent » (le dernier par défaut, ou un match choisi) est proposé à la création et à la duplication d'un match, et depuis un match sans convocation. Je coche ce que je reprends : la convocation, la formation et les postes, les remplaçants. Rien n'est repris sans que je l'aie coché.
- Les joueurs archivés, retirés de l'effectif ou marqués « Absent » au match source ne sont pas repris ; la liste de ceux qui sont écartés est affichée.
- Reprendre ne modifie jamais le match source, et le résultat reste modifiable ensuite.
- Retirer un convoqué qui a des événements (US-019) demande une confirmation : ses événements ne sont plus comptés tant qu'il n'est pas reconvoqué, et ils reviennent avec lui.
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

### US-036 — Générer et gérer la composition de mon équipe
En tant qu'entraîneur, je veux qu'on me propose une composition pour mon équipe puis l'ajuster à ma guise afin de préparer un match sans équipe B.
Priorité : S — Taille : M — Dépend de : US-010, US-033, US-035
Critères d'acceptation :
- « Proposer une composition » répartit les convoqués entre titulaires, placés sur la formation choisie, et remplaçants, dans le sens de l'US-010. Elle tient compte du poste préféré de chacun, avec un gardien au poste de gardien quand il y en a un, puis du niveau perçu.
- Un réglage facultatif « Faire tourner » favorise comme titulaires les joueurs qui ont été le moins titulaires sur les derniers matchs de l'équipe.
- Je peux verrouiller des joueurs à leur place avant de relancer la proposition, et demander « Une autre proposition ».
- Une proposition ne remplace jamais une composition existante sans confirmation, et la dernière action s'annule (RG-COM-06).
- J'ajuste ensuite à la main : déplacer un joueur d'un emplacement à l'autre, le passer remplaçant, ordonner les remplaçants, changer la formation, attribuer un poste.
- Les avertissements non bloquants signalent un poste de gardien vide, un effectif convoqué inférieur au nombre d'emplacements, ou un joueur placé deux fois.
- Les remplaçants de la composition sont les joueurs proposés pour les remplacements de l'US-019.
- La composition est enregistrée au fur et à mesure et reste modifiable après le début du match (RG-COM-07).
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

### US-037 — Suivre les statistiques de mon équipe
En tant qu'entraîneur, je veux suivre les résultats de mon équipe et les chiffres de ses joueurs afin de comprendre sa progression.
Priorité : S — Taille : M — Dépend de : US-014, US-019, US-033, US-034
Critères d'acceptation :
- La fiche de l'équipe affiche, pour une période au choix (mois, saison, depuis le début, dates, ou une saison de l'US-038) : matchs joués, victoires, nuls, défaites, buts pour et contre, différence de buts, et la forme récente (les cinq derniers résultats, en lettres et en texte, jamais en couleur seule).
- Un classement des buteurs et des passeurs de l'équipe, avec les buts contre son camp à part (ils ne sont pas des buts du joueur).
- Les cartons jaunes et rouges, les remplacements (entrées et sorties) et les buts contre son camp sont comptés par joueur et pour l'équipe.
- La présence est donnée par joueur : convoqué, présent, absent, joué, d'après l'US-035.
- Seuls les matchs « Terminés » comptent ; ceux d'une équipe sans joueur convoqué comptent pour le bilan, mais pas pour les chiffres individuels.
- Tout est calculé à partir des matchs, jamais saisi à la main (RG-STA-01) ; un chiffre à zéro s'affiche à zéro.
- Les statistiques individuelles de l'US-014 restent disponibles et incluent ces matchs.
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

### US-038 — Créer une saison ou une compétition pour mon équipe
En tant qu'entraîneur, je veux créer une saison ou une compétition pour mon équipe, planifier son calendrier et suivre ses résultats afin de garder la trace d'un championnat, d'une coupe ou d'une année.
Priorité : S — Taille : L (à livrer en deux lots : 1. saison et bilan, 2. calendrier) — Dépend de : US-033, US-034
Critères d'acceptation :
- Je crée une saison ou une compétition avec un nom, un type (saison, championnat, coupe, tournoi ou amical), une équipe, des dates de début et de fin facultatives et une règle de points (victoire 3, nul 1, défaite 0 par défaut, réglable).
- Un match d'une équipe peut être rattaché à une saison : à sa création, ou après coup depuis sa fiche. Un match appartient à une saison au plus.
- La fiche de la saison donne son bilan : points, matchs joués, victoires, nuls, défaites, buts pour et contre, différence de buts, et la liste de ses rencontres avec leur résultat.
- Le calendrier est la liste des rencontres, passées et à venir. J'ajoute une rencontre avec une date, une heure, l'adversaire, domicile, extérieur ou terrain neutre, un lieu, et un libellé facultatif (journée 5, quart de finale). Elle crée un match « Planifié » en mode « Mon équipe contre un adversaire ».
- Je peux ajouter plusieurs rencontres à la suite, déplacer ou annuler une rencontre, et la retrouver dans la liste des matchs (US-013).
- L'adversaire se choisit parmi ceux déjà saisis ou se tape librement.
- Une saison est « En cours » ou « Terminée » ; terminée, elle est affichée en lecture et ses matchs restent modifiables avec un avertissement.
- La prochaine rencontre d'une saison en cours apparaît sur l'accueil, comme tout match à venir.
- Un match ou une saison supprimés n'enlèvent rien à l'autre : supprimer une saison détache ses matchs sans les supprimer.
- Les saisons font partie de la sauvegarde (US-015), dans le même format que les équipes (version 3) ; la fusion se fait par identifiant.
- Le classement de plusieurs équipes, la génération automatique d'un calendrier et les prolongations ou tirs au but restent dans R4 (US-061 à US-063), qui reprennent cette saison.
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

### US-039 — Partager la composition de mon équipe, la saison et le calendrier
En tant qu'entraîneur, je veux partager la composition de mon équipe, ainsi que le calendrier et les résultats d'une saison, vers WhatsApp ou une autre application afin de tenir mon groupe informé.
Priorité : S — Taille : M — Dépend de : US-011, US-036, US-038
Critères d'acceptation :
- Pour un match d'une seule équipe, la carte de partage (US-011) montre mon équipe seule, avec le nom de l'adversaire, la date, l'heure, le lieu, la formation, les titulaires et les remplaçants. Aucune équipe B vide n'est affichée.
- Le partage de la composition est de nouveau proposé pour ces matchs (voir US-033) ; il ne contient ni les niveaux perçus (RG-JOU-06) ni les notes.
- Depuis une saison, je partage son calendrier : les prochaines rencontres (date, adversaire, domicile ou extérieur, lieu), ses derniers résultats, ou les deux, au choix.
- Chaque partage existe en texte (message prêt pour WhatsApp) et en image, avec aperçu avant envoi, comme à l'US-011 ; à défaut de partage natif, la copie dans le presse-papiers est proposée.
- Le texte et l'image sont dans la langue de l'appli et respectent le sens de lecture de l'arabe ; les dates suivent le calendrier choisi (grégorien ou hijri).
- Le partage fonctionne hors ligne ; il ne crée aucun lien public (les liens partageables sont l'objet de l'US-030).
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

**Analyse (US-033 à US-039)**
- *Existant :* un match a toujours deux côtés, mais le modèle les sépare déjà (`MatchSide`, participants rattachés à un côté ou « non assignés ») et tout ce qui compte les joueurs, y compris les événements, les remplacements et les statistiques, est par joueur. Un match d'une seule équipe est donc surtout une question de mode et d'écrans : la composition et les statistiques existent. Les équipes durables de l'US-025 (R1) n'existent pas encore.
- *Numérotation :* les numéros 020 à 032 sont pris par R1, donc ces sept US reçoivent les premiers numéros libres (033 à 039) bien qu'elles se développent en R0, avant R1. Elles ne dépendent que d'US de numéro inférieur ; l'US-025 reprend l'équipe de l'US-034 et la mentionne (§ 1.1).
- *Ordre :* 033 d'abord (le mode), puis 034 (l'équipe), 035 (convocation), 036 (composition), 037 (statistiques), 038 (saison) et 039 (partage). Chacune apporte de la valeur seule : après 033, le contournement « équipe B vide » disparaît ; après 034, l'équipe se retrouve d'un match à l'autre.
- *Modèle :* le mode du match, l'équipe et la saison rattachée sont des champs facultatifs ; l'équipe et la saison sont de nouvelles entités avec les mêmes champs communs (identifiant local conservé à la migration, date de modification, suppression logique). La convocation réutilise les inscriptions au match. Le format de sauvegarde passe à la version 3 ; les versions 1 et 2 restent importables.
- *Migration R1 :* l'équipe de l'US-034 devient l'équipe du compte à la migration (US-023) ; les rôles, les membres avec compte et les invitations s'y ajoutent (US-025 à US-028). La saison de l'US-038 devient une compétition à plusieurs équipes en R4.
- *Choix à valider :* (1) plusieurs équipes sur un même appareil sont permises dès R0 (réponse partielle à la question 6 des spécifications sur le mode « club ») ; (2) la présence se note à la main (présent, absent) en attendant les réponses des joueurs de R1 ; (3) un match garde le nom et la couleur de l'équipe tels qu'ils étaient ; (4) la saison de R0 n'a qu'une équipe suivie et ne calcule pas de classement des autres équipes.
- *Hors périmètre :* joueurs de l'adversaire et leurs statistiques, classement de plusieurs équipes, prolongations et tirs au but, temps de jeu en minutes, numéro de maillot, liens publics partageables, rôles et droits (R1).
- *Risques :* l'écran de composition d'une équipe seule doit rester lisible sur 320 px ; la proposition de composition ne doit pas donner l'impression d'une vérité (le niveau est perçu, pas mesuré) ; le nombre d'écrans nouveaux est important, d'où le découpage en sept US et en deux lots pour l'US-038.

### US-048 — Plusieurs postes favoris avec une note par poste
En tant qu'organisateur, je veux indiquer plusieurs postes favoris pour un joueur, avec une note pour chacun, afin de savoir où il est le meilleur.
Priorité : M — Taille : M — Dépend de : US-005, US-010
Critères d'acceptation :
- Sur la fiche d'un joueur, j'ajoute jusqu'à cinq postes favoris, chacun avec une note de 1 à 5 (3 par défaut). Un même poste ne peut figurer qu'une fois.
- L'un des postes est le **poste principal** : c'est celui que montrent les listes et les sélections. Le premier poste ajouté l'est d'office ; je peux en désigner un autre, et supprimer un poste.
- Les postes proposés sont ceux des sports du catalogue (US-010) ; les variantes (arrière gauche, milieu offensif...) ont leur propre note.
- La note d'un poste est la mienne, privée comme le niveau perçu (RG-JOU-06) : elle n'est jamais partagée ni affichée sur une carte de composition (US-011).
- Les joueurs enregistrés avec un seul poste préféré (avant cette US) gardent ce poste, noté 3, comme poste principal ; rien n'est à ressaisir.
- La liste des joueurs et la fiche d'un joueur affichent le poste principal avec sa note, et les autres postes ; chaque poste est dit en toutes lettres, avec sa note en chiffres (jamais la couleur seule).
- Le profil (US-004) garde un seul poste préféré : modifié, il devient le poste principal de ma fiche de joueur, et ses autres postes sont conservés.
- Les postes et leurs notes font partie de la sauvegarde (US-015), sans changer sa version : un fichier plus ancien s'importe avec ses postes uniques. La fusion se fait par joueur, la modification la plus récente l'emportant.
- L'équilibrage des équipes (US-009) continue de se fonder sur le poste principal et le niveau perçu.
- Tous les textes existent en français, en anglais et en arabe ; l'écran est utilisable sur 320 px, avec des cibles d'au moins 44 px, et en écriture de droite à gauche.

**Note (US-048)** : `Player.Positions` est une liste ordonnée de `PlayerPosition` (code, note 1 à 5, 3 par défaut), au plus 5, sans doublon ; le premier est le poste principal et `Player.PreferredPositionCode` en est toujours le reflet, ce qui laisse intacts l'équilibrage, les listes et les sauvegardes. Un joueur enregistré avant cette US n'a pas de liste : `GetRatedPositions()` renvoie son poste unique noté 3, sans migration. `PlayerInput.Positions` porte la saisie (sans elle, l'ancien poste unique garde la note actuelle s'il ne change pas). Pour « moi », le poste principal vient du profil (`Player.MakeMainPosition`, qui garde la liste saisie) ; l'écran de la fiche verrouille cette ligne et permet d'ajouter d'autres postes. Les tests nouveaux suivent le plan Arrange / Act / Assert, avec AutoFixture et AwesomeAssertions. Reste à faire : attribution automatique (US-049) et formations recommandées (US-066).

### US-049 — Attribution automatique des postes selon les notes
En tant qu'organisateur, je veux que l'attribution automatique des postes tienne compte de la note de chaque joueur pour chaque poste afin de placer chacun là où il est le meilleur.
Priorité : M — Taille : M — Dépend de : US-010, US-048
Critères d'acceptation :
- Quand je choisis une formation pour une équipe, les joueurs sont placés de façon à obtenir la **plus grande somme de notes** sur l'ensemble des emplacements, et non joueur après joueur.
- Un joueur convient à un emplacement par sa note pour le poste exact, ou, à défaut, par sa note pour le même poste général diminuée d'un point (un défenseur noté 5 vaut 4 comme arrière gauche), sans descendre sous 1. Un poste sans rapport n'apporte rien.
- Personne n'est placé gardien sans avoir le poste de gardien parmi ses postes favoris. Un emplacement qui ne convient à personne reste libre.
- À somme de notes égale, les joueurs déjà sur le terrain gardent leur place, puis l'ordre de la liste départage ; le résultat est le même à chaque fois pour les mêmes données.
- Un joueur sans poste favori n'est pas placé, sauf s'il était déjà sur le terrain : il garde alors une place libre qui n'est pas celle du gardien, comme avant.
- Les postes sont pris dans les sports du match : un poste d'un autre sport est ignoré.
- La composition obtenue reste une proposition : on la modifie comme à l'US-010, et le choix d'une formation ne s'applique qu'à l'équipe concernée.
- Aucune note n'est modifiée par l'attribution ; le poste de chaque joueur placé devient celui de son emplacement, comme aujourd'hui.
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

**Note (US-049)** : `Formation.Distribute` garde l'ancien comportement quand aucun candidat ne porte de notes. Dès qu'un `SlotCandidate` porte `Ratings` (ce que fait `LineupService.SetFormationAsync`, avec les postes du sport du match), le placement maximise la somme des notes par programmation dynamique sur les emplacements (11 au plus) : `FormationSlot.RatingFor` vaut la note du poste exact, sinon celle du même poste général moins 1 (au minimum 1), sinon 0, et seul un emplacement noté plus de 0 peut être occupé. Départage : joueurs déjà sur le terrain, puis ordre de la liste. Un joueur déjà placé que rien ne convient prend ensuite une place libre hors du but. Un joueur sans poste favori garde, comme avant, son poste du match noté 3. Aucune note n'est modifiée. Reste à faire : classement des formations (US-066).

### US-066 — Formations recommandées selon les notes
En tant qu'organisateur ou entraîneur, je veux que les formations proposées (4-4-2, 4-3-3...) soient classées selon les meilleures notes qu'elles permettent d'obtenir afin de choisir celle qui met mon équipe en valeur.
Priorité : S — Taille : M — Dépend de : US-049
Critères d'acceptation :
- Pour une équipe, chaque formation du format est évaluée avec l'attribution de l'US-049 : le total des notes obtenues, comparé au total que donnerait un joueur parfaitement noté à chaque emplacement.
- Les formations sont présentées dans l'ordre de ce total, avec leur adéquation en toutes lettres (par exemple « 38 sur 55 ») ; la meilleure porte la mention « Recommandée ». À total égal, elles gardent l'ordre du catalogue.
- Un bouton « Choisir la meilleure » applique la formation recommandée et place les joueurs. Rien n'est appliqué sans geste de l'organisateur.
- Les emplacements que l'équipe ne peut pas remplir comptent pour zéro : une formation qui demande plus de défenseurs que l'équipe n'en a est donc moins bien classée.
- Avec deux équipes, chaque équipe a son propre classement, calculé sur ses joueurs ; avec une seule équipe (US-033), le classement n'existe que pour elle. Choisir ou changer la formation d'une équipe ne modifie jamais l'autre.
- Le classement se met à jour quand la composition de l'équipe ou les notes changent.
- Sans aucun poste noté dans l'équipe, aucune formation n'est recommandée ; les formations s'affichent dans l'ordre du catalogue, comme avant.
- Le classement n'est qu'un conseil : le niveau perçu, qui sert à équilibrer les équipes (US-009), n'y entre pas.
- Tous les textes existent en trois langues ; écran utilisable sur 320 px, cibles d'au moins 44 px, écriture de droite à gauche.

**Note (US-066)** : `FormationAdvisor.Rank` évalue chaque formation du format avec `Formation.RatingTotal` (la somme des notes du placement de l'US-049, joueurs hors du terrain compris) et les classe par total décroissant, à égalité dans l'ordre du catalogue ; le maximum est le nombre d'emplacements fois 5. `Recommended` est la première, ou `null` si personne n'a de poste noté (alors l'écran n'affiche aucune adéquation). `FormationRanker.Rank(lineup, side)` (Application) fournit les joueurs d'une équipe, donc un classement par équipe, y compris pour un match d'une seule équipe. L'écran du terrain le calcule à chaque relecture de la composition ; « Choisir la meilleure » appelle `SetFormationAsync` et n'apparaît que si la formation recommandée n'est pas déjà choisie. Le niveau perçu n'entre pas dans le calcul. Dans la liste des joueurs à placer, les mieux notés pour l'emplacement passent en premier.

**Analyse (US-048, US-049 et US-066)**
- *Existant :* un joueur n'a qu'un `PreferredPositionCode`. Le choix d'une formation (`Formation.Distribute`) place d'abord les joueurs sur le poste qu'ils occupent déjà dans le match, pas sur leur poste favori : un joueur jamais placé n'est donc jamais proposé. Les formations sont ordonnées par le catalogue, sans critère de qualité.
- *Numérotation :* 048 et 049 sont les premiers numéros libres, puis 066 (les numéros 050 à 065 sont pris par R3 et R4). Ces US se développent en R0, dans l'ordre 048, 049, 066, avant R1 (§ 1.1).
- *Rapport avec R3 :* l'US-048 apporte en R0 les postes multiples d'un joueur, avec la note qu'**il leur donne lui-même, l'organisateur** (privée, locale). L'US-050 ne garde que le catalogue personnalisable par équipe ; l'US-051 (évaluations avec auteur et commentaire) et l'US-059 (équilibrage par les évaluations reçues) pourront alimenter ou remplacer ces notes plus tard.
- *Modèle :* une liste ordonnée de postes notés sur le joueur ; le poste principal est le premier, et reste copié dans `PreferredPositionCode`, que le reste du code et les anciennes sauvegardes continuent de lire. Pas de migration : un joueur sans liste reprend son poste unique avec la note 3.
- *Algorithme :* l'attribution est un problème d'affectation (maximiser la somme des notes) de petite taille : au plus 11 emplacements, résolu exactement par programmation dynamique, sans réseau et en quelques millisecondes pour 30 joueurs.
- *Choix à valider :* (1) cinq postes au plus par joueur ; (2) la note d'un poste voisin (même poste général) est réduite d'un point ; (3) un emplacement qui ne convient à personne reste libre plutôt que d'être rempli au hasard ; (4) le profil garde un poste unique ; (5) le niveau perçu n'entre pas dans le classement des formations.
- *Hors périmètre :* le choix automatique des titulaires parmi les convoqués (US-036), les notes avec commentaires et auteur (R3), et la prise en compte des notes dans l'équilibrage des équipes (US-059).
- *Risques :* une note de poste est subjective et peut sembler une vérité : elle n'est jamais partagée ; le nombre de formations est faible (3 à 4 par format), donc le classement peut hésiter entre des totaux proches, d'où le bouton « Choisir la meilleure » facultatif.

**Fin de R0 — point de décision :** avant de lancer R1, analyser l'usage réel (matchs créés, retours des testeurs). Les US de R1 peuvent être réordonnées.

---

## 4. Release R1 — Comptes, synchronisation et invitations

**Objectif :** un utilisateur crée un compte, retrouve ses données sur plusieurs appareils, invite de vrais joueurs qui répondent depuis leur téléphone. L'appli continue de fonctionner hors ligne.

### US-020 — [Enabler] Backend, base et déploiement
En tant que développeur, je veux une API .NET connectée à Supabase et déployée automatiquement afin de disposer d'un environnement de test et de production.
Priorité : M — Taille : L
Critères d'acceptation :
- L'API répond sur un point de santé (`/health`) en environnement de test.
- La base est créée par migrations versionnées.
- Le déploiement est déclenché par la CI à chaque fusion sur la branche principale.
- Les secrets ne sont jamais dans le dépôt.
- Les journaux et les erreurs sont consultables.

**Note (US-020)** : même dépôt (monorepo), projets `AlFariq.Infrastructure` et `AlFariq.Api` ; le client PWA ne change pas et reste hors ligne d'abord (IndexedDB), le serveur n'étant qu'un point de synchronisation facultatif (US-021/022). `/health` répond sans toucher la base (version, environnement, commit) ; `/health/ready` vérifie la base et les migrations. Migrations EF Core dans le schéma `alfariq`, appliquées par la CI (`--migrate`, compte distinct de celui de l'API), jamais au démarrage. Déploiement Render déclenché par `.github/workflows/api.yml` : test à chaque fusion sur `master`, production à la main. Secrets : variables Render et secrets des environnements GitHub, détection par gitleaks. Journaux JSON sur la sortie standard (Render), erreurs en « problem details » avec identifiant de requête. Mise en place manuelle : `docs/backend.md` ; décisions : `docs/adr/0004-api-base-et-deploiement.md`. Dépendances indirectes d'EF Core Design (`System.Security.Cryptography.Pkcs` et `.Xml`) épinglées en 10.0.13 (v0.26.1) pour les CVE-2026-84008, 70162 et 96958.

### US-021 — Créer un compte et se connecter
En tant qu'utilisateur, je veux créer un compte et me connecter (e-mail avec lien magique ou mot de passe) afin de retrouver mes données ailleurs.
Priorité : M — Taille : M — Dépend de : US-020
Critères d'acceptation :
- L'inscription et la connexion fonctionnent depuis le téléphone en moins d'une minute.
- La session persiste et se renouvelle sans action de l'utilisateur.
- Le mot de passe oublié est géré.
- L'appli reste utilisable hors ligne pour un utilisateur déjà connecté.
- Un utilisateur non connecté continue d'utiliser R0 sans restriction.

**Note (US-021)** : la PWA appelle Supabase Auth directement (REST, clé publique) ; l'API validera le jeton à partir de l'US-022. Connexion par mot de passe. Les e-mails de confirmation et de mot de passe oublié sont envoyés par Supabase et contiennent un lien vers la page `compte/lien` (la PWA installée ne peut pas être ouverte à coup sûr par un lien : la page confirme, puis on se connecte dans l'appli) ; un code à saisir (6 à 10 chiffres) est possible en plus si les gabarits Supabase le contiennent. Session (jetons et identité) dans le stockage local, renouvelée 5 minutes avant son expiration et au retour du réseau ; hors ligne, on reste connecté, et seul un jeton de renouvellement refusé déconnecte. Se déconnecter marche sans réseau et ne touche pas aux données locales. Le compte est facultatif et masqué tant que `Supabase:Url` et `Supabase:PublishableKey` ne sont pas renseignés (variables `SUPABASE_URL` et `SUPABASE_PUBLISHABLE_KEY` du dépôt). Mise en place : `docs/auth.md` ; décisions : `docs/adr/0005-comptes-supabase-auth-depuis-la-pwa.md`. Google et la migration des données locales vers le compte restent à faire (US-023).

### US-022 — Synchronisation hors ligne / en ligne
En tant qu'utilisateur connecté, je veux que mes modifications faites hors ligne soient envoyées au retour du réseau et que les changements d'autres appareils m'arrivent afin de travailler sans me soucier de la connexion.
Priorité : M — Taille : L — Dépend de : US-020, US-021, US-002
Critères d'acceptation :
- Les modifications hors ligne sont mises en file d'attente puis envoyées dans l'ordre.
- La synchronisation est idempotente : rejouer une requête ne crée pas de doublon.
- Les conflits sont résolus par « dernière modification gagnante » avec journalisation.
- Un indicateur montre l'état (synchronisé, en attente, erreur) et permet de relancer.
- Les suppressions logiques se propagent.

**Note (US-022)** : `POST /sync` de l'API (jeton Supabase validé par l'API) envoie les modifications de l'appareil et rend celles des autres, en un seul appel. Pas de file à part : une entité est « à envoyer » quand sa date diffère de celle que le serveur a confirmée ; les envois partent de la plus ancienne modification à la plus récente, par lots de 100, au démarrage, à la connexion, au retour du réseau, 3 secondes après une modification, toutes les 3 minutes et sur « Relancer ». Rejouer un envoi ne crée aucun doublon (identifiant créé par l'appareil, version déjà connue reconnue). Conflits : dernière modification gagnante (microseconde ; à égalité, le serveur), constatés quand l'appareil ignorait la version du serveur, journalisés avec le contenu écarté (table `sync_conflicts`, journaux, et journal local de l'appareil). Une date trop en avance sur le serveur est ramenée à son heure. Les suppressions logiques se propagent comme n'importe quelle modification. Indicateur : barre « synchronisé / en attente / synchronisation / hors ligne / erreur » avec « Relancer » et « Actualiser », carte détaillée dans la page Compte. Un appareil lié à un compte refuse de se synchroniser avec un autre. Mise en place : `docs/sync.md` (`Supabase__Url` sur Render, `PUBLIC_API_URL` sur GitHub) ; décisions : `docs/adr/0006-synchronisation-par-documents-et-derniere-modification.md`. Le rattachement des données locales au premier compte se fait sans question jusqu'à l'US-023.

### US-023 — Migrer mes données locales vers mon compte
En tant qu'utilisateur, je veux que mes joueurs et mes matchs créés avant l'inscription soient rattachés à mon compte afin de ne rien perdre.
Priorité : M — Taille : M — Dépend de : US-021, US-022
Critères d'acceptation :
- Au premier login, l'appli propose de rattacher les données locales au compte.
- Aucun doublon n'est créé si l'opération est relancée.
- Les identifiants GUID existants sont conservés, ceux des équipes (US-034) et des saisons (US-038) comme les autres.
- En cas d'échec partiel, les données locales restent intactes.

**Note (US-023)** : la migration est la synchronisation de l'US-022, précédée d'un accord. Un appareil avec des données et sans compte rattaché passe à l'état « non rattaché » : rien n'est envoyé ni reçu. « Rattacher » enregistre le compte puis synchronise ; « Plus tard » est retenu pour ce compte et la proposition reste dans la page Compte. Un appareil vide est rattaché d'office. Les appareils déjà synchronisés avec la v0.28.0 ne sont pas interrogés. Les profils créés séparément sur deux appareils ne sont pas fusionnés (US-024). La connexion Google n'en fait pas partie.

### US-024 — Profil complet et rôles contextuels
En tant qu'utilisateur, je veux compléter mon profil (photo plus tard, bio, sports, poste préféré, visibilité) afin de me présenter aux autres joueurs.
Priorité : S — Taille : M — Dépend de : US-021
Critères d'acceptation :
- Les rôles (joueur, organisateur, entraîneur, président) dépendent du contexte (équipe, match) et non du compte.
- La visibilité du profil est réglable : privé, visible par mes équipes, public.
- Mon profil local de R0 est fusionné avec mon profil de compte.

**Note (US-024)** : le profil gagne une présentation (280 caractères), d'autres sports et une visibilité (privé par défaut). La visibilité est enregistrée mais n'a pas encore d'effet : aucun profil n'est visible par quelqu'un d'autre avant le partage (US-025 et suivantes), qui devra l'appliquer côté serveur. Le profil ne porte aucun rôle : les rôles seront rattachés à l'appartenance à une équipe (US-025) ou à un match. La fusion (`ProfileMerger`) suit une synchronisation complète. La photo reste à faire.

### US-025 — Créer et gérer une équipe
En tant que président d'équipe, je veux créer une équipe, définir ses membres et leurs rôles afin d'organiser plusieurs matchs avec le même groupe.
Priorité : M — Taille : M — Dépend de : US-021, US-034 (voir § 1.1 pour la numérotation)
Critères d'acceptation :
- L'équipe locale créée en R0 (US-034) devient l'équipe du compte à la migration (US-023), avec ses joueurs, ses convocations et ses saisons.
- Une équipe a un nom, un sport, une couleur et un créateur qui en est président.
- Les rôles possibles sont président, entraîneur, organisateur, joueur.
- Un membre peut être un joueur invité (sans compte) ou un utilisateur réel.
- Seuls le président et l'entraîneur modifient la composition de l'équipe.
- Un président ne peut pas quitter l'équipe sans transmettre ce rôle.

**Note (US-025)** : le rôle est porté par `TeamMember.Role` (`TeamRole` : joueur, organisateur, entraîneur, président ; pas de nouvelle entité ni de migration, une ligne sans rôle se lit « joueur »). Celui qui crée l'équipe, c'est-à-dire la fiche « moi » du profil de l'appareil, en est le président et en fait partie. Les droits (`TeamAccess`) : le président et l'entraîneur modifient la composition (effectif, ajout d'un joueur) ; le président seul modifie l'équipe, change les rôles, l'archive et la supprime ; l'équipe principale reste un réglage de l'appareil. Une équipe sans président (créée avant cette US, ou sans profil) reste ouverte : l'appareil n'a qu'un utilisateur. Le rôle de président ne s'attribue pas, il se transmet (`TransferPresidencyAsync`) : l'ancien président devient simple joueur et perd la gestion ; tant qu'il est président, il ne peut ni sortir de l'effectif ni changer de rôle. Un joueur sans compte est un membre invité ; l'utilisateur réel apparaîtra avec les invitations (US-026), et seule la fiche « moi » agit pour l'instant. À la migration (US-023) l'équipe, son effectif et les rôles partent avec la synchronisation, les identifiants étant conservés. La sauvegarde garde la version 3 (le rôle est facultatif à la lecture) ; la fusion des profils (US-024) garde le rôle le plus élevé. **Attention** : tant que les invitations n'existent pas, transmettre la présidence à un joueur sans compte retire la gestion à l'appareil ; l'écran le dit avant de confirmer. Les droits sont appliqués par le client ; le serveur devra les refaire à la synchronisation partagée (US-026 et suivantes). Reste à faire : lien d'invitation (US-026), droits sur les matchs de l'équipe (US-035, US-036).

### US-026 — Inviter des joueurs réels
En tant qu'organisateur, je veux inviter des personnes à une équipe ou à un match par lien partageable afin qu'elles rejoignent sans friction.
Priorité : M — Taille : L — Dépend de : US-025
Critères d'acceptation :
- Un lien d'invitation est généré et partageable par WhatsApp, SMS ou e-mail.
- Le lien expire (durée réglable) et peut être révoqué.
- Une personne sans compte voit une page d'accueil claire et peut répondre après une inscription courte.
- Le lien affiche un aperçu lisible dans les messageries (titre, date, lieu).
- Une invitation ne peut pas être utilisée au-delà du nombre de places.

**Note (US-026)** : premier lot, **lien et adhésion sans partage de données** (choix validé) ; l'équipe ou le match invités sont les deux cibles. Le serveur n'a pas de notion d'équipe ni de match (leurs données restent privées dans la synchronisation de chaque compte) : l'organisateur envoie le titre, la date et le lieu de l'aperçu, et le serveur compte les places et note qui est entré. Tables `invitations` et `invitation_members` (migration `Invitations`, RLS sans politique) ; le jeton (256 bits aléatoires) n'est jamais gardé, seulement son empreinte SHA-256, et n'est montré qu'à la création (pour repartager, on crée un autre lien). Points d'entrée de l'API : `POST /invitations` (créer), `GET /invitations?target=&targetId=` (liens et personnes entrées), `DELETE /invitations/{id}` (révoquer), `POST /invitations/accept` (rejoindre), `GET /invitations/joined` (mes adhésions), `POST /invitations/preview` (aperçu sans compte) et `GET /i/{jeton}` (page d'aperçu avec balises Open Graph, qui mène vers l'appli `…/invitation/{jeton}`). L'acceptation verrouille la ligne du lien dans une transaction : la dernière place ne peut pas être prise deux fois ; reprendre le même lien ne prend pas de place ; le créateur ne rejoint pas son propre lien ; un lien révoqué ou expiré refuse les nouveaux venus mais garde ceux déjà entrés. Une équipe rejointe donne le rôle « joueur » (US-025). Les jetons passent dans le corps des requêtes, jamais dans l'adresse d'API, et ne sont pas journalisés ; limite de 30 appels par minute et par compte (ou par adresse IP sans compte) et 20 liens actifs par équipe ou match. L'appli : carte « Inviter par lien » sur la fiche d'une équipe (président, entraîneur, organisateur) et d'un match prévu (partage natif, WhatsApp, SMS, e-mail, copie), page d'accueil `invitation/{jeton}` (aperçu, puis inscription courte et retour automatique, puis nom montré à l'organisateur) et « Mes adhésions » (`adhesions`). Tout exige le réseau et un compte ; aucune donnée locale ni sauvegarde ne change. **Limites** : l'effectif, les matchs et les droits ne sont pas encore partagés entre comptes (lot suivant : espace de synchronisation partagé, avec les droits de l'US-025 refaits côté serveur) ; la date de l'aperçu est en UTC (le serveur ne garde pas le fuseau) ; l'invité n'est pas encore rattaché à un joueur du répertoire (US-028) ; les réponses « Je viens » sont à l'US-027 ; les liens expirés ne sont pas encore purgés.

### US-027 — Répondre à une invitation (RSVP)
En tant que joueur invité, je veux répondre « Je viens », « Je ne viens pas » ou « Peut-être » afin que l'organisateur sache sur qui compter.
Priorité : M — Taille : M — Dépend de : US-026, US-068
Critères d'acceptation :
- Un joueur qui a répondu « Je viens » peut se retirer ; la place est libérée et proposée à la liste d'attente (US-029). Cette règle pourra être revue si d'autres contraintes apparaissent.
- Un joueur qui a répondu « Je ne viens pas » ne peut plus changer d'avis : il faut une nouvelle invitation de l'organisateur.
- Un joueur qui a répondu « Peut-être » doit confirmer ou se retirer avant un délai avant le match, configuré par l'organisateur (24 h par défaut).
- L'organisateur choisit ce qui se passe à l'approche du délai : rappeler le joueur (notification dans l'appli, US-031 ; push en R5), le retirer automatiquement, ou ne rien faire.
- Le retrait automatique est évalué à la lecture et à la synchronisation, sans tâche planifiée.
- L'organisateur voit en temps réel qui a répondu quoi.
- Les réponses sont visibles pour tous les participants si l'organisateur l'a décidé.

**Note (US-027)** : les réponses sont gardées côté serveur (table `rsvp_responses`, migration `Rsvp`, une ligne par organisateur, match et invité ; clé primaire = une seule réponse). Règles dans `RsvpRules` : première réponse libre (« Je viens », « Peut-être », « Je ne viens pas ») ; un « peut-être » se confirme ou se retire ; un « Je viens » se retire ; **un refus, un retrait et un retrait automatique sont définitifs**. Le retrait est donc, lui aussi, définitif dans ce lot (règle à revoir si l'organisateur veut le rouvrir). Pour répondre de nouveau, il faut une autre invitation de l'organisateur : entrer par un nouveau lien efface la réponse définitive (reprendre le même lien ne l'efface pas), et « Mes adhésions » ne montre qu'une adhésion par match. L'écriture est conditionnelle (`INSERT … ON CONFLICT … WHERE réponse actuelle permise`), donc deux appuis simultanés ne se croisent pas. Réglages de l'organisateur, gardés sur le match et publiés avec la copie de l'US-068 : délai du « peut-être » (1 à 168 h avant le match, 24 h par défaut), action (rappeler, retirer automatiquement, ne rien faire) et visibilité des réponses pour les invités ; ils s'appliquent quand le match est republié. **Retrait automatique sans tâche planifiée** : à chaque lecture ou réponse, si l'action est « retirer » et le délai est passé, les « peut-être » deviennent « retiré automatiquement » (Render gratuit s'endort : rien ne tourne en continu). Un nouveau « peut-être » est refusé après ce délai. Le « rappel » est affiché dans l'appli (consigne « confirme ou retire-toi avant… » sur la page du match) ; les notifications arrivent avec l'US-031 et les push en R5. Un match terminé, annulé ou commencé n'accepte plus de réponses. L'organisateur voit qui a répondu quoi dans le panneau d'invitation (actualisé à l'ouverture et sur demande, pas en continu) ; les invités voient les compteurs, et les noms seulement si l'organisateur l'a décidé. Les places restantes décomptent les joueurs inscrits par l'organisateur et les « Je viens » : une même personne inscrite et ayant répondu serait comptée deux fois tant qu'elle n'est pas liée à un joueur (US-028). **Limites** : pas de liste d'attente (US-029) ni de capacité bloquante ; pas de notification (US-031) ; les réponses exigent le réseau (rien n'est mis en attente).

### US-028 — Lier un joueur local à un compte réel
En tant qu'organisateur, je veux relier un joueur de mon répertoire (créé sans compte) au compte de la personne quand elle s'inscrit afin de conserver son historique.
Priorité : S — Taille : M — Dépend de : US-026, US-067
Critères d'acceptation :
- Une personne qui rejoint par invitation peut être associée à un joueur existant.
- L'historique du joueur (matchs, statistiques) suit le compte après liaison.
- La liaison est refusée si le joueur est déjà lié à un autre compte.
- Une liaison peut être annulée par l'organisateur.

**Note (US-028)** : la liaison est **locale** : l'organisateur relie, dans le panneau d'invitation (équipe ou match), une personne entrée par un de ses liens à un joueur de son répertoire (`Player.AccountId`, `PlayerService.LinkAccountAsync` / `UnlinkAccountAsync`). Le joueur garde son identifiant : ses matchs et ses statistiques, qui sont rattachés à lui, ne bougent pas, et c'est ce qui fait que « l'historique suit le compte ». Refus : joueur déjà relié à un autre compte, compte déjà relié à un autre joueur, joueur du profil (« moi »). Annuler la liaison ne supprime ni le joueur ni son historique. L'organisateur reçoit le compte de chaque personne entrée par **ses** liens (`InvitationMember.AccountId`, un identifiant aléatoire) : c'est ce qui permet de relier. **Fin du double compte** : la copie du match publiée contient les comptes des joueurs inscrits qui sont reliés (`MatchSnapshot.LinkedAccounts`, jamais de nom ni de note en plus) ; leur « Je viens » est gardé mais ne compte pas dans les places, ne va jamais en liste d'attente et un invité relié qui attendait entre aussitôt. Après une liaison, l'organisateur republie le match pour que les places en tiennent compte. **Limites** : la liaison n'est pas partagée entre appareils de l'organisateur autrement que par la synchronisation du joueur ; l'invité ne voit pas qu'il est relié ; l'organisateur ne peut pas relier un compte qui ne sort d'aucun de ses liens.

### US-029 — Liste d'attente et remplaçants
En tant qu'organisateur, je veux fixer un nombre maximum de joueurs, gérer une liste d'attente et désigner des remplaçants afin de gérer les désistements.
Priorité : M — Taille : M — Dépend de : US-027
Critères d'acceptation :
- Au-delà de la capacité, les nouveaux inscrits entrent en liste d'attente avec un rang.
- Quand une place se libère, le premier en attente est promu automatiquement (réglable : automatique ou à confirmer par l'organisateur) et prévenu.
- Un joueur peut être marqué « remplaçant » dans la composition.
- Le rang d'attente est visible par le joueur concerné.

**Note (US-029)** : la capacité des invités est le format du match (joueurs par équipe × équipes) moins les joueurs inscrits par l'organisateur. Un « Je viens » reçu quand elle est atteinte est gardé comme **« en liste d'attente »** (`RsvpResponse.Waiting`, migration `WaitingList` : la contrainte de la table accepte la valeur). Le compte des places et l'écriture se font sous un verrou par match (`pg_advisory_xact_lock`) : la dernière place ne va qu'à une personne. Le rang n'est pas stocké : il se déduit de l'heure de réponse (égalité départagée par identifiant), donc personne n'est renuméroté quand quelqu'un se retire. Un « peut-être » confirmé alors que le match s'est rempli passe aussi en attente. Qui est en attente peut se retirer (définitif, comme pour « Je viens »). **Promotion** : réglage de l'organisateur `AutoPromote` (automatique par défaut), publié avec la copie du match. Automatique : à chaque lecture ou réponse, les places libres vont aux premiers de la liste (aussi quand l'organisateur republie avec plus de places) ; pas de tâche planifiée, Render gratuit s'endort. Manuel : bouton « Faire entrer le premier de la liste d'attente » (`POST /invitations/shared/match/{id}/promote`), sans effet s'il ne reste pas de place. Le joueur est « prévenu » par le changement de statut visible sur la page du match ; les vraies notifications arrivent avec l'US-031. **Remplaçants** : dans cette version, le remplaçant est le joueur hors du terrain de la composition (le banc, déjà géré) ; aucun drapeau supplémentaire n'est ajouté, à décider avec l'US-028. **Limites** : la capacité ne compte pas encore deux fois la même personne seulement une fois liée à un joueur (US-028) ; les réponses exigent le réseau.

### US-030 — Page de match partageable en lecture seule
En tant qu'organisateur, je veux partager un lien vers une page de match consultable sans compte afin d'afficher la composition et le score aux visiteurs.
Priorité : S — Taille : M — Dépend de : US-026
Critères d'acceptation :
- La page affiche équipes, composition et score, mais jamais de données privées (e-mails, notes).
- L'aperçu du lien dans les messageries est correct.
- Le lien peut être désactivé par l'organisateur.

### US-031 — Centre de notifications dans l'appli
En tant qu'utilisateur, je veux voir dans l'appli les événements qui me concernent (invitation, promotion depuis la liste d'attente, match modifié ou annulé) afin de ne rien manquer.
Priorité : S — Taille : M — Dépend de : US-027
Critères d'acceptation :
- Les notifications sont conservées et marquées comme lues.
- Un badge indique le nombre de non-lues.
- Une notification renvoie vers l'écran concerné.
- Les notifications reçues hors ligne apparaissent à la prochaine synchronisation.

**Note (US-031)** : les notifications sont gardées **côté serveur** (table `notifications`, migration `Notifications`, RLS sans politique) : le serveur écrit le type, le nom de l'équipe ou du match et la personne concernée, **pas le texte**, que l'appli compose dans la langue de la personne. Événements : quelqu'un entre par un lien (organisateur, une seule fois même si le lien est rouvert) ; une réponse, « en attente » comprise (organisateur) ; promotion depuis la liste d'attente ; « peut-être » retiré automatiquement ; match annulé, ou date ou lieu modifiés à la republication (invités, une seule notification, l'annulation l'emportant ; la première publication ne notifie personne). **Sans tâche planifiée** : comme pour le retrait des « peut-être » et la promotion, ces événements sont détectés quand quelqu'un lit ou répond (Render gratuit s'endort) ; une promotion constatée à la lecture notifie donc au moment de cette lecture. Chaque personne garde 100 notifications au plus et 60 jours. Endpoints : `GET /notifications`, `GET /notifications/unread` (badge), `POST /notifications/read` (identifiants, ou toutes) ; toujours limités à la personne connectée. Côté appli : écran `/notifications` (depuis « Plus »), badge sur « Plus », relu à l'ouverture, au retour du réseau et en changeant d'écran (au plus toutes les 30 s) ; une notification mène à `equipes/…`, `matchs/…` (organisateur) ou `adhesions/…` (invité) et se marque lue en l'ouvrant. **Hors ligne** : la dernière liste reçue est gardée sur l'appareil, par compte, et signalée comme telle ; les nouvelles apparaissent à la lecture suivante. **Limites** : marquer comme lu demande le réseau (rien n'est mis en attente) ; pas de notification d'invitation reçue (le lien passe par la messagerie) ni pour les équipes modifiées ; le rappel avant match est l'US-045 et le push l'US-072.

### US-067 — Voir l'équipe que j'ai rejointe
En tant que joueur ayant rejoint une équipe par invitation, je veux voir cette équipe (nom, effectif, rôles, matchs à venir) afin de savoir ce qui m'attend.
Priorité : M — Taille : M — Dépend de : US-025, US-026
Critères d'acceptation :
- L'organisateur publie un instantané en lecture seule : équipe, noms de l'effectif, rôles, poste principal, matchs à venir.
- Aucune note privée ni niveau n'est partagé (RG-JOU-06).
- Un membre peut se retirer de l'équipe.
- Le dernier instantané reçu reste consultable hors ligne.

**Note (US-067)** : l'organisateur **publie une copie** de l'équipe (nom, sport, couleur, format, effectif avec rôle et poste principal du sport de l'équipe, matchs prévus à venir, 30 au plus) ; aucun niveau, aucune note ni identifiant du répertoire n'en sort (RG-JOU-06). Le serveur n'a pas de notion d'équipe : il vérifie la forme (`SharedTeamRules`, 64 Ko au plus) et garde le JSON sous l'organisateur et l'identifiant de l'équipe (table `shared_snapshots`, migration `SharedSnapshots`, RLS sans politique) ; republier remplace la copie. Points d'entrée : `PUT` et `DELETE /invitations/shared/team/{équipe}` (publier, arrêter de partager), `GET /invitations/joined/{adhésion}/team` (lire) et `DELETE /invitations/joined/{adhésion}` (quitter : la ligne disparaît et la place est rendue au lien, sous le même verrou que l'acceptation). Un membre ne lit que par un lien qu'il a utilisé ; sinon, ou si le lien n'est pas celui d'une équipe, la réponse est « introuvable », sans rien révéler. Révoquer un lien ne retire pas ses membres ; arrêter de partager cache la copie. L'appli : carte « Partage de l'équipe » dans le panneau d'invitation (la copie est publiée en même temps que le premier lien, puis à la demande), page `adhesions/{adhésion}` en lecture seule avec « Quitter l'équipe », et copie gardée dans le magasin technique (clé par compte, non synchronisée) : sans réseau, la dernière copie reçue s'affiche, signalée. La copie ne se met à jour que si l'organisateur la republie. **Limites** : les matchs invités (US-068) et les droits côté serveur (US-069) ne sont pas faits ; la copie n'est pas republiée automatiquement ; le mode hors ligne pour les adhésions suppose un compte connecté.

### US-068 — Voir le match auquel on m'a invité
En tant que joueur invité à un match, je veux voir ce match (date, lieu, format, statut, places restantes, noms des confirmés) afin de décider de ma réponse.
Priorité : M — Taille : M — Dépend de : US-026, US-067
Critères d'acceptation :
- Même principe que l'US-067 : instantané publié par l'organisateur, en lecture seule.
- Aucune donnée privée n'est partagée.
- Le dernier instantané reçu reste consultable hors ligne.
- À réaliser avant l'US-027.

**Note (US-068)** : même principe que l'US-067, pour un match. L'organisateur publie une **copie en lecture seule** du match (date, durée, sport, format, une ou deux équipes, lieu, statut, noms des joueurs inscrits par ordre alphabétique ; ni notes ni niveaux) ; le serveur la vérifie (`SharedMatchRules`) et la garde dans la même table `shared_snapshots`, sous la cible « Match » (aucune migration de plus). Points d'entrée : `PUT` et `DELETE /invitations/shared/match/{match}` et `GET /invitations/joined/{adhésion}/match` ; quitter reste `DELETE /invitations/joined/{adhésion}`. Un lien d'équipe ne se lit pas comme un match, ni l'inverse. L'appli : carte « Partage du match » dans le panneau d'invitation d'un match prévu (copie publiée avec le premier lien, puis à la demande), page `adhesions/match/{adhésion}` en lecture seule, copie hors ligne comme pour l'équipe. **Limite** : « noms des confirmés » n'existe pas avant les réponses de l'US-027 ; en attendant, la copie montre les joueurs inscrits par l'organisateur, et les places restantes se calculent sur eux. L'US-027 remplacera cette liste par les réponses.

### US-069 — Droits côté serveur selon le rôle
En tant que propriétaire d'une équipe, je veux que le serveur applique les rôles (président, entraîneur, organisateur, joueur) afin que personne ne dépasse ses droits.
Priorité : M — Taille : M — Dépend de : US-067
Critères d'acceptation :
- Les rôles sont conservés dans une table d'adhésion côté serveur et jamais repris du contenu envoyé par le client.
- Toute publication ou modification est refusée si le rôle ne l'autorise pas.
- Les règles reprennent celles de l'US-025.

**Note (US-069)** : le rôle d'un membre est gardé dans la table `team_roles` (migration `TeamRoles` : propriétaire, équipe, membre, rôle ; pas de ligne = joueur) et **jamais lu dans l'instantané** que l'organisateur publie (les rôles de `TeamSnapshot` ne servent qu'à l'affichage). Le propriétaire de l'équipe, qui publie depuis son appareil, en est toujours le président ; il donne le rôle de joueur, d'organisateur ou d'entraîneur à un membre entré par un de ses liens (`PUT /invitations/team/{équipe}/members/{compte}/role`, `SetMemberRoleAsync`) ; le rôle de président ne s'attribue pas, il se transmet depuis l'appareil (US-025) : le serveur répond 400. Les droits reprennent `TeamAccess` (US-025) via `ServerTeamRules` : le président et l'entraîneur modifient la composition, le président seul gère l'équipe, **le président, l'entraîneur et l'organisateur invitent**. Application côté serveur : un membre dont le rôle permet d'inviter crée un lien pour l'équipe qu'il a rejointe (`POST /invitations/joined/{adhésion}/links`) ; le lien est **au nom du propriétaire** (il le voit dans sa liste, avec les mêmes limites de 20 liens actifs, et peut le révoquer) ; un joueur reçoit 403 `forbidden`. Toute publication, modification ou révocation reste attachée à l'identité de l'appelant : un membre qui publie une équipe publie la sienne, jamais celle du propriétaire. Le rôle du membre est rendu par « Mes adhésions », la page de l'équipe (`MyRole`) et la liste du propriétaire. **Limites** : la modification de la composition par un entraîneur ou un président autre que le propriétaire n'existe pas encore (elle suppose l'espace partagé de l'US-070) ; un membre ne peut ni lister ni révoquer les liens (seul le propriétaire) ; le rôle n'est pas notifié au membre (US-031 ne le couvre pas).

### US-070 — Espace d'équipe modifiable à plusieurs
En tant que membre autorisé, je veux modifier l'effectif et les matchs d'une équipe partagée afin de travailler à plusieurs.
Priorité : C — Taille : L (à découper avant de commencer) — Dépend de : US-069
Critères d'acceptation :
- Plusieurs auteurs peuvent modifier les mêmes données, selon leur rôle.
- Les conflits de modification sont résolus de façon prévisible et visible.
- Le mode hors ligne reste utilisable et se synchronise à la reconnexion.

**Découpage (US-070)** : lot 1 = **journal des modifications** (fait) ; lot 2 = **édition de l'effectif** par le président, l'entraîneur et l'organisateur, côté serveur, avec version par ligne et conflit refusé (fait) ; lot 3 = **calendrier : matchs à venir de l'équipe** (fait) ; lot 4 = **retour des changements du serveur sur l'appareil du propriétaire** et **modifications hors ligne rejouées au retour du réseau** (fait). Le journal vient d'abord pour que les lots suivants y écrivent leurs modifications.

**Note (US-070, lot 1)** : table `team_journal` (migration `TeamJournal`, à appliquer avant le déploiement ; propriétaire, cible Team ou Match, auteur, nom de l'auteur, personne concernée, valeur, date). Lignes écrites par `InvitationService` : copie publiée ou mise à jour, partage arrêté, membre entré ou retiré, rôle changé, lien créé ou révoqué (un lien créé par un membre porte son nom, une deuxième révocation n'écrit rien). Le propriétaire lit le journal (`GET /invitations/journal?target=&targetId=`), un membre aussi (`GET /invitations/joined/{adhésion}/journal`) mais **sans les lignes de liens**, qui ne regardent que le propriétaire ; un non-membre reçoit « introuvable ». Taille bornée à l'écriture : 200 lignes et 90 jours par équipe ou match. **Le journal est un confort** : s'il ne s'écrit pas, l'action racontée a réussi quand même. L'appli : carte « Journal des modifications » sous le panneau d'invitation (équipe du propriétaire) et sur la page de l'équipe rejointe ; l'auteur s'affiche « Toi » pour soi, son nom pour un membre, « L'organisateur » pour le propriétaire. **Limites** : pas de journal pour les matchs côté membre (page du match invité), pas de copie hors ligne (il se lit avec le réseau) ; les modifications de l'effectif elles-mêmes arrivent au lot 2 ; la date d'une ligne est celle du serveur.

**Note (US-070, lot 2)** : décisions de l'utilisateur : un conflit **refuse** la modification (409 `conflict`, rien n'est écrit, l'appli relit l'effectif et montre la ligne de l'autre avec « Modifié par ») ; les droits sont **président (le propriétaire), entraîneur et organisateur** (`RosterRules.CanEdit`, rôle gardé par le serveur, US-069) ; le joueur lit seulement. Tables `team_roster` (une ligne par joueur : identifiant, nom, poste, rôle d'affichage, **version**, auteur de la dernière modification) et `team_roster_state` (migration `TeamRoster`, à appliquer avant le déploiement). **La première lecture d'un éditeur** reprend l'effectif de la copie publiée et le fait gérer par le serveur (sous verrou : une seule création). Dès lors, les membres voient cet effectif (`SharedTeam.RosterManaged`) et **republier l'équipe ne le remplace plus** ; le propriétaire peut « reprendre l'effectif de l'appareil » (`DELETE /invitations/team/{équipe}/roster`), après quoi republier le remplace de nouveau. La version se vérifie dans la requête SQL même (`WHERE version = @attendue`) : deux écritures simultanées ne passent pas toutes les deux. Points d'entrée, pour le propriétaire (`/invitations/team/{équipe}/roster`) et pour un membre (`/invitations/joined/{adhésion}/roster`) : `GET` (lire), `POST` (ajouter), `PUT /{joueur}` (modifier : nom, poste, version lue), `DELETE /{joueur}?expectedVersion=` (retirer). Le journal reçoit ajout, modification, retrait et reprise. L'appli : carte « Effectif partagé » (`RosterEditor`) sur la page de l'équipe rejointe pour un éditeur, et sous le panneau d'invitation pour le propriétaire. **Limites** : l'effectif modifié sur le serveur **ne redescend pas** dans le répertoire de l'appareil du propriétaire (lot 4) ; le niveau, les notes et les liens avec le répertoire n'existent pas côté serveur, donc un joueur ajouté n'est qu'un nom et un poste ; pas de fusion champ par champ (un champ changé par un autre refuse toute la ligne) ; la liste ne se met pas à jour en direct (relecture après chaque écriture ou sur demande) ; les matchs restent en lecture seule (lot 3) ; un joueur ajouté a le rôle d'affichage « joueur ».

**Note (US-070, lot 3)** : mêmes décisions que le lot 2, reprises sans les rediscuter : conflit = refus (409 `conflict`) puis relecture, droits = président, entraîneur, organisateur. Tables `team_fixtures` et `team_fixtures_state` (migration `TeamFixtures`, à appliquer avant le déploiement) ; une ligne par match : début (avec son décalage), lieu, joueurs par équipe, **version**, auteur de la dernière modification. Première lecture d'un éditeur = reprise des matchs de la copie publiée, sous verrou ; ensuite, republier l'équipe ne les remplace plus, jusqu'à ce que le propriétaire les reprenne (`DELETE /invitations/team/{équipe}/fixtures`). Le calendrier et l'effectif se gèrent **indépendamment** (reprendre l'un ne touche pas l'autre). Points d'entrée sous `/invitations/team/{équipe}/fixtures` (propriétaire) et `/invitations/joined/{adhésion}/fixtures` (membre autorisé) : `GET`, `POST`, `PUT /{match}`, `DELETE /{match}?expectedVersion=`. Les membres voient les matchs **à venir** (`SharedTeam.FixturesManaged`), 30 au plus comme la copie publiée ; l'éditeur voit aussi les passés. Le journal garde ajout, modification, retrait et reprise, avec la date du match. L'appli : carte « Calendrier partagé » (`FixtureEditor`) avec date, heure (fuseau de l'appareil), lieu et format. **Limites** : ces matchs sont des entrées de calendrier, pas des matchs de l'appli (pas de composition, de résultat ni d'invités) ; ils ne redescendent pas dans l'appareil du propriétaire (lot 4) ; pas de fusion champ par champ ; pas de mise à jour en direct.

**Note (US-070, lot 4)** : décisions de l'utilisateur : l'appli **signale** les changements du serveur, **les détaille** et laisse le propriétaire **en choisir quelques-uns et ignorer les autres** (rien ne change dans le répertoire sans son accord) ; hors ligne, la modification va dans une **file d'attente** sur l'appareil, avec la version lue, **rejouée au retour du réseau** (un conflit est signalé comme en ligne). Côté serveur : `GET …/roster?peek=true` et `GET …/fixtures?peek=true` lisent sans faire gérer l'effectif ou le calendrier par le serveur (le propriétaire peut regarder sans rien déclencher). Côté appareil : `SharedChangeDetector` compare l'équipe locale à l'effectif et au calendrier du serveur ; les liens ligne du serveur → joueur ou match de l'appareil sont gardés **sur l'appareil, par compte** (`ISharedLinkStore`, jamais synchronisés) et créés à la première rencontre par le **nom** (joueurs) ou l'**heure de début** (matchs). Changements proposés : joueur ajouté, renommé, retiré ; match ajouté, déplacé ou modifié (ancienne → nouvelle valeur), retiré. Chaque changement porte une clé liée à la **version** de la ligne : un changement ignoré ne revient que si quelqu'un modifie encore la ligne. Le retrait du président n'est jamais proposé. L'import (`SharedChangeService.ApplyAsync`) passe par les services existants : joueur = nom + poste principal, match = match d'une équipe planifié, retrait de match = annulation ; ce que les règles de l'appareil refusent est signalé et reste à décider. File d'attente (`ISharedEditQueue`) : une seule modification en attente par ligne (la dernière, avec la version lue la plus ancienne), envoi dans l'ordre au retour du réseau (`MainLayout`) ou sur demande, arrêt au premier échec réseau, une modification refusée (conflit, droits) reste affichée jusqu'à ce qu'on l'abandonne. L'appli : carte « Changements de l'équipe partagée » (`SharedChangesPanel`) et liste « Modifications en attente » (`PendingEdits`) dans les éditeurs. **Limites** : on ne peut modifier hors ligne que si l'éditeur a été ouvert avec le réseau pendant la session (pas de copie persistante de la vue) ; l'import ne touche ni aux niveaux ni aux notes, et un joueur importé n'a que son poste principal ; un joueur relié à un profil peut voir son renommage refusé ; les changements faits par le propriétaire lui-même depuis un autre appareil apparaissent aussi ; pas de mise à jour en direct ; aucune nouvelle migration.

**Note (US-030)** : décisions de l'utilisateur : la page montre **équipes, composition et score** (jamais d'e-mail, de note ni d'identifiant de compte) et se met à jour **par republication manuelle** (« Mettre à jour la page »). Hypothèse retenue faute de réponse : la page est **rendue par l'API** (`GET /m/{jeton}`, HTML léger avec balises Open Graph, sans script), parce que la PWA statique ne peut pas fournir d'aperçu aux messageries ; elle n'est pas une route Blazor. Table `public_matches` (migration `PublicMatches`, à appliquer avant le déploiement) : une ligne par match, **empreinte** du jeton (jamais le jeton), contenu publié, date. Points d'entrée de l'organisateur : `PUT /public/match/{match}` (publie ou met à jour ; `?renew=true` crée un nouveau lien), `GET` (état), `DELETE` (désactive : le lien rend 404). Le lien complet n'est rendu **qu'à sa création** et se garde sur l'appareil (`IInvitationLinkVault`, clé = identifiant du match) ; depuis un autre appareil, « Nouveau lien » le remplace et l'ancien cesse de marcher. Contenu (`PublicMatch`) : date avec décalage, lieu, sport, format, statut, deux équipes (nom, noms des joueurs, score) ; un match d'une seule équipe n'a pas d'adversaire ; le score ne s'affiche que pour un match terminé. En-têtes `no-store`, `noindex`, `no-referrer` ; tout texte d'utilisateur est échappé. L'appli : carte « Page publique du match » (`PublicMatchPanel`) sur la fiche d'un match non annulé qui a des joueurs. **Limites** : pas d'image d'aperçu (titre et description seulement) ; la page ne montre ni postes ni formation ni buteurs ; la page est figée à la dernière publication (pas de mise à jour automatique, pas d'indication si le match a changé depuis) ; la date est affichée avec le décalage de l'organisateur, sans conversion vers le visiteur ; pas de statistiques de visites.

**Note (US-032)** : décisions de l'utilisateur : une équipe partagée dont le propriétaire supprime son compte **passe à son premier organisateur encore membre** (sinon son partage s'arrête) ; la suppression est **immédiate** après une **connexion récente** ; l'export réunit **les données du serveur et la sauvegarde de l'appareil**. **Export** : `GET /account/export` (JSON : liens créés, équipes et matchs rejoints, réponses, notifications, copies publiées, pages publiques, rôles tenus chez d'autres, lignes de journal dont le compte est l'auteur, données synchronisées) ; l'appli l'assemble avec la sauvegarde locale dans un seul fichier (`AccountDataService`) et le dit si le serveur n'a pas pu être lu. **Suppression** : `POST /account/delete` avec `{ "confirm": true }` ; refus `invalid` sans confirmation, `reauth_required` (403) si le jeton ne prouve pas une authentification de moins de 10 minutes (claim `amr` de Supabase), `unavailable` (503) si la clé d'administration n'est pas configurée — **avant** de toucher aux données. Une seule transaction PostgreSQL (verrou par compte) : pour chaque équipe partagée, l'organisateur reprend invitations, copie publiée, rôles, journal, effectif et calendrier (ses propres adhésions disparaissent, une place se libère, le président affiché de l'effectif devient « joueur », le journal note « X reprend l'équipe ») ; matchs partagés, pages publiques et équipes sans organisateur : supprimés ; le compte quitte les équipes et matchs des autres (places rendues), ses réponses, notifications et données synchronisées sont effacées ; ses traces chez les autres (journal, auteur des lignes d'effectif et de calendrier) perdent son nom (« Un ancien membre »). Puis le compte Supabase est supprimé par l'API d'administration (clé `Supabase__ServiceRoleKey`, secret Render, jamais côté appli) ; si cette dernière étape échoue, la même demande se rejoue (rien à supprimer, le compte part). L'appli : cartes « Mes données » et « Supprimer mon compte » sous la carte de connexion de la page Compte ; la nouvelle preuve d'identité se fait par mot de passe ou par code reçu par e-mail, avec une case « Je comprends que c'est définitif » ; page `/confidentialite` (politique de confidentialité, fr/en/ar), liée depuis « Plus » et la page Compte. **Limites** : les données de l'appareil ne sont pas effacées (la personne les exporte ou les efface elle-même) ; le nouvel organisateur n'a pas l'équipe dans son répertoire local : il gère l'effectif et le calendrier partagés mais ne republie pas la copie (celle-ci reste figée) ; les noms écrits à la main dans l'effectif ou la copie d'une équipe, et les noms de personnes concernées par une ligne de journal, ne sont pas rattachés à un compte et restent ; les places libérées par un joueur supprimé ne sont reprises par la liste d'attente qu'à la prochaine évaluation ; l'organisateur promu n'est pas notifié (le journal le dit) ; le **contact de l'éditeur** de la politique de confidentialité est à renseigner avant l'ouverture au public ; ce texte n'est pas un avis juridique.

### US-071 — Finitions des invitations
En tant qu'organisateur, je veux des liens d'invitation plus complets afin de mieux les gérer.
Priorité : C — Taille : S — Dépend de : US-026
Critères d'acceptation :
- Les liens expirés ou révoqués sont purgés.
- La date de l'aperçu est affichée dans le fuseau horaire de l'organisateur.
- Le rôle de la personne invitée peut être choisi à la création du lien.
- Un lien encore actif peut être recopié depuis l'appareil qui l'a créé.

**Note (US-071)** : `PurgeAsync` supprime, à chaque lecture de la liste d'une équipe ou d'un match, les liens expirés ou révoqués depuis plus de 7 jours (`InvitationRules.PurgeAfterDays`) **et jamais utilisés** : un lien utilisé reste, car les adhésions et les réponses y sont rattachées (suppression en cascade). Le **rôle** du lien (`CreateInvitationRequest.Role`, colonne `role`, migration `InvitationFinishing`) ne vaut que pour une équipe et jamais pour le président ; à l'entrée il est écrit dans `team_roles` **s'il est plus haut** que le rôle déjà tenu (joueur < organisateur < entraîneur), un lien ne fait donc jamais descendre quelqu'un ; les liens créés par un membre (US-069) restent des liens de joueur. Le **décalage horaire** de l'organisateur est gardé (`starts_offset_minutes`) : l'aperçu, la liste et « Mes adhésions » rendent la date avec ce décalage et la page publique l'écrit « 2026-12-24 20:00 UTC+01:00 » au lieu de l'UTC. **Recopier le lien** : le serveur ne garde que l'empreinte du jeton, la copie complète reste donc dans le magasin technique de l'appareil créateur (`IInvitationLinkVault`, clé par compte, jamais synchronisée) ; elle est oubliée à la révocation. **Limites** : un lien créé sur un autre appareil, ou après un effacement des données du navigateur, ne peut plus être recopié (il faut en créer un autre) ; les liens existants n'ont pas de décalage connu (affichés en UTC) ; la copie locale est un secret conservé sur l'appareil comme les jetons de session. La migration `InvitationFinishing` est à appliquer avant le déploiement.

### US-032 — Données personnelles : export et suppression du compte
En tant qu'utilisateur, je veux exporter mes données et supprimer mon compte afin de garder le contrôle de ma vie privée.
Priorité : M — Taille : M — Dépend de : US-021
Critères d'acceptation :
- L'export fournit un fichier lisible regroupant mes données.
- La suppression est confirmée par une étape explicite et demande une reconnexion récente.
- Mes données personnelles sont supprimées ou anonymisées selon des règles documentées ; les matchs partagés restent cohérents pour les autres participants.
- Un texte de politique de confidentialité est accessible depuis l'appli.

**Fin de R1 — point de décision :** à ce stade, l'appli peut être testée avec un public large. Décider de l'ordre de R2 et R3 selon les retours.

---

## 5. Release R2 — Terrains, réservations et visibilité des matchs

Objectif : gérer le lieu et la réservation, et ouvrir certains matchs à des joueurs hors de son cercle.

- **US-040 — Gérer les stades et terrains.** En tant qu'organisateur, je veux enregistrer des stades et leurs terrains (nom, adresse, surface, format, coût, contact) afin de les réutiliser. Priorité : M — Taille : M — Dépend de : US-025.
- **US-041 — Associer un match à un terrain.** Le lieu en texte libre de R0 est remplacé par un terrain choisi dans la liste, sans perdre les anciens matchs. Priorité : M — Taille : S — Dépend de : US-040.
- **US-042 — Suivre une réservation.** En tant qu'organisateur, je veux noter l'état d'une réservation (à réserver, réservée, annulée), son créneau, son coût et son responsable. Priorité : M — Taille : M — Dépend de : US-041.
- **US-043 — Détecter les conflits de créneaux.** Alerte lorsque deux réservations se chevauchent sur le même terrain ou lorsqu'un joueur est convoqué à deux matchs simultanés. Priorité : S — Taille : M — Dépend de : US-042.
- **US-044 — Partager le coût d'un match.** Calcul du coût par joueur et suivi du paiement (déclaratif, sans paiement en ligne). Priorité : C — Taille : M — Dépend de : US-042.
- **US-045 — Rappels avant match.** Notifications dans l'appli (puis push en R5) à J-1 et le jour même. Priorité : S — Taille : M — Dépend de : US-031.
- **US-046 — Match privé ou public.** En tant qu'organisateur, je veux choisir la visibilité d'un match et des critères d'accès (niveau, sport, nombre de places, validation manuelle). Priorité : M — Taille : M — Dépend de : US-029.
- **US-047 — Découvrir les matchs publics et demander à rejoindre.** Liste filtrable (sport, date, ville, niveau), demande de participation, acceptation ou refus par l'organisateur. Priorité : S — Taille : L — Dépend de : US-046.

---

## 6. Release R3 — Évaluations et retours

Objectif : donner de la valeur à long terme via les notes, les commentaires et les retours, dans un cadre bienveillant et maîtrisé.

- **US-050 — Catalogue de postes par sport et postes d'un joueur.** Catalogue de postes personnalisable par équipe, en complément des postes d'un joueur avec un poste principal et une note, livrés en R0 (US-048). Priorité : M — Taille : M — Dépend de : US-010, US-048.
- **US-051 — Note et commentaire par poste et par joueur.** Un entraîneur ou un organisateur évalue un joueur sur un poste donné, avec un auteur et un commentaire ; ces évaluations complètent, ou remplacent, la note privée de l'US-048. Priorité : M — Taille : M — Dépend de : US-050.
- **US-052 — Catalogue de compétences par sport.** Liste de compétences (par exemple passe, tir, placement, endurance) personnalisable par équipe. Priorité : M — Taille : M.
- **US-053 — Note et commentaire par compétence et par joueur.** Priorité : M — Taille : M — Dépend de : US-052.
- **US-054 — Retour d'un joueur sur son propre poste.** Auto-évaluation après un match et comparaison avec les évaluations reçues. Priorité : S — Taille : M — Dépend de : US-051.
- **US-055 — Retour d'un joueur sur les autres joueurs.** Après un match, les participants peuvent noter et commenter leurs coéquipiers selon des règles de visibilité (voir spécifications fonctionnelles). Priorité : S — Taille : L — Dépend de : US-053.
- **US-056 — Note et commentaire de match.** Évaluation du match (ambiance, terrain, organisation) et vote du joueur du match. Priorité : S — Taille : M — Dépend de : US-012.
- **US-057 — Synthèse et évolution d'un joueur.** Moyennes par compétence et poste, courbes d'évolution. Priorité : S — Taille : M — Dépend de : US-053.
- **US-058 — Modération et signalement.** Signaler un commentaire, le masquer, bloquer un utilisateur. Priorité : M — Taille : M — Dépend de : US-055. À livrer **avant** d'ouvrir les retours entre joueurs à un large public.
- **US-059 — Équilibrage amélioré par les notes.** L'algorithme de US-009 utilise les évaluations reçues en plus du niveau perçu (les notes de postes de l'US-048 alimentent déjà l'attribution des postes, US-049 et US-066). Priorité : C — Taille : S — Dépend de : US-057.

---

## 7. Release R4 — Entraînements et compétitions

- **US-060 — Gérer une séance d'entraînement.** Date, lieu, objectifs, convocation, présences, notes. Priorité : S — Taille : M — Dépend de : US-025.
- **US-061 — Créer une compétition (ligue ou coupe).** Nom, format, règles de points, équipes participantes. Elle reprend la saison d'une équipe de l'US-038 en l'ouvrant à plusieurs équipes. Priorité : S — Taille : L — Dépend de : US-038.
- **US-062 — Générer un calendrier.** Championnat aller simple/aller-retour et élimination directe, avec réglage des dates. Priorité : S — Taille : L — Dépend de : US-061.
- **US-063 — Saisir les résultats et obtenir le classement.** Classement automatique avec règles de départage paramétrables. Priorité : S — Taille : M — Dépend de : US-062.
- **US-064 — Note et commentaire par compétition.** Priorité : C — Taille : S — Dépend de : US-063.
- **US-065 — Statistiques avancées.** Tendances par joueur, par équipe, par compétition, comparaisons. Priorité : C — Taille : L — Dépend de : US-063.

---

## 8. Release R5 — Médias, confiance et finition

- **US-070 — Photos.** Avatar, photos de match et d'équipe, compression côté appareil, stockage sécurisé, suppression. Priorité : S — Taille : M.
- **US-071 — Validation de profil.** Niveaux de confiance (e-mail vérifié, téléphone vérifié, validé par un organisateur ou un club) avec badge. Priorité : S — Taille : M.
- **US-072 — Notifications push.** Abonnement aux notifications web (installation de la PWA requise sur iOS), préférences par type. Priorité : S — Taille : L — Dépend de : US-031.
- **US-073 — Relecture des traductions et langues supplémentaires.** Anglais et arabe sont livrés en R0 (US-018) ; ici : relecture par des locuteurs natifs et autres langues. Priorité : C — Taille : M — Dépend de : US-018.
- **US-074 — Administration et modération.** Outil minimal pour traiter les signalements et suspendre un compte. Priorité : S — Taille : M — Dépend de : US-058.
- **US-075 — Accessibilité et performances.** Audit (lecteur d'écran, contrastes, budget de performance) et correctifs. Priorité : S — Taille : M.

---

## 9. Release R6 — Applications natives

- **US-080 — Application mobile.** Réutilisation de l'interface web dans une application native pour les notifications natives et la géolocalisation (matchs proches, aide à la localisation du terrain). Priorité : C — Taille : L.
- **US-081 — Application desktop pour organisateurs et gestionnaires.** Vues denses (calendrier, plusieurs équipes, exports). Priorité : C — Taille : L.

---

## 10. Suggestions ajoutées par rapport à la description initiale

| Ajout | Pourquoi |
|---|---|
| Export / import des données (US-015) | Les données locales peuvent être effacées par le navigateur : indispensable pour un mode hors ligne fiable. |
| Partage de la composition (US-011) | Les groupes de joueurs vivent dans WhatsApp : c'est le moyen le plus rapide de démontrer la valeur dès R0. |
| Équilibrage automatique (US-009) | Fonctionnalité visible et amusante dès le MVP, qui incite à renseigner le niveau des joueurs. |
| Joueur invité lié ensuite à un compte (US-028) | Permet de démarrer sans exiger que chaque joueur crée un compte. |
| Équipe locale, convocations, composition et saisons (US-033 à US-039) | Un entraîneur ou un président suit sa propre équipe contre des adversaires extérieurs : c'est le cas le plus courant du foot amateur, et il prépare les équipes de R1 et les compétitions de R4. |
| Postes favoris notés et formations recommandées (US-048, US-049, US-066) | Donner à chaque joueur plusieurs postes avec une note rend le placement automatique utile : l'appli propose la composition où chacun est le meilleur. |
| Rôles contextuels (US-024) | Une même personne est organisatrice d'un match et simple joueuse d'un autre. |
| Suppression de compte et export de données (US-032) | Obligation RGPD pour des utilisateurs dans l'Union européenne, et condition des boutiques d'applications en R6. |
| Modération avant les retours entre joueurs (US-058) | Les commentaires sur autrui sont le principal risque de conflit et d'abus. |
| Page de match en lecture seule (US-030) | Donne de la visibilité sans obliger les spectateurs à s'inscrire. |

## 11. Questions ouvertes

1. **Échelle de notation** : 1 à 5 étoiles ou 1 à 10 ? (Cette version suppose 1 à 5.)
2. **Visibilité des retours entre joueurs** : anonymes agrégés, nominatifs, ou au choix de l'équipe ?
3. **Mineurs** : des joueurs de moins de 18 ans seront-ils concernés (équipes amateur, jeunes) ? Cela impose des règles de consentement et de visibilité.
4. **Réservation** : suivi manuel seulement, ou intégration à terme avec des plateformes de réservation de terrains ?
5. **Paiement** : partage de coûts déclaratif suffisant, ou paiement en ligne à terme ?
6. **Modèle économique** : gratuit au démarrage, puis offre pour clubs et organisateurs ? Cela peut influencer les US de R4 à R6.
7. **Langue de départ** : *tranché* — français, anglais et arabe dès R0 (US-018), calendrier grégorien ou hijri.
8. **Plusieurs équipes par appareil** : *proposé* — oui dès R0 (US-034), une équipe principale étant présélectionnée ; à confirmer avec le mode « club » de R1.
9. **Joueurs de l'adversaire** : faut-il pouvoir enregistrer ceux de l'adversaire (buteurs, cartons) ? Cette version suppose que non : seul le score de l'adversaire est saisi (US-033).
