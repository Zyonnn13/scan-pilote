# Scan Pilotes

Petite app Windows qui vérifie si un PC est à jour (Windows, pilotes, applications) et installe ce qui manque en un clic.

## Le fichier à envoyer

**`dist\ScanPilotes.exe`** (environ 130 Ko). C'est le seul fichier nécessaire : rien à installer, ça marche sur n'importe quel Windows 10 ou 11 avec Internet.

Tu peux l'envoyer par Discord, clé USB, Google Drive… Si Discord ou Gmail bloque le `.exe`, mets-le dans un `.zip`.

## Ce que ton ami doit faire

1. Double-cliquer sur `ScanPilotes.exe`.
2. **Au premier lancement**, Windows affiche « Windows a protégé votre ordinateur » (l'app n'est pas signée, c'est normal) :
   cliquer sur **Informations complémentaires**, puis **Exécuter quand même**.
3. Windows demande « Voulez-vous autoriser cette application à apporter des modifications ? » → **Oui**
   (nécessaire pour installer les mises à jour).
4. Cliquer sur **Analyser mon PC**, attendre 1 à 3 minutes.
5. Cliquer sur **Tout mettre à jour**, puis redémarrer si l'app le demande.

S'il a un souci, il peut cliquer sur **Voir le détail → Enregistrer un rapport sur le Bureau** et t'envoyer le fichier `.txt`.

## Ce que l'app vérifie

| Quoi | Comment | Installation |
|---|---|---|
| Mises à jour Windows (sécurité, Defender…) | Windows Update | Automatique |
| Pilotes proposés par les fabricants | Windows Update | Automatique |
| Applications (Chrome, Discord, Steam…) | winget | Automatique |
| Pilote de carte graphique NVIDIA / AMD / Intel | âge du pilote installé | Lien vers le site officiel |
| Périphériques sans pilote ou en erreur | Gestionnaire de périphériques | Lien de recherche |
| Redémarrage en attente, Windows 10 en fin de vie | registre / version de Windows | Bouton dédié |

## Recompiler l'exe

Rien à installer : le compilateur C# fait partie de Windows.

```powershell
.\build.ps1
```

L'exe est créé dans `dist\`. L'icône (`assets\app.ico`) est générée par `tools\make-icon.ps1` si elle n'existe pas.

## Options de lancement (pour tester)

| Option | Effet |
|---|---|
| `--rapport [fichier]` | Analyse sans fenêtre et écrit un rapport texte (ne demande pas les droits admin, n'installe rien) |
| `--sans-admin` | Ne demande pas l'autorisation administrateur au démarrage |
| `--analyser` | Lance l'analyse dès l'ouverture |
| `--clair` / `--sombre` | Force le mode clair ou sombre (par défaut, l'app suit le thème de Windows) |

## Design

L'interface suit la maquette faite avec Claude Design (canvas « Scan Pilotes ») : couleurs, tailles, espacements et icônes viennent de sa fiche de style. Les captures de l'app sont dans `captures\`.

## Organisation du code

```
src/
├── Program.cs                    démarrage, droits administrateur, mode --rapport
├── UpdateItem.cs                 le format commun d'un résultat
├── Report.cs                     le rapport texte
├── Scanners/
│   ├── ScanEngine.cs             lance les 3 étapes en parallèle et rassemble les résultats
│   ├── SystemScanner.cs          modèle du PC, version de Windows, redémarrage en attente
│   ├── WindowsUpdateScanner.cs   mises à jour Windows + pilotes (API Windows Update)
│   ├── WingetScanner.cs          applications (winget)
│   ├── GpuScanner.cs             carte graphique + lien officiel
│   └── DeviceScanner.cs          périphériques en erreur
├── Installers/
│   ├── InstallEngine.cs          installe un par un et suit l'avancement
│   ├── WindowsUpdateInstaller.cs
│   └── WingetInstaller.cs
└── Ui/
    ├── Theme.cs                  couleurs clair/sombre, polices, icônes redessinées depuis la maquette
    ├── Controls.cs               boutons, cartes, tuiles, lignes de liste, barre de défilement fine…
    └── MainForm.cs               les écrans : accueil, analyse, résultat, installation, terminé, détail
```

Chaque scanner renvoie une liste de `UpdateItem` ; l'interface affiche cette liste sans savoir d'où elle vient.
Pour ajouter une vérification, il suffit d'écrire un nouveau scanner et de l'appeler dans `ScanEngine.cs`.
