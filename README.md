# Bodycam FPS

## [⬇️ Télécharger le launcher](https://github.com/maildeilyess2-sudo/bodycam-fps/releases/latest/download/BodycamLauncher.exe)

Pour Windows.

1. Clique sur le lien ci-dessus.
2. Ouvre `BodycamLauncher.exe`.
3. Clique sur **Télécharger**, puis sur **Jouer**.

Si Windows affiche « Windows a protégé votre ordinateur » : clique sur **Informations complémentaires**, puis **Exécuter quand même**.

Le launcher propose les mises à jour tout seul.

## Le code du launcher

Tu te méfies ? Le code est dans le dossier [launcher](launcher), surtout [Launcher.cs](launcher/Launcher.cs).

Le launcher lit `version.json` sur cette page, télécharge le jeu dans `%LOCALAPPDATA%\BodycamFPS`, vérifie le fichier, puis le lance.

Tu peux aussi le fabriquer toi-même à partir du code, avec PowerShell, depuis le dossier `launcher` :

    powershell -ExecutionPolicy Bypass -File .\build.ps1 -Depot maildeilyess2-sudo/bodycam-fps
