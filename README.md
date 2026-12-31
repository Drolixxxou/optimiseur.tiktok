<p align="center"><img src="captures/icone.png" width="104" alt="Icône d'optimiseur.tiktok"></p>
<h1 align="center">optimiseur.tiktok</h1>
<p align="center">Prépare tes vidéos pour TikTok, gratuitement et sur ton PC.</p>

<p align="center">
  <a href="https://github.com/Drolixxxou/optimiseur.tiktok/releases/latest/download/optimiseur.tiktok-installation.exe"><img src="https://img.shields.io/badge/T%C3%A9l%C3%A9charger%20pour%20Windows-0B0B0C?style=for-the-badge" height="44" alt="Télécharger pour Windows"></a>
</p>
<p align="center"><sub>Windows 10 et 11 · 64 bits · sans compte, sans filigrane, sans limite</sub></p>

<p align="center"><img src="captures/termine.png" width="640" alt="L'application après une conversion : la vidéo est prête"></p>

## En trois gestes

1. **Dépose** une ou plusieurs vidéos.
2. **Choisis** la qualité. Standard convient dans la plupart des cas.
3. **Clique** sur Optimiser, puis publie le fichier « optimisée ».

Tout se passe sur ton PC : aucune vidéo n'est envoyée en ligne.

## Installation

<p align="center"><img src="captures/installation.png" width="560" alt="L'installateur : un petit bonhomme porte l'application jusqu'au bout de la barre"></p>

1. [Télécharge l'installateur](https://github.com/Drolixxxou/optimiseur.tiktok/releases/latest/download/optimiseur.tiktok-installation.exe).
2. Ouvre-le et clique sur **Installer**. Le bonhomme s'occupe du reste.

> [!NOTE]
> Windows peut afficher « Windows a protégé votre ordinateur », car l'application n'est pas signée. Clique sur **Informations complémentaires**, puis **Exécuter quand même**.

## Tes vidéos, bien rangées

L'application crée le dossier `optimizer.tiktok` dans tes Vidéos, avec un dossier par conversion :

```
Vidéos
└── optimizer.tiktok
    └── ma vidéo
        ├── non optimisée.mov
        └── optimisée.mp4
```

Ta vidéo d'origine reste aussi à sa place : elle est copiée, jamais déplacée.

## Les qualités

| Qualité | Débit | Pour quoi |
| --- | --- | --- |
| **Standard** | 20 Mb/s | Le réglage conseillé |
| **Haute** | 35 Mb/s | Beaucoup de mouvement ou de détails, fichier plus lourd |
| **Légère** | 12 Mb/s | Envoi plus rapide, fichier plus petit |

<details>
<summary><b>Ce que fait la conversion, en détail</b></summary>

- Vidéo en H.264, avec la même résolution et le même nombre d'images par seconde, jusqu'en 4K et 120 images par seconde.
- Une image complète toutes les 2 secondes, sans images B.
- Son en AAC 128 kb/s, présent sur deux pistes. La seconde a une description de canaux particulière.
- Vidéos HDR converties en couleurs standard.
- La carte graphique est utilisée quand c'est possible, sinon le processeur.

TikTok recompresse toutes les vidéos à sa façon : le résultat final dépend aussi de lui et n'est pas garanti.

</details>

<details>
<summary><b>Désinstaller</b></summary>

Paramètres Windows › Applications › Applications installées › **optimiseur.tiktok** › Désinstaller. Tes vidéos ne sont pas supprimées.

</details>

<details>
<summary><b>Fabriquer l'application soi-même</b></summary>

`source/compiler.ps1` fabrique l'application avec le compilateur fourni avec Windows. Place ensuite `ffmpeg.exe` dans un dossier `outils` à côté d'elle. `source/installateur.ps1` fabrique l'installateur.

</details>

---

<p align="center"><sub>Utilise <a href="https://ffmpeg.org">FFmpeg</a>, sous licence GPL v3. Projet indépendant, sans lien avec TikTok.</sub></p>
