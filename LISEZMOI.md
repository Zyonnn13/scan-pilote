<img src="assets/logo.png" alt="" width="96">

# PC Tiptop

Petite app Windows qui vérifie si un PC est à jour (Windows, pilotes, applications) et installe ce qui manque en un clic.

> L'app s'appelait « Scan Pilotes » jusqu'à la 1.8. Seul le nom visible a changé : le dossier d'installation, le registre, les tâches planifiées et le journal gardent l'ancien nom, pour que les personnes qui l'ont déjà ne perdent rien.

## Le fichier à envoyer

**`dist\PCTiptop.exe`** (environ 1,2 Mo, créé par `.\build.ps1`). C'est le seul fichier nécessaire : il contient l'installateur et l'app, et marche sur n'importe quel Windows 10 ou 11 avec Internet.

**L'installateur.** Quand on ouvre le fichier reçu, un installateur en 3 étapes (Bienvenue → Installation → Terminé) installe l'app pour le compte de l'utilisateur, sans autorisation administrateur :
- l'app est copiée dans `%LOCALAPPDATA%\Programs\Scan Pilotes` ;
- raccourcis dans le menu Démarrer et (au choix) sur le Bureau ;
- entrée dans **Paramètres → Applications**, avec un vrai bouton **Désinstaller** qui retire tout (fichiers, raccourcis, rappel, réglages, journal).

Si on rouvre le fichier reçu alors que l'app est déjà installée : l'installateur propose **Mettre à jour** si le fichier est différent, sinon il ouvre simplement l'app installée. Le lien « Utiliser sans installer » lance l'app sans rien installer.

Tu peux l'envoyer par Discord, clé USB, Google Drive… Si Discord ou Gmail bloque le `.exe`, mets-le dans un `.zip`.

**Avant de l'envoyer, vérifie-le sur [VirusTotal](https://www.virustotal.com)** : glisse l'exe sur la page. L'app n'est pas signée par un éditeur reconnu, ce qui peut faire réagir certains antivirus. Si un antivirus connu le signale, préviens ton ami qu'il s'agit d'un faux positif.

Dans l'app, la barre de gauche montre toujours l'étape en cours (Vérification → Bilan → Réparation → Terminé), et le lien **« Comment ça marche ? »** ouvre un petit tutoriel illustré en 6 étapes (« Suivant », « Précédent », « Passer »).

**Tutoriel en images** : envoie aussi `tutoriel\tutoriel-complet.png` (tout sur une image), ou les images `tutoriel\etape-1.png` à `etape-9.png` une par une. Elles se redessinent avec `.\tools\tutorial\tutoriel.ps1`, qui refait aussi les dessins de l'app (`assets\tuto`, à recompiler ensuite).

## Ce que ton ami doit faire

1. Double-cliquer sur `PCTiptop.exe`.
2. **Au premier lancement**, Windows affiche « Windows a protégé votre ordinateur » (l'app n'est pas signée, c'est normal) :
   cliquer sur **Informations complémentaires**, puis **Exécuter quand même**.
3. Cliquer sur **Installer**, puis **Ouvrir PC Tiptop**. Ensuite, l'app se trouve dans le menu Démarrer et sur le Bureau.
4. Cliquer sur **Vérifier mon PC**, attendre 1 à 3 minutes (l'analyse ne demande aucune autorisation).
5. Cliquer sur **Tout mettre à jour**, puis **Installer**. Windows demande « Voulez-vous autoriser cette application à apporter des modifications ? » → **Oui**.
   La fenêtre se rouvre aussitôt avec les droits nécessaires et l'installation démarre, sans refaire l'analyse.
6. Redémarrer si l'app le demande.

Après la première installation, **le rappel hebdomadaire s'active tout seul** : chaque samedi midi par défaut (jour et heure réglables dans **Paramètres**), ou dès que le PC est allumé, l'app vérifie en silence et affiche une notification seulement s'il y a des mises à jour. Un clic sur la notification ouvre l'app. Ça se désactive avec la case « Me prévenir chaque semaine… » ou dans **Voir le détail**. L'app s'ajoute aussi au menu Démarrer.

S'il a un souci, il peut cliquer sur **Voir le détail → Enregistrer un rapport sur le Bureau** et t'envoyer le fichier `.txt` (il contient la fin du journal).

## Ce que l'app vérifie

| Quoi | Comment | Installation |
|---|---|---|
| Mises à jour Windows (sécurité, Defender…) | Windows Update | Automatique, avec le pourcentage |
| Pilotes proposés par les fabricants | Windows Update | Automatique |
| Applications (Chrome, Discord, Steam…) | winget | Automatique (et nouvel essai sans droits admin pour les applis installées « pour moi seul ») |
| Outil winget absent (vieux Windows 10) | — | Bouton « Installer l’outil » : réactivation, sinon téléchargement chez Microsoft, sinon page du Microsoft Store |
| Pilote de carte graphique NVIDIA | dernière version sur le site de NVIDIA (sinon : âge du pilote) | Lien vers le site officiel |
| Pilote de carte graphique AMD | version d'AMD Software comparée à celle du site d'AMD (sinon : âge du pilote) | Lien vers le site officiel |
| Pilote de carte graphique Intel | âge du pilote installé (le site d'Intel refuse les requêtes automatiques) | Lien vers le site officiel |
| Périphériques sans pilote ou en erreur | Gestionnaire de périphériques | Lien de recherche |
| Applications du Microsoft Store | — | À la fin de chaque installation, l'app demande au Store de les mettre à jour (il le fait en arrière-plan) |
| Sécurité : antivirus actif et à jour, pare-feu, mises à jour automatiques de Windows | Centre de sécurité de Windows, registre | Tuile « Sécurité » + bouton qui ouvre le bon réglage |
| Redémarrage en attente, Windows 10 | registre, version de Windows | Bouton dédié |
| Disque presque plein | espace libre | Bouton « Nettoyer » : vide les fichiers temporaires, puis ouvre le Nettoyage de disque de Windows (ni corbeille ni Téléchargements touchés) |
| Santé des disques | état signalé par Windows (sans droits admin) | Si un disque faiblit : « sauvegarde tes fichiers » en priorité |
| Sauvegarde des fichiers | Bureau, Documents et Images dans OneDrive ou non | Bouton vers la sauvegarde de Windows (conseil désactivable) |
| Programmes au démarrage | clés Run et dossiers Démarrage, sans ceux désactivés | À partir de 10 : bouton vers les applis de démarrage (conseil désactivable) |
| BIOS et pilotes du fabricant | marque du PC | Lien vers l'outil officiel (Lenovo Vantage, MyASUS, HP Support Assistant, Dell SupportAssist, Acer, MSI) dans « Voir le détail » |

**Pendant l'installation**, l'app empêche le PC de redémarrer : elle annule les redémarrages programmés par un installateur et refuse ceux demandés à Windows (qui affiche « Installation des mises à jour en cours »). À la fin, si un redémarrage est nécessaire, elle prévient que Windows peut redémarrer tout seul plus tard.

**Bouton « Mettre en pause »** pendant l'installation : la mise à jour en cours se termine d'abord (la couper au milieu pourrait casser l'appli), puis plus rien ne s'installe jusqu'à **« Reprendre »**. En pause, on peut fermer la fenêtre sans risque.

**Applis désinstallées par une mise à jour** : certaines mises à jour (VirtualBox…) désinstallent l'ancienne version avant d'installer la nouvelle. L'app vérifie donc après chaque mise à jour que l'appli est toujours là ; sinon elle la réinstalle tout de suite. Si ça échoue aussi, l'appli est proposée à la réinstallation à chaque analyse jusqu'à ce qu'elle soit revenue. Une installation trop longue (plus de 45 min) n'est plus jamais coupée.

**Bouton « Réessayer »** sur l'écran de fin pour les échecs. Si une appli était ouverte, l'app demande la permission de la fermer, puis réessaie. Les applis que winget ne pourra jamais mettre à jour (« se met à jour elle-même », installateur incompatible, introuvable) ne sont plus retentées à chaque fois : à l'analyse suivante, elles passent dans **« À faire toi-même »** avec l'explication et un bouton « Ne plus me le rappeler ».

**Batterie** : sur un portable débranché à moins de 40 %, l'app conseille de brancher le chargeur avant d'installer ; sous 15 %, elle s'arrête entre deux mises à jour. Le mode « tout seul » n'installe rien sur batterie faible (simple rappel), et ne touche pas aux applis ouvertes (elles seront mises à jour la fois suivante).

**Historique** : « Voir le détail » liste les mises à jour installées (fichier `%LOCALAPPDATA%\ScanPilotes\historique.txt`).

**Paramètres** (lien en bas à gauche) : rappel hebdomadaire, mode « tout seul », point de restauration et applis du Store pendant l'installation, conseils sauvegarde et démarrage, apparence (comme Windows, clair ou sombre), couleur de Windows, mode jeu, icône près de l'horloge, jour et heure des vérifications, applis ignorées ou à mettre à jour soi-même, recherche d'une nouvelle version, historique, journal et désinstallation.

**Depuis la 1.6** :
- **Note de santé du PC** sur 100 (anneau vert, orange ou rouge) : la sécurité compte le plus, puis Windows, les pilotes, les choses à faire (disque, sauvegarde, redémarrage) et les applis. L'écran de fin montre ce qu'elle a gagné.
- **Accueil** : carte « état du PC » (note, nom du PC, dernière vérification, ce qui reste à faire) et les 4 tuiles de la dernière analyse.
- **Vraies icônes des applis** dans les listes, lues dans les programmes installés (sans Internet).
- **Tuiles cliquables** sur le résultat : ouvrent la liste correspondante dans le détail.
- **Icônes des étapes** dans la barre de gauche et nom du PC en bas ; **fondus** entre les écrans (coupés si Windows coupe les animations).
- **Couleur d'accentuation de Windows** pour les boutons et les liens, seulement si elle reste lisible (désactivable dans Paramètres → Apparence).
- **Icône près de l'horloge** (`--icone`, lancée avec Windows quand l'app est installée) : verte si tout est à jour, orange s'il y a quelque chose à faire, grise si jamais vérifié ; un clic ouvre l'app. Désactivable dans Paramètres ou par clic droit.
- **Mode jeu** : pendant un jeu, une vidéo ou une présentation en plein écran, le mode « tout seul » attend avant d'installer et le rappel attend avant de notifier (2 h au plus).
- **Quoi de neuf** sur l'accueil après une mise à jour de l'app, et le **bilan du mois** (« Ce mois-ci, PC Tiptop a installé 14 mises à jour »).
- L'icône près de l'horloge lance **une vérification discrète par jour** (`--verifier`, sans fenêtre ni notification) pour que sa couleur reste juste.
- **Mises à jour de Windows qui échouent à chaque fois** : après 2 échecs, l'app ne les retente plus et propose « Ouvrir Windows Update ».
- **Envoyer le rapport par e-mail** (Voir le détail) : le rapport est copié et un nouvel e-mail s'ouvre, il suffit de le coller.
- Les tuiles s'utilisent aussi au clavier (Tab, flèches, Entrée). Le mode démo écrit dans un journal à part (`journal-demo.txt`).

**Sécurité** :
- l'analyse se fait sans droits administrateur ; ils ne sont demandés (par Windows) que pour installer ;
- tout ce qui arrive dans une commande lancée en administrateur est vérifié : les identifiants winget doivent avoir la forme d'un vrai identifiant, les noms d'applis ne peuvent contenir ni guillemets ni caractères spéciaux, et les liens transmis à la fenêtre administrateur doivent être des liens web ou des réglages de Windows (rien de tout ça ne peut être détourné en commande, même si un programme modifiait le registre ou le fichier transmis) ;
- les liens s'ouvrent sans les droits administrateur ;
- une mise à jour de l'app n'est installée que si elle est signée avec la clé de l'auteur **et** plus récente que la version installée (pas de retour à une vieille version) ;
- le mode « tout seul » lance une copie protégée dans `Program Files` et la tâche planifiée ne peut plus le couper en pleine installation (8 h au plus, attentes pour les jeux raccourcies).
- À faire soi-même : garder une copie de la clé privée (`%APPDATA%\ScanPilotes-signature\cle-privee.xml`) hors du PC, et activer la double authentification sur GitHub.

**Pour des inconnus** (en préparation de la diffusion à tout le monde) :
- **PC d'entreprise ou d'école** : si le PC est rattaché à un domaine, à un compte de travail (Microsoft Entra) ou si Windows Update passe par un serveur de l'organisation (WSUS), l'app analyse seulement et n'installe rien (ni à la main, ni en mode « tout seul »). Le lien « C'est mon PC personnel » (avec confirmation, réversible dans Paramètres) lève ce blocage.
- **Compte sans droits administrateur** : l'app prévient qu'il faut le mot de passe de la personne qui gère le PC, et propose de réessayer si Windows a été refusé.
- **Antivirus ou réglage qui bloque une installation** : message clair au lieu d'un code d'erreur.
- **En français ou en anglais** : l'app suit la langue de Windows (français si Windows est en français, anglais sinon), réglable dans Paramètres → Langue. Tous les textes français sont au « vous ». Le tutoriel a aussi ses dessins en anglais (`assets\tuto\tuto-en-N.png`, images à envoyer dans `tutoriel\en\`).
- **Signaler un problème** (Paramètres, Voir le détail, écran de fin en cas d'échec) : la personne voit tout le rapport, sans son nom d'utilisateur, le nom du PC ni les adresses e-mail, puis l'ouvre en ticket GitHub (copié-collé), l'enregistre ou l'envoie par e-mail. Rien n'est envoyé tout seul.

**Mode démo** : `PCTiptop.exe --demo` montre une fausse analyse et de fausses installations (pause, échecs, « Réessayer », historique) sans rien analyser ni installer. Pratique pour tester les écrans.

**Écran « Avant d'installer »** (après « Tout mettre à jour ») : taille et durée estimées, place sur le disque, et deux cases. **Créer un point de restauration** (cochée selon Paramètres ; Windows n'en crée qu'un par 24 h, le plus récent sert alors ; si la protection du système est désactivée, l'app explique comment l'activer) et **Éteindre le PC à la fin** (compte à rebours de 60 s, annulable). Le mode « tout seul » suit le réglage de Paramètres.

**Pendant l'installation**, la jauge suit le vrai pourcentage et s'affiche aussi sur l'icône de la barre des tâches. Sans aucun avancement pendant 30 min, l'app propose de passer à la mise à jour suivante, sans couper celle en cours.

**« Quelque chose ne va plus ? »** (Paramètres et écran de fin) : donne la date du dernier point de restauration et ouvre la **Restauration du système** de Windows.

**Choisir ce qu'on installe** : sur l'écran de résultat, « Choisir » affiche une case par mise à jour (toutes cochées par défaut). « Ne plus proposer » cache une appli pour les prochaines fois ; on la fait revenir dans **Voir le détail → Applis ignorées → Réafficher**.

**Mode « tout seul »** (Paramètres → *Installer tout seul chaque semaine* → Activer, Windows demande l'accord une fois) : chaque semaine au jour et à l'heure choisis (samedi midi par défaut), l'app installe tout sans rien demander (point de restauration compris) et affiche un bilan. Par sécurité, la tâche lance une copie placée dans `Program Files` (modifiable seulement par un administrateur), qui ne se met à jour qu'avec une version signée venant de GitHub.

Chaque vérification a un temps maximum (8 min pour Windows Update) : passé ce délai, elle est notée « Non vérifié » au lieu de bloquer l'écran.

**Le bilan (2.0)** : l'écran de résultat donne la note, puis « À régler » (un bouton par point) et « Tout va bien » (seulement ce qui a vraiment été vérifié).
- **Programmes au démarrage** (`StartupApps.cs`) : des interrupteurs, comme le Gestionnaire des tâches (clé `StartupApproved`). Rien n'est supprimé. Windows, l'antivirus, les pilotes et l'anti-triche ne sont pas montrés. Les programmes déclarés pour tout le PC demandent l'accord de Windows, une seule fois pour tous.
- **Batterie** (`BatteryScanner.cs`) : capacité restante lue dans le rapport de Windows (`powercfg /batteryreport`). Signalée sous 70 %, sans enlever de points.
- **Windows 11** (`Windows11Scanner.cs`, seulement sur Windows 10) : la réponse est celle de Windows lui-même. S'il n'a pas encore répondu, l'app ne devine pas et renvoie vers l'outil de Microsoft.

**Ce que l'app retient d'une fois sur l'autre** (`AppMemory.cs`, effacé à la désinstallation) : les applis que winget propose alors qu'elles sont à jour, celles qui ont échoué 2 fois sur la même version (plus cochées d'office) et la taille des téléchargements. Une nouvelle version remet tout à zéro. Avant chaque mise à jour, l'app vérifie la place sur le disque ; après un échec, elle supprime le fichier laissé par winget.

## Journal

Tout est noté dans `%LOCALAPPDATA%\ScanPilotes\journal.txt` (analyses, installations avec leurs codes d'erreur, erreurs). Il s'ouvre depuis **Voir le détail → Journal**.

## Mises à jour de l'app (GitHub)

L'app vérifie toute seule s'il existe une nouvelle version sur le dépôt **[Zyonnn13/scan-pilote](https://github.com/Zyonnn13/scan-pilote)** et propose de l'installer. À chaque pull request, GitHub compile l'app et lance les tests (`.github/workflows/build.yml`).

Si tu changes un jour de dépôt :

1. Crée le nouveau dépôt GitHub et envoie-y ce projet.
2. Dans `src\Services\AppUpdate.cs`, mets le nom du dépôt : `GitHubRepo = "ton-pseudo/scan-pilotes";`.
3. Pour chaque nouvelle version :
   - augmente le numéro dans `src\AssemblyInfo.cs` (`AssemblyVersion` et `AssemblyFileVersion`, par exemple `1.3.0.0`) ;
   - lance `.\tools\publish.ps1` : il compile et **signe** l'exe ;
   - sur GitHub, crée une **release** nommée `v1.3.0` avec **les deux fichiers** `dist\PCTiptop.exe` et `dist\PCTiptop.exe.sig`.

Au lancement suivant, ton ami voit « Une nouvelle version de PC Tiptop est disponible » sur l'accueil.

**Signature.** L'app n'installe une nouvelle version que si sa signature correspond à la clé publique qu'elle contient (`src\Services\ReleaseKey.cs`). Même quelqu'un qui piraterait ton compte GitHub ne pourrait pas faire installer un autre programme chez ton ami. La clé privée qui signe est sur ce PC, dans `%APPDATA%\ScanPilotes-signature\cle-privee.xml` :
- **fais-en une copie de secours** (clé USB, gestionnaire de mots de passe) : sans elle, les versions suivantes ne pourront plus s'installer automatiquement ;
- ne la mets jamais sur GitHub et ne l'envoie à personne.

## Compiler, tester, prévisualiser

Rien à installer : le compilateur C# fait partie de Windows.

```powershell
.\build.ps1
```

```powershell
.\test.ps1
```

```powershell
.\tools\ui-preview\preview.ps1 detail dark
```

- `build.ps1` crée `dist\PCTiptop.exe` (l'icône `assets\app.ico` est générée par `tools\make-icon.ps1` si elle manque). Le logo est dessiné une seule fois, dans `Icons.AppIcon` (`src\Ui\Theme.cs`) : après l'avoir changé, relancer `tools\make-icon.ps1` (icône et `assets\logo.png`) puis `tools\tutorial\tutoriel.ps1`.
- `test.ps1` lance les tests automatiques (lecture du tableau de winget, versions NVIDIA, identifiants matériels, rappel, numéros de version…).
- `preview.ps1` affiche un écran avec de fausses données : `home`, `b` (choses à faire), `c` (tout à jour), `d` (non vérifié), `install`, `done`, `detail`, et `dark` pour le mode sombre, `contraste` pour le contraste élevé, `texte150` pour le texte agrandi à 150 %.

## Options de lancement

| Option | Effet |
|---|---|
| `--rapport [fichier]` | Analyse sans fenêtre et écrit un rapport texte (ne demande pas les droits admin, n'installe rien) |
| `--rappel` | Ce que lance la tâche planifiée : analyse en silence, notification s'il y a des mises à jour |
| `--installer "filtres" fichier` | Test : installe seulement les éléments dont l'ID winget ou le titre contient un des filtres (séparés par `;`) |
| `--analyser` | Lance l'analyse dès l'ouverture |
| `--portable` | Utilise le fichier lancé sans proposer de l'installer (pratique pour tester une nouvelle version) |
| `--desinstaller` | Désinstalle l'app (ce que lance le bouton « Désinstaller » de Windows) ; `--silencieux` sans aucune question |
| `--sans-lancement` | N'affiche pas l'écran de lancement bleu (environ 1 seconde ; un clic ou une touche le passe) |
| `--clair` / `--sombre` | Force le mode clair ou sombre (par défaut, l'app suit le thème de Windows) |
| `--icone` | Icône près de l'horloge (lancée avec Windows) |
| `--verifier` | Analyse sans fenêtre ni notification (lancée une fois par jour par l'icône) |
| `--demo` | Fausse analyse et fausses installations, pour tester les écrans |
| `--demo --pc-gere` | Mode démo sur un faux PC d'entreprise (écrans « analyse seulement ») |
| `--anglais` / `--francais` | Force la langue (par défaut : réglage de Paramètres → Langue, sinon la langue de Windows) |

## Design

Les couleurs, polices et icônes viennent de la maquette faite avec Claude Design (canvas « Scan Pilotes »). La mise en page est celle d'un assistant d'installation : fenêtre large, barre des étapes à gauche, contenu à droite, boutons en bas à droite. Elle est utilisable au clavier (Tab, Entrée, Espace), lisible par un lecteur d'écran, et reste nette quand on déplace la fenêtre sur un écran plus ou moins agrandi.

Accessibilité :
- tous les textes ont un contraste d'au moins 4,5:1 avec leur fond (clair et sombre), et un état n'est jamais indiqué par la couleur seule (coche, croix, point d'exclamation + texte) ;
- les **thèmes à contraste élevé** de Windows sont suivis : l'app prend leurs couleurs ;
- le réglage **Taille du texte** de Windows (Paramètres → Accessibilité) agrandit toute l'interface, sans dépasser de l'écran. Les captures sont dans `captures\`.

## Organisation du code

```
src/
├── Program.cs                    démarrage, relance en administrateur pour installer, modes --rapport / --rappel / --installer
├── UpdateItem.cs                 le format commun d'un résultat
├── Report.cs                     le rapport texte
├── Scanners/
│   ├── ScanEngine.cs             lance les 3 étapes en parallèle, avec un temps maximum chacune
│   ├── SystemScanner.cs          modèle du PC, Windows, redémarrage en attente, disque, BIOS
│   ├── WindowsUpdateScanner.cs   mises à jour Windows + pilotes (API Windows Update)
│   ├── WingetScanner.cs          applications (winget)
│   ├── GpuScanner.cs             carte graphique + dernière version NVIDIA / AMD
│   ├── DeviceScanner.cs          périphériques en erreur
│   ├── SecurityScanner.cs        antivirus, pare-feu, mises à jour automatiques
│   ├── HealthScanner.cs          santé des disques, sauvegarde, programmes au démarrage
│   ├── BatteryScanner.cs         usure de la batterie
│   └── Windows11Scanner.cs       compatibilité avec Windows 11
├── Installers/
│   ├── InstallEngine.cs          installe un par un et suit l'avancement
│   ├── WindowsUpdateInstaller.cs téléchargement / installation avec pourcentage
│   ├── WingetInstaller.cs        winget, avec nouvel essai sans droits admin
│   └── SafetySteps.cs            point de restauration, applis du Microsoft Store
├── Services/
│   ├── Log.cs                    journal
│   ├── Reminder.cs               rappel hebdomadaire (tâche planifiée) et raccourci du menu Démarrer
│   ├── AppUpdate.cs              mise à jour de l'app depuis GitHub (avec vérification de la signature)
│   ├── ReleaseKey.cs             clé publique de signature (créée par tools\publish.ps1)
│   ├── InstallJob.cs             transmet l'analyse à l'app relancée en administrateur
│   ├── WingetSetup.cs            installe winget s'il manque
│   ├── Installation.cs           installation / mise à jour / désinstallation de l'app sur le PC
│   ├── AutoMode.cs               mode « tout seul » du samedi
│   ├── IgnoredApps.cs            applis « ne plus proposer »
│   ├── DiskCleanup.cs            bouton « Nettoyer »
│   ├── Unelevated.cs             lancer un programme sans les droits administrateur
│   ├── Web.cs                    requêtes web (TLS 1.2)
│   ├── Settings.cs               réglages de l'écran « Paramètres »
│   ├── PcState.cs                état du PC à la dernière vérification et note de santé
│   ├── History.cs                historique des mises à jour installées
│   ├── LostApps.cs / ManualApps.cs  applis à réinstaller / à mettre à jour soi-même
│   ├── WindowsFailures.cs        mises à jour de Windows qui échouent à répétition
│   ├── RunningApps.cs            retrouver et fermer une appli ouverte
│   ├── GameMode.cs               attente pendant un jeu en plein écran
│   ├── Power.cs                  batterie
│   ├── WhatsNew.cs               « Quoi de neuf »
│   ├── ManagedPc.cs              PC géré par une entreprise ou une école
│   ├── Lang.cs / Lang.En.cs      langue (L.T("texte français")) et traductions anglaises
│   ├── InstallPlan.cs            estimation avant d'installer (taille, durée, place sur le disque)
│   ├── AppMemory.cs              fausses mises à jour, échecs répétés, tailles connues
│   ├── AppSizes.cs               vraie taille des applis à télécharger
│   ├── StartupApps.cs            programmes au démarrage : liste, couper, remettre
│   ├── RestoreHelp.cs            protection du système et restauration de Windows
│   └── Demo.cs                   mode démo (--demo)
├── Wpf/                          la fenêtre principale (WPF, écrite en C# seulement, compilée par le csc de Windows)
│   ├── Theme.cs                  couleurs (reprises de Ui/Theme.cs), tailles du texte, styles des boutons et de la barre de défilement
│   ├── Parts.cs                  boutons, liens, cartes, lignes, tuiles, case à cocher, tutoriel
│   ├── Visuals.cs                animations, bandeau coloré, anneaux (note, avancement), coche avec confettis, barre des étapes
│   ├── Dialogs.cs                questions « Oui / Non » de Windows
│   ├── MainWindow.cs             la fenêtre (barre des étapes, écrans qui glissent, défilement)
│   └── MainWindow.*.cs           un fichier par écran : Accueil, Resultat, Avant, Sante, Detail, Installation, Parametres, Actions
└── Ui/
    ├── Theme.cs                  palette clair/sombre/contraste élevé, polices, icônes dessinées (aussi utilisées par la fenêtre WPF)
    ├── Controls.cs, Hero.cs      contrôles WinForms de l'installateur et de l'écran de lancement
    ├── Visuals.cs                icônes des applis (et contrôles WinForms)
    ├── TrayApp.cs                icône près de l'horloge (--icone) et vérification du jour (--verifier)
    ├── InstallerForm.cs          l'installateur (Bienvenue → Installation → Terminé)
    └── SplashForm.cs             l'écran de lancement bleu
tests/Tests.cs                    tests automatiques
docs/                             page web de téléchargement (GitHub Pages)
tools/ui-preview/                 aperçu des écrans avec de fausses données
tools/publish.ps1                 compile et signe une nouvelle version (avec tools/release/Sign.cs)
```

Chaque scanner renvoie une liste de `UpdateItem` ; l'interface affiche cette liste sans savoir d'où elle vient.
Pour ajouter une vérification, il suffit d'écrire un nouveau scanner et de l'appeler dans `ScanEngine.cs`.
