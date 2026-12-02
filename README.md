<p align="center">
  <img src="docs/images/logo.png" width="96" alt="Logo de Quai PDF">
</p>

<h1 align="center">Quai PDF</h1>

<p align="center">
  <b>Lire et retoucher vos PDF, simplement, dans une vraie application Windows.</b><br>
  Un lecteur et éditeur de PDF de base, gratuit, pensé pour Windows 11. De la même famille que <a href="https://github.com/memton80/quai-ssh">Quai</a>.
</p>

<p align="center">
  <a href="https://github.com/memton80/quai-pdf/releases/latest"><b>Télécharger Quai PDF pour Windows</b></a>
  · Gratuit · Sans compte · Sans publicité
</p>

![Quai PDF : les vignettes à gauche, la page à droite ; la première page vient d'être pivotée](docs/images/document.png)

## Ce que fait Quai PDF

- **Plusieurs documents.** Chaque PDF s'ouvre dans son onglet, en haut de la fenêtre, comme dans le Bloc-notes de Windows 11.
- **Lire.** Les pages défilent, avec le zoom (`Ctrl+molette`, `Ctrl+Plus`, `Ctrl+Moins`, curseur de la barre d'état) et l'ajustement à la largeur. Les liens (sommaire, renvois, adresses web) se suivent d'un clic. À gauche, un volet au choix : les vignettes des pages, le plan du document (ses chapitres), les résultats de la recherche ou les propriétés.
- **Écrire sur le PDF.** Bouton **Texte**, un clic sur la page, tapez : une zone de texte que Chrome, Edge, Firefox et Acrobat affichent à l'identique. Celles ajoutées avec Firefox, Chrome ou Edge se modifient, se déplacent et se suppriment aussi dans Quai PDF.
- **Surligner, souligner, barrer.** Bouton **Surligner**, balayez le texte : il est surligné comme au marqueur, ou souligné, ou barré, dans la couleur choisie. Un clic sur une marque puis `Suppr` la retire.
- **Annoter.** Bouton **Note** : un « post-it » sur la page, lisible dans Acrobat, Chrome, Edge et Firefox.
- **Rechercher.** `Ctrl+F`, un mot, `Entrée` : toutes les occurrences, sans se soucier des majuscules ni des accents, et `F3` pour passer à la suivante.
- **Lire les scans.** « Reconnaître le texte » : le texte des pages scannées devient cherchable et copiable, reconnu par Windows, sur votre ordinateur.
- **Copier du texte.** Sélectionnez à la souris comme sur une page web (double-clic pour un mot, `Ctrl+A` pour tout), puis `Ctrl+C`.

![Un mot sélectionné à la souris, prêt à être copié](docs/images/texte.png)

- **Remettre les pages d'aplomb.** Une page scannée à l'envers ou couchée : pivotez-la (`Ctrl+R`).
- **Réorganiser.** Faites glisser les vignettes pour changer l'ordre, ou utilisez « Monter » / « Descendre ».
- **Faire le tri.** Supprimez les pages inutiles (`Suppr` dans les vignettes) : elles disparaissent vraiment du fichier, signets et liens compris.
- **Assembler.** Insérez les pages d'un ou plusieurs autres PDF après la page en cours (`Ctrl+I`).
- **Extraire.** Enregistrez quelques pages dans un nouveau PDF (`Ctrl+E`).
- **Remplir les formulaires.** Volet **Formulaire** : textes, cases, listes ; la valeur s'affiche partout, impression comprise.
- **Signer.** Posez votre signature scannée (ou un logo) sur la page, transparence comprise.
- **Protéger.** Une copie protégée par mot de passe (AES-256), ou, avec le mot de passe, une copie libre.
- **Imprimer.** `Ctrl+P` : la boîte d'impression de Windows, chaque page ajustée à la feuille.
- **Renseigner.** Titre, auteur, sujet, mots-clés (`Ctrl+D`).
- **Changer d'avis.** Annuler (`Ctrl+Z`) et rétablir (`Ctrl+Y`) : rien n'est écrit sur le disque avant « Enregistrer ».

## Une vraie application, rien de caché

Quai PDF est une application Windows native (WinUI 3) : **aucune page web, aucun navigateur embarqué**. Les pages sont dessinées et leur texte est lu par [PDFium](https://pdfium.googlesource.com/pdfium/) (le moteur PDF de Chrome) ; les modifications sont faites par [PDFsharp](https://github.com/empira/PDFsharp), une bibliothèque libre éprouvée. Rien n'est réinventé.

- Les documents protégés par un mot de passe s'ouvrent en **lecture seule** : leur protection n'est jamais retirée sans que vous le sachiez. Le mot de passe n'est jamais enregistré.
- **Aucune publicité, aucun pistage, aucun compte à créer.** Quai PDF ne parle qu'à GitHub, pour savoir s'il existe une nouvelle version (désactivable).

![Quai PDF en thème sombre : les pages restent blanches, comme le papier](docs/images/sombre.png)

## Toujours à jour, en un clic

Comme [Quai](https://github.com/memton80/quai-ssh) : quand une nouvelle version sort, un bandeau la propose. Un clic sur **Mettre à jour** la télécharge, vérifie qu'elle est bien celle publiée, l'installe, puis Quai PDF redémarre tout seul et rouvre vos documents (il propose d'abord d'enregistrer vos modifications).

## Installer Quai PDF

1. Téléchargez **`QuaiPdf-Setup-x64.exe`** depuis la [dernière version](https://github.com/memton80/quai-pdf/releases/latest) (ou `QuaiPdf-Setup-arm64.exe` pour un PC Snapdragon / ARM).
2. Lancez-le : pas besoin d'être administrateur, tout est inclus.
3. C'est prêt : Quai PDF est dans le menu Démarrer, et dans « Ouvrir avec » pour vos fichiers PDF.

> Au premier lancement, Windows peut afficher « Windows a protégé votre ordinateur » : Quai PDF est un projet indépendant et ses fichiers ne sont pas encore signés. Cliquez sur **Informations complémentaires**, puis **Exécuter quand même**.

Fonctionne sur Windows 10 et Windows 11. Une version portable (zip, sans installation) est aussi proposée.

## En savoir plus

- [Le guide](docs/GUIDE.md) : toutes les fonctions, les raccourcis clavier, où sont vos données, les limites actuelles.
- [Pour les développeurs](docs/DEVELOPPEMENT.md) : organisation du code, tests, compilation, publication.
- Une idée, un bug ? [Ouvrez un ticket](https://github.com/memton80/quai-pdf/issues).

Quai PDF est gratuit et open source, sous licence MIT.
