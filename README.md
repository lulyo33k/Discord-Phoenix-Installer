# Discord Phoenix Installer

Installateur Windows (C# / .NET 8, WinForms) : télécharge le ZIP, l'extrait en sécurité,
installe dans `%LOCALAPPDATA%\Programs\Discord Phoenix`, crée les raccourcis et lance
`DiscordDevelopment.exe` automatiquement.

## 1. Configurer l'URL (obligatoire)
Aucune URL n'est fournie. Renseignez-la :
- soit dans `installer.config.json` (copié à côté de l'EXE) :
  ```json
  { "DownloadUrl": "https://VOTRE-SOURCE-OFFICIELLE/DiscordPhoenix.zip", "Sha256": "empreinte_sha256_64_hex" }
  ```
- soit dans `InstallerConfig.cs` (`DefaultDownloadUrl`, `DefaultSha256`).

L'URL doit être en HTTPS. Si `Sha256` est renseigné, l'archive est rejetée si l'empreinte diffère.

## 2. Prérequis de compilation
SDK .NET 8 (ou supérieur), sous Windows : https://dotnet.microsoft.com/download

## 3. Compilation
Depuis le dossier du projet :

    dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true

Résultat :

    bin\Release\net8.0-windows\win-x64\publish\DiscordPhoenixInstaller.exe

Copiez `installer.config.json` (présent dans le même dossier `publish`) à côté de l'EXE si vous l'utilisez.

## 4. Procédure de test
1. Sans URL configurée : l'EXE s'ouvre, affiche l'erreur de configuration, le bouton Installer est grisé.
2. Avec URL + SHA-256 valides : cliquer Installer → progression, « Installation terminée ! », Discord Phoenix démarre.
3. Vérifier : `%LOCALAPPDATA%\Programs\Discord Phoenix\DiscordDevelopment.exe` existe.
4. Vérifier le raccourci « Discord Phoenix » dans le menu Démarrer (et sur le Bureau si coché), puis après redémarrage de Windows.
5. SHA-256 volontairement faux : l'installation doit être refusée avec un message clair.
6. Réseau coupé en cours de téléchargement : 3 tentatives puis message d'erreur.
7. Relancer l'installateur pendant que Discord Phoenix tourne : il est fermé proprement, les fichiers sont remplacés, les autres fichiers du dossier sont conservés.
8. ZIP contenant `..\` dans un nom d'entrée : refusé (protection Zip Slip).
9. Tester sur Windows 10 et 11 x64 sans .NET installé.

## Notes
- Aucun droit administrateur, aucune console, aucun PowerShell/BAT, aucune modification système.
- Aucun fichier du ZIP n'est exécuté, sauf `DiscordDevelopment.exe` une fois installé et vérifié.
- Windows SmartScreen peut avertir pour un EXE non signé : signer l'EXE (Authenticode) évite cela.
