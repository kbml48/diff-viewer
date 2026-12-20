---
name: Étape
about: Une tâche réalisable en une session, une PR (≤ 200 lignes modifiées)
title: "[<code>] <résumé>"
---

<!--
Une session d'agent sans mémoire doit trouver ici tout ce dont elle a besoin.
Garder le début des titres de section : `/next-task` lit `## Dépendances`, `scripts/design-ready` lit le
design, de `## Aujourd'hui` à `## Taille estimée`, écrit par `/design` et validé par l'humain avant le
label `spec: prêt` (AGENTS.md). Chaque fait à un seul endroit ; ailleurs, renvoyer à son numéro.
-->

## Objectif

<!-- Le résultat attendu, en une ou deux phrases. Ex. : « Un design que l'humain comprend sans effort. » -->

## Contexte

<!-- Références seulement : issue parente, documents, code concerné. Ex. : « Parente : #12. Code : `scripts/x`. » -->

## Contenu

<!-- Ce que l'étape livre. Ex. : « - Le nouveau modèle `step.md`. » -->

## Hors contenu

<!-- Ce qui est exclu, à traiter ailleurs. Ex. : « - La migration des anciennes issues. » -->

## Dépendances

<!-- `#<numéro>` ou code de tâche (`E<n>` = l'issue dont le titre commence par `[E<n>]`), séparés par des virgules ; `Aucune` sinon. -->

## Aujourd'hui

<!-- Sans code : *Notions* (les termes nécessaires), *Comment ça marche*, *Le problème* (un cas concret et pourquoi il compte). -->

## Ce qui change

<!-- Scénarios `S<n>` : « Aujourd'hui : … / Après : … → INV-<n> ». Ex. : « - **S1** : tu ouvres une issue. Après : … → INV-2 » -->

## Décisions

<!-- `D<n>` : options, choix, pourquoi, conséquence. Ex. : « - **D1 — Format.** Options : … Choix : … Pourquoi : … » -->

## Palier 1 : système

<!-- Les blocs du système touchés, un schéma, ou une phrase quand un seul bloc change. Ex. : « - **CLI** [modifié] : … » -->

## Palier 2 : composants

<!-- Fichier, une phrase, [action], ⚠️ **critique** et sa raison (carte de criticité d'ARCHITECTURE.md), → P3-<n>. « Aucun composant critique » sinon. -->

## Palier 3 : méthodes

<!-- `P3-<n>` méthode ou bloc [action], « Aujourd'hui : … → Après : … » sans code. Les tests des invariants y figurent. -->

## Invariants

<!-- Une ligne par invariant : INV-<n> : <énoncé> — test : `<test cité au palier 3>`, ou « — test : manuel (<preuve>) ». -->

## Taille estimée

<!-- Lignes modifiées, lockfiles exclus : ≤ 200 visé, > 400 interdit (découper l'issue). Ex. : « ~150 lignes : script ~50, tests ~100. » -->
