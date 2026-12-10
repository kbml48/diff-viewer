# VISION
- **Objectif** : Construire un outil léger, rapide et sécurisé pour comprendre, tester et vérifier le code généré par n'importe quel agent IA avant la PR (y compris à distance via SSH/VPN).
- **Principes non négociables** :
  1. Plug-and-play (agnostique de l'agent : basé sur Git, hooks et exécution isolée).
  2. Incrémental et rapide (cache, diffs ciblés, vue légère mobile).
  3. Sécurisé par défaut (isolation d'exécution, protection des chemins sensibles).
- **Hors périmètre V1** : Multi-agents autonomes lourds, UI complexe, fonctionnalités non essentielles à la compréhension/vérification.
