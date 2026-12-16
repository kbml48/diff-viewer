# SPEC V1 — Cadrage

> Statut : cadrage (2026-12-10). Voir `VISION.md` pour les objectifs.

## Décisions actées

| Sujet | Décision |
|---|---|
| Forme | CLI + mini serveur web local (vue légère, compatible mobile) |
| Backend | .NET (ASP.NET Core minimal API), publié en exécutable unique **self-contained single-file** (Native AOT évalué plus tard) |
| Plateformes V1 | Linux x64 (dont WSL) et Windows x64 |
| Distribution V1 | **GitHub Releases uniquement** : un binaire par plateforme, checksums SHA-256 et attestation de provenance, publiés par un tag `v<version>`. Pas de script d'installation ni de gestionnaire de paquets |
| Langue | Anglais (interface web, CLI, contrat) |
| Frontend | Vite + React (SPA), build statique embarqué dans le binaire .NET |
| Accès Git | Appel du binaire `git` en sous-processus (pas de LibGit2Sharp) |
| Source du diff | Branche vs base (via `git merge-base`) |
| Branche de base | `--base`, sinon `origin/HEAD`, sinon `main`, sinon `master` ; si aucune n'existe : erreur explicite demandant `--base`. Jamais de devinette silencieuse |
| Rôle de diffview | **Outil de vérification humaine** : lecture uniquement, n'exécute aucun code du dépôt |
| Explication du diff | Traces versionnées : code + messages de commit (corps + trailers) |
| Étapes de qualité | **Hors du domaine de diffview** : exécutées en amont par l'agent. diffview **publie le contrat** et vérifie seulement sa **présence** (rapport d'exécution) |
| Fichiers à signaler | **Listes standard diffview, non configurables** : fichiers de contrôle (avertissement fort) et points critiques |
| Configuration du dépôt | `.diffview.yml` : commande de chaque étape du contrat, ou `skip` + raison |
| Volume de revue | 🟢 ≤ 200, 🟠 ≤ 400, 🔴 > 400 lignes modifiées (brutes, lockfiles exclus) |
| LLM | Aucun dans diffview |
| Exigence d'entrée | Le code qui arrive dans diffview doit être le plus production-ready possible |
| Réseau | Serveur lié **uniquement à 127.0.0.1** ; usage distant via tunnel SSH (`ssh -L`) |
| Accès distant authentifié | Reporté en V2 |

## Répartition des rôles

| Qui | Fait quoi |
|---|---|
| **Agent** (en amont) | Code, commite avec des messages explicatifs, exécute toutes les étapes du contrat (dont la revue par sous-agent), **boucle jusqu'à ce que tout soit OK**, puis écrit le rapport d'exécution |
| **diffview** | Publie le contrat ; lit Git ; vérifie la présence du rapport ; signale fichiers de contrôle et points critiques ; calcule volume / lisibilité ; affiche et rend un verdict |
| **Humain** | Relit dans diffview et décide de la PR |

Un code dont une étape n'est pas OK (build cassé, revue non satisfaite…) **n'arrive jamais dans diffview** :
l'agent doit le corriger avant. diffview est le lieu de la **vérification humaine**, pas de la correction automatique.

## Principe 1 : le code doit parler de lui-même

Toute explication qui ne voyage pas avec le code finit par se perdre. Le « pourquoi » vit dans des traces
durables et versionnées :

1. **Le code** : nommage, tests lisibles, commentaires là où l'intention n'est pas évidente.
2. **Les messages de commit** : titre + **corps expliquant le pourquoi** + trailers Git.

### Convention de commit

```
feat(api): pagination des commandes

Pagination par offset (page/pageSize) pour rester cohérent avec
les autres endpoints ; le curseur a été écarté pour cette raison.

Risk: pageSize borné à 200 côté serveur
```

- Titre : `<type>(<scope>): <résumé>` (Conventional Commits ; `(<scope>)` facultatif).
- Corps : **obligatoire sur tous les commits** ; explique le pourquoi, pas le quoi.
- Trailer `Risk:` — risque ou point d'attention pour le relecteur ; cite le chemin du fichier concerné.

### Contrôles de lisibilité (calculés par diffview, chacun fait échouer `check`)

Appliqués à chaque commit de la branche (`<base>..HEAD`, commits de merge exclus) :

| Règle | Détail |
|---|---|
| Format du titre | `<type>(<scope>): <résumé>` ; `type` ∈ `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `perf`, `build`, `ci` |
| Résumé non vague | ≥ 3 mots, et le résumé n'est pas (à la casse près) dans la liste noire : `fix`, `fixes`, `wip`, `update`, `updates`, `changes`, `misc`, `cleanup`, `tmp`, `test` |
| Corps présent | au moins une ligne non vide hors trailers |
| Fichiers signalés mentionnés | tout fichier de contrôle ou point critique modifié doit voir son chemin (ou son dossier parent) cité dans le message d'au moins un commit qui le touche |

## Principe 2 : diffview impose le contrat, l'agent l'exécute

Les étapes de qualité ne sont **pas du domaine de diffview** (pour le moment). Le rôle de diffview est
de **faire comprendre au dépôt qu'il doit les respecter**, puis de constater qu'elles ont été déclarées faites.

### Le contrat diffview

Étapes à exécuter par l'agent **avant** d'arriver dans diffview, toutes sur le **même commit** (le HEAD final) :

| Étape | Rôle | Peut être `skip` |
|---|---|---|
| `format` | Vérification du formatage | oui |
| `build` | Compilation / construction | oui |
| `static-analysis` | Lint / analyse statique | oui |
| `test` | Tests automatisés | oui |
| `security-scan` | Audit dépendances / secrets | oui |
| `code-review` | Revue par un **sous-agent** sans le contexte de l'implémentation | **non** |

Règles du contrat :
- Chaque étape doit être **OK** ; sinon l'agent corrige et recommence.
- Toute correction crée un nouveau commit → **toutes** les étapes sont rejouées sur ce commit.
- Le sous-agent de revue ne voit que le diff, le code et les commits : il vérifie aussi que le code parle de lui-même.
- Une étape non applicable est déclarée `skip` **uniquement dans la configuration du dépôt**
  (lue depuis la base), avec une raison obligatoire. Ex. `build: { skip: "Python, pas de compilation" }`.
  L'agent ne peut pas décider seul de sauter une étape. `code-review` n'est jamais `skip`.

### Comment diffview fait connaître le contrat

- `diffview init` :
  - crée la configuration diffview du dépôt (commande de chaque étape, ou `skip` + raison) ;
  - écrit le contrat dans `AGENTS.md` / `CLAUDE.md` : étapes, ordre, boucle de correction,
    convention de commit, format et emplacement du rapport.
- `diffview report --schema` : publie le JSON Schema du rapport.
- `diffview report --template` : squelette pré-rempli (SHA, base, étapes attendues) pour l'agent.
- La configuration est **toujours lue depuis la branche de base** (l'agent ne peut pas modifier
  les règles qui le contrôlent).

### Rapport d'exécution

Déclaration de l'agent : « toutes les étapes du contrat ont été exécutées et sont OK sur ce commit ».

- **Emplacement** : `<git-common-dir>/diffview/<sha>.json` (soit `.git/diffview/…`). Non versionné. Compatible worktrees.
- **Format** : JSON validé par le schéma publié par diffview. Contenu minimal :

```json
{
  "diffview": 1,
  "sha": "3f2c1a9e…",
  "base": "main",
  "agent": "opencode",
  "steps": [
    { "name": "format",          "status": "ok" },
    { "name": "build",           "status": "ok" },
    { "name": "static-analysis", "status": "ok" },
    { "name": "test",            "status": "ok" },
    { "name": "security-scan",   "status": "ok" },
    { "name": "code-review",     "status": "ok", "summary": "Aucun point bloquant ; 2 remarques mineures traitées." }
  ]
}
```

- Champs informatifs optionnels par étape (`command`, `durationMs`, `log`, `summary`) : affichés, **non analysés**.

### Vérification de présence par diffview

diffview n'analyse **pas** le contenu des étapes (pas de lecture de SARIF, JUnit, constats de revue).
Il vérifie uniquement :

| Contrôle | Si non conforme |
|---|---|
| Rapport présent pour le SHA de `HEAD` | bandeau « contrat non respecté » → échec |
| JSON conforme au schéma | idem |
| Toutes les étapes du contrat présentes avec `status: ok` (sauf `skip` déclaré dans la config de base) | idem |

Le rapport reste une **déclaration** de l'agent ; une vérification indépendante (CI, ré-exécution isolée)
est une piste ultérieure.

## Fichiers à signaler — norme diffview

diffview ne bloque aucune écriture : il **détecte en lisant le diff** et **attire l'attention de l'humain**
sur des fichiers qui risquent de passer inaperçus parmi les autres.
Listes standard, identiques pour tous les dépôts, non configurables.

**Fichiers de contrôle** — ceux qui permettent de modifier les règles du jeu.
Avertissement **fort**, affiché en tout premier ; n'échoue pas `check` :
- configuration diffview (`.diffview.yml`) ;
- instructions des agents : `AGENTS.md`, `CLAUDE.md`, `.opencode/`, `.claude/` ;
- CI/CD : `.github/workflows/`, `.gitlab-ci.yml`, … ;
- hooks Git : `.husky/`, `.githooks/`, … ;
- secrets : `.env*`, `*.pem`, `*.key`, … .

**Points critiques** — fichiers sensibles. Signalés en tête de revue ; n'échouent pas `check` :
- dépendances : manifestes et lockfiles ;
- conteneurs / infra : `Dockerfile`, `docker-compose*`, `infra/`, … ;
- scripts de build : `Makefile`, `scripts/`, … ;
- binaires, gros fichiers.

## Volume de revue

Lignes ajoutées + supprimées, **brutes** (renommages purs non comptés, nativement détectés par Git),
**à l'exception des lockfiles** : ce sont des fichiers générés par les gestionnaires de dépendances, sans lien
avec le domaine, qui ne se relisent pas ligne à ligne.

- Lockfiles exclus du volume — liste standard diffview, non configurable : `package-lock.json`,
  `npm-shrinkwrap.json`, `pnpm-lock.yaml`, `yarn.lock`, `bun.lock`, `packages.lock.json`, `Cargo.lock`,
  `poetry.lock`, `uv.lock`, `Pipfile.lock`, `go.sum`, `composer.lock`, `Gemfile.lock`.
- Ils restent **signalés comme points critiques** (dépendances) : visibles pour l'humain, sans peser sur le verdict.
- Pas d'autre exclusion en V1 (code généré, tests : voir « Hors périmètre »).

| Verdict | Seuil |
|---|---|
| 🟢 revue confortable | ≤ 200 |
| 🟠 revue difficile | ≤ 400 |
| 🔴 trop volumineux | > 400 → échec |

Indicateurs complémentaires : nombre de fichiers, dispersion (dossiers de premier niveau touchés),
mélange de natures de changement. En 🟠/🔴 : suggestion de découpage (par commit ou groupe de fichiers).

## Verdict et `diffview check`

| Constat | Effet sur `check` |
|---|---|
| Configuration `.diffview.yml` de la base invalide (dont étape encore `TODO`) | ❌ échec |
| Contrat non respecté (rapport absent, périmé, invalide ou incomplet) | ❌ échec |
| Volume 🔴 | ❌ échec |
| Avertissement de lisibilité | ❌ échec |
| Fichier de contrôle modifié | 🚨 avertissement fort, n'échoue pas |
| Point critique | ⚠️ signalé, n'échoue pas |
| Volume 🟠 | ⚠️ signalé, n'échoue pas |

## Périmètre fonctionnel V1

1. **Vue du diff** : fichiers, navigation par fichier/hunk, diff unifié (split optionnel), vue mobile légère.
2. **Vue des commits** : titre, corps, trailers ; lien commit ↔ fichiers touchés.
3. **Contrat** : publication (`init`, schéma, template) et vérification de présence du rapport ; affichage des étapes (ok / skip + raison).
4. **Fichiers à signaler** : fichiers de contrôle (avertissement fort) et points critiques.
5. **Volume** : verdict 🟢/🟠/🔴 et suggestions de découpage.
6. **Lisibilité** : contrôles sur les messages de commit.

## Interface CLI

| Commande | Rôle |
|---|---|
| `diffview [branche] [--base <ref>] [--port <n>] [--no-open]` | Branche courante vs base auto-détectée ; lance le serveur local et ouvre la vue |
| `diffview summary [branche] [--json]` | Synthèse texte/JSON sans serveur |
| `diffview check [branche]` | Verdict ; code retour ≠ 0 selon le tableau ci-dessus |
| `diffview report --template [branche]` | Squelette de rapport pré-rempli pour l'agent |
| `diffview report --schema` | Affiche le JSON Schema du rapport |
| `diffview init` | Crée la configuration diffview et écrit le contrat dans `AGENTS.md` / `CLAUDE.md` |

## Hors périmètre V1 / pistes ultérieures

- Vérification du contenu des étapes (SARIF, JUnit, constats de revue) et vérification indépendante (CI, ré-exécution isolée)
- Accès réseau authentifié
- Périmètre par tâche (chemins autorisés pour une branche donnée)
- Reconnaissance des tests et du code généré (`.gitattributes` `linguist-generated`, motifs de chemins) : volume net, contrôle « code modifié sans test »
- Détection/affichage des ADR modifiés dans la branche

## `diffview init`

- Crée `.diffview.yml` (modèle : `templates/diffview.yml`) s'il n'existe pas. diffview ne connaît pas
  le langage du dépôt : chaque étape y vaut `TODO`. Tant qu'une étape vaut `TODO`, la configuration est
  invalide et `check` échoue (ex. `.diffview.yml: step 'build' is not configured`) ; l'humain renseigne
  la vraie commande ou `skip` + raison. Rien de faux ne passe en silence.
- Écrit le contrat complet (modèle : `templates/agents-contract.md`) dans **`AGENTS.md`**, entre les balises
  `<!-- diffview:contract:begin -->` / `<!-- diffview:contract:end -->` : crée le fichier si besoin,
  remplace la section si elle existe déjà, ne touche jamais au reste du fichier.
- Ajoute dans **`CLAUDE.md`** une seule ligne de renvoi vers `AGENTS.md` (une seule source de vérité).

## Écrans de la vue web

Une seule page, qui ne calcule rien : verdict, sévérités et constats viennent de `/api/summary`.

- **Bandeau** : branche vs base, verdict, volume.
- **Alertes**, par sévérité : fichiers de contrôle en premier (style fort), puis échecs (contrat, lisibilité,
  volume 🔴, configuration), puis points critiques et volume 🟠. Les constats informatifs n'y figurent pas.
- **À gauche, la liste des fichiers** (statut, lignes ajoutées et supprimées), fichiers signalés en tête.
- **Au centre, les onglets Diff | Commits | Contrat** ; diff unifié par défaut, avec bascule vers le split.
- **Mobile (< 768 px)** : mêmes onglets, sélecteur de fichier à la place de la liste, diff unifié seulement.
