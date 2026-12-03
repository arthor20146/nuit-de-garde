# Nuit de Garde

Jeu d'horreur 3D façon « cinq nuits dans une pizzeria », fait avec Godot 4.
Tu es agent de sécurité de nuit chez **Bruno & Cie**. Survis de minuit à 6h face à Bruno, Lila, Cocotte et Roxie.

![Launcher](launcher/background.png)

## Jouer

Site officiel : **https://arthor20146.github.io/nuit-de-garde/**


1. Va dans **[Releases](../../releases)** et télécharge **`NuitDeGardeLauncher.exe`** (release « Launcher »).
2. Lance-le. Il télécharge le jeu, l'installe et le met à jour automatiquement.
3. Clique sur **JOUER**.

Le jeu s'installe dans `%LOCALAPPDATA%\NuitDeGarde\Jeu`. Windows 10/11, rien d'autre à installer.

> Windows peut afficher « Windows a protégé votre ordinateur » : clique sur **Informations complémentaires** puis **Exécuter quand même** (le .exe n'est pas signé).

## Publier une nouvelle version du jeu (pour le développeur)

1. Dans Godot : **Projet → Exporter → Windows Desktop** (avec « Embed PCK » coché).
2. Mets le dossier exporté dans un **.zip**.
3. Sur GitHub : **Releases → Draft a new release**
   - Tag : `v1.1`, `v1.2`... (doit commencer par **v**)
   - Écris les nouveautés dans la description (elles s'affichent dans le launcher).
   - Ajoute le **.zip** puis **Publish release**.
4. Au prochain démarrage, le launcher de chaque joueur propose **METTRE À JOUR**.

## Le launcher

Le code est dans [`launcher/`](launcher) (C# / Windows Forms, .NET Framework 4.8).
À chaque modification poussée sur `main`, GitHub Actions le compile et publie une release `launcher-v1.X` avec le `.exe`.

Il fait :
- vérification de la dernière version du jeu (releases dont le tag commence par `v`)
- téléchargement avec barre de progression et vitesse
- installation / mise à jour, puis lancement du jeu
- affichage des nouveautés (description de la release)
- mode hors ligne si internet n'est pas disponible
