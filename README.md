<p align="center"><img src="assets/logo.png" alt="" width="96"></p>

<h1 align="center">PC Tiptop</h1>

<p align="center">
Votre PC est-il à jour ? PC Tiptop vérifie Windows, les pilotes et les applications,<br>
puis installe ce qui manque en un clic. Gratuit, sans publicité, en français et en anglais.
</p>

<p align="center">
<a href="https://github.com/Zyonnn13/scan-pilote/releases/latest"><b>Télécharger</b></a> ·
<a href="https://github.com/Zyonnn13/scan-pilote/issues/new/choose">Signaler un problème</a> ·
<a href="CONTRIBUTING.md">Participer</a>
</p>

| Le résultat | Avant d'installer |
|---|---|
| ![Résultat de l'analyse : 27 mises à jour à faire](captures/app-resultat.png) | ![Choix du point de restauration](captures/app-avant-installer.png) |
| **L'installation** | **C'est fini** |
| ![Installation en cours, avec le pourcentage](captures/app-installation.png) | ![Bilan des mises à jour](captures/app-termine.png) |

## Installer

Il faut Windows 10 ou 11, rien d'autre.

1. Téléchargez `PCTiptop.exe` sur la [page des versions](https://github.com/Zyonnn13/scan-pilote/releases/latest) et ouvrez-le.
2. Windows affiche « Windows a protégé votre ordinateur », car l'app n'a pas de certificat d'éditeur : cliquez sur **Informations complémentaires**, puis **Exécuter quand même**.
3. Suivez l'installateur, puis cliquez sur **Vérifier mon PC**.

## Ce que l'app fait

- **Windows et pilotes** : les mises à jour officielles, par Windows Update.
- **Applications** (Chrome, Discord, VLC…) : par winget, l'outil de Microsoft.
- **Bilan de santé** : antivirus, pare-feu, disques, sauvegarde, batterie, passage à Windows 11.
- **Démarrage** : couper en un clic les programmes qui se lancent avec le PC, sans rien supprimer.
- **Prudence** : point de restauration avant d'installer, aucune installation coupée en route, pas de redémarrage surprise.
- **Chaque semaine** : un rappel, ou l'installation toute seule si vous le voulez.

## Sécurité et vie privée

- L'analyse se fait sans droits administrateur ; Windows ne les demande que pour installer.
- Rien n'est collecté : pas de compte, pas de statistiques. L'app contacte seulement Microsoft, les éditeurs de vos applis, NVIDIA ou AMD (pilote graphique) et GitHub (nouvelle version).
- Les nouvelles versions de l'app ne s'installent que si elles sont signées avec la clé de l'auteur.
- **Politique de signature du code (Code signing policy)** : l'app n'a pas encore de certificat d'éditeur. Auteur, relecteur et responsable des versions : [Zyonnn13](https://github.com/Zyonnn13).
- Si votre antivirus bloque l'app, ne le désactivez pas : [signalez-le](https://github.com/Zyonnn13/scan-pilote/issues/new/choose).
- Une faille ? Voir [SECURITY.md](SECURITY.md).

## Compiler soi-même

Rien à installer, le compilateur C# fait partie de Windows :

```powershell
.\build.ps1
.\test.ps1
.\dist\PCTiptop.exe --demo
```

`--demo` montre tous les écrans sans rien installer. Le détail du fonctionnement et du code est dans [LISEZMOI.md](LISEZMOI.md).

## In English

PC Tiptop checks whether a Windows 10/11 PC is up to date (Windows, drivers, apps) and installs what's missing in one click. Free, no ads, no telemetry; it runs in English when Windows isn't in French. Issues and pull requests in English are welcome.

## Licence

Copyright © 2026 Zyonnn13. PC Tiptop est un logiciel libre, sous [licence GNU GPL v3](LICENSE) : vous pouvez l'utiliser, le modifier et le partager, à condition de garder le nom de l'auteur et de publier vos modifications sous la même licence. Il est fourni sans garantie.
