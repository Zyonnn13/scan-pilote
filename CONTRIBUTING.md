# Participer à Scan Pilotes

Merci de vouloir aider ! Toutes les idées sont les bienvenues, en français ou en anglais.

## Comment ça marche

1. **Une issue d'abord.** Un bug ou une idée : [ouvrez une issue](https://github.com/Zyonnn13/scan-pilote/issues/new/choose). On se met d'accord avant de coder.
2. **Une branche par issue**, créée depuis `main`, avec le numéro de l'issue :
   - `corrige/12-texte-coupe` pour un bug,
   - `ajout/15-nouvel-ecran` pour une nouveauté,
   - `doc/18-lisezmoi` pour la documentation.
3. **Une pull request** vers `main`, avec « Closes #12 » dans la description (l'issue se fermera toute seule). Les personnes extérieures travaillent dans leur copie (fork) du dépôt.
4. Les tests doivent passer, puis **@Zyonnn13 relit et décide**. Personne n'envoie de code directement sur `main`.

## Règles du code

- **C# 5 et .NET Framework 4.8** : le code se compile avec le `csc` fourni avec Windows (pas de `$"..."`, ni de `?.`). Aucune bibliothèque en plus.
- **Simple** : l'app s'adresse à des gens qui n'y connaissent rien. Un écran, une question.
- **Deux langues** : chaque texte affiché passe par `L.T("…")` (en français, au « vous ») et a sa traduction dans `src/Services/Lang.En.cs`. Un test le vérifie.
- **Accessible** : utilisable au clavier, lisible en clair, en sombre, en contraste élevé et à 150 %.
- **Prudent** : rien ne doit pouvoir abîmer le PC de quelqu'un. Tout ce qui s'exécute en administrateur est relu avec une attention particulière.

## Avant d'envoyer

```powershell
.\build.ps1
.\test.ps1
.\tools\ui-preview\preview.ps1 detail dark
```

Ajoutez un test pour la logique (`tests/Tests.cs`), et une capture si un écran change. Ne joignez jamais de fichier `.exe` ni de clé.

En proposant du code, vous acceptez qu'il soit publié sous la [licence GPL v3](LICENSE) du projet.
