# Pendu 3D — Multijoueur

Jeu du pendu en 3D, en réseau, écrit en C# (.NET 10).
Tous les joueurs connectés devinent **le même mot en même temps** et se disputent les points.

- **Client** : WPF, vraie 3D accélérée par la carte graphique (`Viewport3D`), interface sombre.
- **Serveur** : TCP, messages JSON (une ligne par message). Il tourne en console, ou directement dans le client avec le bouton « Héberger ».

## Jouer

Il faut le [SDK .NET 10](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/Pendu3D.Client -c Release
```

Sur l'écran de connexion :

- **Héberger une partie sur ce PC** : lance le serveur et te connecte. L'adresse à donner à tes amis s'affiche à droite pendant la partie.
- **Rejoindre la partie** : entre l'adresse IP de celui qui héberge (port `5555` par défaut).

Le pseudo et le dernier serveur sont retenus pour la prochaine fois.
Au premier hébergement, Windows peut demander d'autoriser le programme dans le pare-feu : c'est nécessaire pour que les autres PC puissent se connecter.

### Serveur dédié (optionnel)

```powershell
dotnet run --project src/Pendu3D.Server -c Release -- 5555
```

### Raccourcis en ligne de commande

```powershell
Pendu3D.exe --name Léa --join 192.168.1.20:5555
Pendu3D.exe --name Anthony --host
```

## Règles

| Action | Points |
|---|---|
| Lettre juste | +10 par occurrence |
| Compléter le mot | +25 de bonus |
| Lettre fausse | −5 et une erreur |
| Proposer le mot entier : juste | +10 par lettre encore cachée, +25 |
| Proposer le mot entier : faux | −10 et une erreur |

6 erreurs et c'est le pendu. Une nouvelle manche démarre automatiquement après 6 secondes.

## Commandes

- **A–Z** au clavier ou clic sur les touches : proposer une lettre
- **Glisser** : tourner la vue 3D, **molette** : zoomer
- **Échap** dans un champ de texte : revenir au jeu

## Structure

```
src/
  Pendu3D.Shared/   protocole, serveur de jeu, liste de mots
  Pendu3D.Server/   serveur console
  Pendu3D.Client/   client WPF (connexion, scène 3D, interface)
```
