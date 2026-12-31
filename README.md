# KILLER – Réveillon 2027

Application mobile-first en français pour jouer au Killer à huit sur un téléphone partagé.

## Architecture

- **Frontend** : React 18, TypeScript, Vite, Tailwind CSS, Lucide.
- **Backend** : ASP.NET Core Web API .NET 10, EF Core 10, SQLite.
- **Déploiement** : une seule image Docker qui sert le build Vite depuis ASP.NET Core et l'API REST sous `/api`.
- **Stockage** : une base SQLite au chemin indiqué par `KILLER_DB_PATH`. Le catalogue des 32 défis n'existe que côté serveur.

Les mutations de partie sont sérialisées par un verrou d'application et écrites dans des transactions SQLite. Le service Render doit rester en instance unique (la base SQLite sur disque n'est pas conçue pour plusieurs instances applicatives concurrentes).

## Fonctionnalités

- Roster fixe : Maëlle, Coline, Dylan, Marie, Julien, Charlène, Quentin et Rémy.
- Tirage d'une boucle de cibles sans auto-ciblage, plus huit défis différents tirés parmi les 32 défis côté serveur.
- Consultation individuelle d'une mission avec confirmation de confidentialité, réponse HTTP `no-store`, masquage manuel, masquage à la mise en arrière-plan et après 35 secondes sans activité.
- Élimination validée côté serveur : la cible et le défi passent au joueur qui réussit, la personne éliminée est désactivée, et une seconde élimination est refusée.
- Tableau public sans cibles ni défis, état du gagnant, administration par PIN : état du roster, annulation du dernier coup, réinitialisation et nouveau tirage.
- Endpoint de disponibilité : `GET /health`.

## Confidentialité — à lire avant de jouer

Les missions ne sont jamais incluses dans l'état public de la partie ou dans le code JavaScript livré au navigateur. Le navigateur ne les garde qu'en mémoire pendant leur affichage ; elles ne vont ni dans `localStorage`, ni dans `sessionStorage`, ni dans l'URL. Les réponses de mission demandent explicitement à ne pas être mises en cache.

**Cette confidentialité protège surtout des regards indiscrets, ce n'est pas une authentification forte.** Comme le jeu se joue sur un téléphone partagé, une personne qui peut manipuler l'écran ou appeler l'API peut choisir le prénom d'un autre joueur et consulter sa mission. Le PIN protège les actions d'administration, pas l'identité des huit joueurs. Expliquez cette limite aux participants et convenez de jouer fair-play.

L'administration est limitée à six essais de PIN par minute. Le jeton d'administration signé expire après huit heures et reste uniquement en mémoire dans l'interface. Changez le PIN par défaut (`2027`) via `ADMIN_PIN` et configurez un `ADMIN_TOKEN_SECRET` distinct, long et aléatoire.

## Lancer en local

Prérequis : Node.js 22+, npm 10+ et .NET SDK 10.

1. Démarrer l'API, depuis la racine :

   ```sh
   export ADMIN_PIN='un-pin-local'
   export ADMIN_TOKEN_SECRET='une-cle-locale-longue-et-aleatoire'
   export KILLER_DB_PATH="$PWD/data/killer.db"
   dotnet run --project backend/Killer.Api --urls http://localhost:5080
   ```

2. Dans un second terminal :

   ```sh
   cd frontend
   npm ci
   npm run dev
   ```

3. Ouvrir l'adresse Vite affichée par npm (habituellement `http://localhost:5173`). Le serveur Vite relaie `/api` et `/health` à l'API sur le port 5080.

Les variables de `backend/Killer.Api/Properties/launchSettings.json` ne sont pas nécessaires ; les valeurs utiles se configurent par variables d'environnement.

## Tests et builds

À la racine du dépôt :

```sh
dotnet test backend/Killer.Tests/Killer.Tests.csproj
cd frontend
npm ci
npm run build
```

Les tests d'intégration couvrent le cycle de cibles et les défis distincts, le transfert d'une mission, le refus d'un doublon, le gagnant, la persistance après redémarrage du serveur, l'absence des missions dans l'état public, le cache et l'accès administrateur.

## Déployer sur Render

Le dépôt inclut `Dockerfile` et `render.yaml` (Blueprint). Le Blueprint crée un service Docker `starter` à Francfort, un volume persistant de 1 Go monté sur `/var/data`, et un health check sur `/health`. Le volume est nécessaire : sans stockage persistant, la base SQLite d'un conteneur peut disparaître lors d'un redéploiement ou redémarrage. Render réserve les disques persistants aux services payants.

1. Poussez le dépôt sur GitHub/GitLab et choisissez **New + → Blueprint** dans Render.
2. Sélectionnez le dépôt et laissez Render lire `render.yaml`.
3. Fournissez `ADMIN_PIN` lorsque Render le demande. Choisissez un PIN privé, et non le PIN d'exemple `2027`. `ADMIN_TOKEN_SECRET` est généré par Render.
4. Confirmez la création du service et du disque. Attendez le premier build puis ouvrez l'URL HTTPS publique fournie par Render.
5. Vérifiez `https://<votre-service>.onrender.com/health` : le résultat attendu est `{"status":"healthy"}`.
6. Ouvrez **Administration** sur le téléphone et vérifiez le PIN avant la soirée.

Pour créer le service manuellement, choisissez **Docker**, utilisez `Dockerfile` à la racine du dépôt comme Dockerfile et contexte, et configurez les mêmes variables. Montez un disque persistant sous `/var/data`, définissez `KILLER_DB_PATH=/var/data/killer.db`, configurez le port HTTP `10000` et le health check `/health`.

## API principale

- `GET /api/game/status` : état non secret des huit joueurs.
- `POST /api/game/start` : lancer la première partie ou recommencer après une victoire ; renvoie `409` si une partie est déjà en cours.
- `GET /api/game/mission/{playerId}` : mission du joueur demandé seulement (`Cache-Control: no-store`).
- `POST /api/game/eliminations` : `{ "killerPlayerId": 1, "eliminatedPlayerId": 2 }` ; le serveur vérifie que le second est bien la cible du premier.
- `POST /api/admin/unlock` : `{ "pin": "…" }`, renvoie un jeton Bearer temporaire.
- `POST /api/admin/undo`, `POST /api/admin/reset`, `POST /api/admin/start` : actions nécessitant ce jeton ; l'administration peut aussi remplacer une partie active.
- `GET /health` : disponibilité de l'application et de SQLite.

Aucune route d'état public ou d'administration ne renvoie de cible ni de défi. Les réponses API et les noms de joueurs restent en français.
