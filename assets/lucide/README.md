# Lucide - ressources Lumintra

Selection de neuf SVG officiels, sans installation de la bibliotheque Lucide.
Les SVG et le fichier LICENSE sont conserves sans modification.

- Depot officiel : https://github.com/lucide-icons/lucide
- Commit source : `66d8f9fc394b8530377e5f6112f0b8908ba01280`
- Revision fixe : https://github.com/lucide-icons/lucide/commit/66d8f9fc394b8530377e5f6112f0b8908ba01280

## Fichiers et URL sources immuables

Les noms locaux sont relatifs a ce dossier.

| Fichier local | URL source |
| --- | --- |
| sun.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/sun.svg |
| moon.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/moon.svg |
| refresh-cw.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/refresh-cw.svg |
| power.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/power.svg |
| rotate-cw.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/rotate-cw.svg |
| monitor.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/monitor.svg |
| settings-2.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/settings-2.svg |
| check.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/check.svg |
| x.svg | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/icons/x.svg |
| LICENSE | https://raw.githubusercontent.com/lucide-icons/lucide/66d8f9fc394b8530377e5f6112f0b8908ba01280/LICENSE |

## Licence

Le fichier [LICENSE](LICENSE) est le texte officiel integral de cette revision :
licence ISC de Lucide et mentions de licence MIT pour les icones derivees de
Feather. Dans cette selection, `check`, `monitor`, `moon`, `power` et `x` figurent
dans la liste Feather du fichier officiel. Conserver ce fichier lors de la
redistribution des ressources.

## Primitives pour le renderer WPF

Inventaire extrait du XML des neuf fichiers a la revision ci-dessus.
Les commandes sont sensibles a la casse : majuscules absolues, minuscules
relatives. Un tiret indique l'absence de chemin.

| Fichier | Elements de dessin | Commandes path explicites |
| --- | --- | --- |
| sun.svg | circle, path | M, m, h, v |
| moon.svg | path | M, a, c |
| refresh-cw.svg | path | M, L, H, a, h, v |
| power.svg | path | M, a, v |
| rotate-cw.svg | path | M, L, a, c, h, v |
| monitor.svg | line, rect | - |
| settings-2.svg | circle, path | M, H, h |
| check.svg | path | M, l |
| x.svg | path | M, m |

Attributs geometriques necessaires :

- `path` : `d` ; union des commandes explicites : `M m L l H h v a c`.
- `circle` : `cx`, `cy`, `r`.
- `line` : `x1`, `y1`, `x2`, `y2`.
- `rect` : `x`, `y`, `width`, `height`, `rx`. Pour `monitor.svg`, `rx="2"`
	et `ry` absent : le rayon vertical prend aussi la valeur 2 selon SVG.

Racine commune : `xmlns="http://www.w3.org/2000/svg"`, `width="24"`,
`height="24"`, `viewBox="0 0 24 24"`, `fill="none"`,
`stroke="currentColor"`, `stroke-width="2"`, `stroke-linecap="round"`,
`stroke-linejoin="round"`. Ces proprietes de dessin sont heritees par les
primitives. Le renderer doit fournir la couleur de `currentColor`, conserver
les extremites et jointures arrondies, et mettre a l'echelle le repere 24 x 24.

Points de parsing necessaires pour les chemins originaux :

- Paires supplementaires apres `M` ou `m` : segments `L` ou `l` implicites,
	notamment dans `sun.svg`, `check.svg` et `x.svg`.
- Repetition des parametres sans repeter la commande, notamment les arcs
	`a` consecutifs de `refresh-cw.svg`.
- Decimales sans zero initial et nombres consecutifs sans espace lorsque
	le signe ou le point decimal les separe, par exemple `1-12.77.04` dans
	`power.svg`. Parser les nombres avec la culture invariante.
- `a` : arcs elliptiques avec les indicateurs large-arc et sweep ;
	`c` : courbes de Bezier cubiques relatives.

Aucun `g`, `transform`, `polyline`, `polygon`, `ellipse`, `defs`, `use`,
style CSS, gradient ou clip n'est utilise dans cette selection. Aucune
commande de fermeture `Z` ou `z` n'est presente.

## Verification

Les neuf SVG ont ete charges avec un parseur XML. Les octets des neuf SVG
et de LICENSE ont ete compares aux contenus Base64 retournes par l'API
GitHub `contents` au commit fixe : correspondance exacte des dix fichiers.
Les fichiers sources n'ont ete ni reformates ni normalises.