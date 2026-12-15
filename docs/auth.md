# Comptes : mise en place de Supabase Auth (US-021)

L'appli appelle Supabase Auth directement. Le compte est facultatif : tant que la configuration ci-dessous manque, l'écran « Compte » est masqué et rien ne change pour les utilisateurs.

## 1. Réglages Supabase (projet de test)

Supabase envoie lui-même tous les e-mails (confirmation, mot de passe oublié). Changer de service d'envoi plus tard ne touche pas à l'appli : on change seulement le SMTP dans Supabase.

1. **Authentication → Sign In / Providers → Email** : activé, **Confirm email** activé. Mot de passe de 8 caractères au moins.
2. **Authentication → URL Configuration** :
   - **Site URL** : `https://masoltani.github.io/alfariq/`
   - **Redirect URLs** : `https://masoltani.github.io/alfariq/compte/lien` (et `http://localhost:<port>/compte/lien` pour le développement local). Sans cela, Supabase refuse la redirection et renvoie vers la Site URL.
3. **E-mails (SMTP)** : le service intégré de Supabase envoie **2 messages par heure** et **seulement aux membres de l'équipe**. Pour de vrais testeurs, configurer un **SMTP personnalisé** (Project Settings → Authentication → SMTP Settings) : Brevo (300 e-mails par jour gratuits), Mailjet, SMTP2GO, Resend... Avec un SMTP personnalisé, la limite passe à 30 e-mails par heure (réglable dans Authentication → Rate Limits).
4. **Gabarits d'e-mail** : les gabarits par défaut contiennent déjà le lien (`{{ .ConfirmationURL }}`) : **rien à modifier**. Depuis juin 2026, un nouveau projet gratuit ne peut d'ailleurs modifier ses gabarits qu'avec un SMTP personnalisé. Pour proposer en plus un code à saisir, ajouter `{{ .Token }}` dans les gabarits **Confirm signup** et **Reset Password** (facultatif).

### Comment ça se passe pour l'utilisateur

- **Inscription** : l'e-mail contient un lien. Il ouvre le site dans le navigateur (sur iPhone, jamais dans la PWA installée) : la page affiche « Compte confirmé » et l'utilisateur se connecte avec son mot de passe dans l'appli. S'il y a un code dans l'e-mail, il peut aussi le saisir dans l'appli.
- **Mot de passe oublié** : le lien ouvre une page « Choisis ton nouveau mot de passe ». Ensuite il se connecte dans l'appli avec ce mot de passe.
- Un lien expiré ou déjà utilisé affiche un message et invite à redemander un e-mail.

## 2. Récupérer l'adresse et la clé

**Project Settings → API Keys** (ou « Data API ») :
- **Project URL** : `https://<référence>.supabase.co`
- **Publishable key** : `sb_publishable_...` (ou l'ancienne clé `anon`). Cette clé est **publique** par conception.
- Ne jamais utiliser la clé **secret** / `service_role` dans l'appli.

## 3. Site déployé (GitHub Pages)

Repository **Settings → Secrets and variables → Actions → Variables** (onglet *Variables*, pas *Secrets*) :

| Variable | Valeur |
|---|---|
| `SUPABASE_URL` | Project URL |
| `SUPABASE_PUBLISHABLE_KEY` | Publishable key |

Le workflow `deploy.yml` les écrit dans `wwwroot/appsettings.json` avant la publication. Relancer le déploiement (Actions → *Deploy Blazor WASM to GitHub Pages* → Re-run, ou une nouvelle fusion sur `master`).

## 4. Développement local

Créer `src/AlFariq.Web/wwwroot/appsettings.Development.json` (ignoré par Git) :

```json
{ "Supabase": { "Url": "https://<référence>.supabase.co", "PublishableKey": "sb_publishable_..." } }
```

## 5. Vérifier

1. **Plus → Compte** apparaît.
2. *Créer un compte* → un e-mail arrive → toucher le lien → « Compte confirmé » → se connecter dans l'appli.
3. Fermer et rouvrir l'appli, puis couper le réseau : toujours connecté.
4. *Se déconnecter*, puis *Mot de passe oublié* → lien → nouveau mot de passe → se reconnecter.
5. Dans Supabase → Authentication → Users : l'utilisateur est listé.

## Sécurité

- Les jetons sont gardés dans le stockage local du navigateur : aucun script tiers n'est chargé ; ajouter une CSP avant d'ouvrir au public.
- La déconnexion efface la session de l'appareil, même hors ligne.
- Le site GitHub Pages utilise le projet de **test** tant que la production n'existe pas : les comptes de test ne seront pas repris.
