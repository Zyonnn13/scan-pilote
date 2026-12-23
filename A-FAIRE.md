# À faire

État au 9 décembre 2026 : v1.8.0 publiée, nouveau logo commité (pas encore publié). La fenêtre principale est réécrite en WPF (branche `wpf`, pas encore envoyée sur GitHub).

## 1. Passage à WPF avec animations (en cours)

Décidé le 8 décembre, précisé le 9 : WPF « pur », sans Lottie ni bibliothèque en plus. L'app reste en .NET Framework 4.8 (rien à installer chez la personne), un seul petit exe (~900 Ko), toujours compilé par le `csc` fourni avec Windows (pas besoin du SDK). Les écrans sont écrits en C# seulement (les styles en XAML lu au démarrage).

Fait :
- Fenêtre principale en WPF (`src/Wpf`) : tous les écrans (accueil, tutoriel, analyse, résultat, choix, installation, terminé, détail, paramètres, jour et heure, signaler un problème, PC géré, installation de winget).
- Les 5 animations de la maquette : analyse (loupe qui parcourt l'écran, reflet sur la barre, coches qui apparaissent), fin (rond qui grossit, coche qui se dessine, confettis, note qui monte), installation (grande jauge, coches avec rebond, croix grise calme en cas d'échec), passage d'un écran à l'autre (glissement, morceaux l'un après l'autre, surbrillance qui glisse dans la barre de gauche), petits gestes (survol et appui des boutons, liste qui se déplie, anneau de la note).
- Animations coupées si Windows les coupe (« Effets d'animation ») ; pas de confettis ni de dégradés en contraste élevé.
- `build.ps1`, `test.ps1` et `tools/ui-preview` compilent avec WPF ; anciens écrans WinForms supprimés.
- Vérifié sur captures : clair, sombre, contraste élevé, texte à 150 %, anglais.

Reste :
1. **Installateur et écran de lancement** (`InstallerForm`, `SplashForm`) : encore en WinForms. Les passer en WPF, puis supprimer les contrôles WinForms restants (`src/Ui/Controls.cs`, partie WinForms de `src/Ui/Visuals.cs`).
2. **Essayer en vrai** : vraie analyse, vraie installation (relance en administrateur, compte standard), écran à 150 % puis passage sur un autre écran, lecteur d'écran (Narrateur), clavier seul.
3. **Refaire les anciennes captures** (`captures/0-…` à `8-…`) avec le nouveau look. Les dessins du tutoriel et les captures `app-…` sont à jour.
4. **Vérifier la mise à jour automatique** depuis la 1.8 : l'ancienne version doit télécharger et lancer la nouvelle sans souci (même signature).
5. **Publier en 2.0**, avec un « Quoi de neuf » qui présente le nouveau look.

## 2. Façon de travailler

Décidé le 10 décembre : une issue, une branche (`corrige/12-…`, `ajout/15-…`) et une pull request par changement. Voir CONTRIBUTING.md.

## 3. Diffusion (gratuit)

- **SignPath Foundation** : faire signer l'exe gratuitement (projet open source) pour enlever l'écran bleu « Windows a protégé votre ordinateur ». Demande à faire au nom du propriétaire du dépôt. La licence (GPL v3) est prête.
- En attendant : montrer dans le tutoriel quoi cliquer sur l'écran SmartScreen (« Informations complémentaires » → « Exécuter quand même »).
- Page de présentation sur GitHub Pages.
- Catalogue winget (`winget install PCTiptop`), facultatif.

## 4. Idées en attente (pas encore choisies)

- Pilotes Intel via l'outil officiel d'Intel (DSA).
- Barre latérale repliable, écran de détail plus aéré.
