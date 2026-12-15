# ADR 0005 — Comptes : Supabase Auth depuis la PWA

Statut : proposé — 09/12/2026 (US-021)

## Contexte

- Le client est hors ligne d'abord ; le compte est facultatif (R0 reste utilisable sans lui) et ne doit jamais bloquer l'accès aux données locales.
- Supabase Auth est retenu (D6). Reste à décider qui l'appelle (la PWA ou l'API), comment on se connecte dans une PWA installée, et où vit la session.
- Un lien magique s'ouvre dans le navigateur par défaut, pas dans la PWA installée : la session ouverte par le lien serait dans un autre stockage que celui de l'appli.

## Décision

- **La PWA appelle Supabase Auth directement** (API REST `/auth/v1/...`, avec la clé publique « publishable »). L'API n'intervient pas dans la connexion ; elle validera le jeton à partir de l'US-022, quand elle en a besoin.
- **Pas de bibliothèque client Supabase** : cinq appels HTTP simples, une dépendance de moins à faire tenir dans Blazor WebAssembly (réduction du code, poids, mises à jour).
- **Connexion par mot de passe, ou par code à usage unique reçu par e-mail** (6 à 10 chiffres) plutôt que par lien. Même mécanisme pour confirmer l'inscription et réinitialiser le mot de passe (`signup`, `email`, `recovery`). Aucune adresse de redirection à gérer, et cela marche dans la PWA installée.
- **Session** : jeton d'accès (JWT court), jeton de renouvellement et identité, gardés dans le `localStorage`. Renouvellement 5 minutes avant l'expiration (minuteur) et au retour du réseau, un seul à la fois.
- **Hors ligne, on reste connecté.** Un renouvellement qui échoue pour cause de réseau ou de serveur ne déconnecte jamais ; seul un jeton de renouvellement refusé (4xx) le fait. Un jeton expiré n'est jamais fourni à l'API (`GetAccessTokenAsync` rend `null`).
- **Se déconnecter** efface la session de l'appareil même sans réseau, demande à Supabase de fermer cette session seulement (`scope=local`) et ne touche pas aux données locales.
- **Pas de révélation des comptes** : demander un code pour une adresse inconnue répond comme pour une adresse connue.
- **Configuration publique** : l'adresse du projet et la clé publishable vont dans `wwwroot/appsettings.json`, rempli au déploiement depuis des variables GitHub. Sans elles, la fonction est masquée.
- **Structure** : interface et modèles dans `AlFariq.Application.Auth` (la couche UI ne dépend pas du client) ; implémentation dans `AlFariq.Client.Core.Auth`.

## Alternatives écartées

- Bibliothèque `supabase-csharp` : lourde, compatibilité WebAssembly et réduction du code à vérifier, API qui bouge.
- Lien magique ou OAuth avec redirection : sortie de la PWA installée, gestion des adresses de retour et du fragment d'URL.
- Faire passer la connexion par notre API : un service de plus dans le chemin critique, démarrage à froid de Render sur la première connexion.
- Jeton dans IndexedDB : même exposition qu'avec `localStorage` face à un script injecté, pour plus de code.

## Conséquences

- Les e-mails de Supabase doivent contenir `{{ .Token }}` (gabarits à modifier) et il faut un SMTP personnalisé pour envoyer à n'importe qui (`docs/auth.md`).
- Les jetons sont lisibles par tout script de l'origine : aucun script tiers n'est chargé, et une politique de sécurité du contenu (CSP) reste à ajouter avant de s'ouvrir au public.
- La session n'a de sens côté API qu'avec l'US-022 : validation de signature (JWKS) et lecture de l'identifiant à ce moment-là.
- Les comptes créés sur le projet Supabase de test n'existent pas sur celui de production.

## Amendement du 12/12/2026 : le lien d'abord, le code en option

Décision du propriétaire : les e-mails (confirmation, mot de passe oublié) restent gérés par Supabase Auth, avec un SMTP interchangeable, et le service d'envoi peut changer sans toucher à l'appli.

- Les e-mails contiennent le **lien** par défaut (gabarits standard de Supabase, rien à modifier). Il renvoie vers `compte/lien` avec la session dans le fragment de l'adresse (flux implicite) ; la page l'ouvre, retire les jetons de l'adresse et affiche « compte confirmé » ou le formulaire de nouveau mot de passe.
- Le lien ne peut pas garantir l'ouverture de la PWA installée (iOS : jamais ; Android et ordinateur : selon le navigateur) : la page ne s'appuie donc pas sur un transfert de session. Elle confirme, puis l'utilisateur se connecte dans l'appli avec son mot de passe. Elle ouvre aussi la session dans le contexte où le lien s'ouvre, ce qui est un plus quand c'est la PWA.
- Le **code** reste possible pour qui ajoute `{{ .Token }}` aux gabarits : même service, deux chemins.
- Le fragment est conservé tant que la session n'est pas ouverte (réessai possible hors ligne) puis effacé de l'adresse et de l'historique.
- Migration future : le seul point de contact avec Supabase est `IAccountService` ; remplacer Supabase Auth ou le service d'envoi revient à changer une implémentation ou la configuration SMTP.
