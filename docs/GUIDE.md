# Guide de Quai PDF

## Ouvrir des documents

Chaque document s'ouvre dans son **onglet**, en haut de la fenêtre (comme dans le Bloc-notes ou l'Explorateur).

- Bouton **Ouvrir** (`Ctrl+O`), le **+** à droite des onglets (`Ctrl+T`), ou glissez un ou plusieurs PDF dans la fenêtre depuis l'Explorateur.
- Clic droit sur un PDF dans l'Explorateur, **Ouvrir avec**, **Quai PDF** : si Quai PDF est déjà ouvert, le PDF arrive dans un nouvel onglet de la fenêtre existante (une seule fenêtre de Quai PDF).
- Un fichier déjà ouvert n'est pas ouvert deux fois : son onglet est affiché.
- Un document protégé par un mot de passe le demande à l'ouverture. Le mot de passe n'est jamais enregistré.

| Onglets | Comment |
|---|---|
| Onglet suivant / précédent | `Ctrl+Tab` / `Ctrl+Maj+Tab`, ou `Ctrl+Pg.Suiv` / `Ctrl+Pg.Préc` |
| Fermer l'onglet | la croix de l'onglet, `Ctrl+W` ou `Ctrl+F4` |
| Changer l'ordre | faites glisser l'onglet |

Fermer le dernier onglet ramène à l'accueil, qui liste les **documents récents** : un clic rouvre un document **à la page où vous l'aviez laissé** (c'est aussi le cas quand vous le rouvrez autrement). **Effacer la liste** la vide ; le réglage **Documents récents** l'arrête tout à fait. La fenêtre se rouvre à la place et à la taille où vous l'aviez laissée.

Un point à côté du nom d'un onglet signale des modifications non enregistrées.

## Lire

| Action | Comment |
|---|---|
| Page suivante / précédente | flèches de la barre d'état (en bas), molette, `Pg.Suiv` / `Pg.Préc` |
| Aller à une page | tapez son numéro dans la barre d'état |
| Zoom avant / arrière | `Ctrl+Plus` / `Ctrl+Moins`, `Ctrl+molette`, curseur ou menu du zoom de la barre d'état |
| Taille réelle | `Ctrl+0` |
| Ajuster à la largeur | bouton à gauche du curseur du zoom, ou menu du zoom |
| Page entière | menu du zoom : la page affichée tient tout entière à l'écran |
| Deux pages côte à côte | menu du zoom : les pages par deux, comme un livre ouvert (le zoom s'ajuste à la largeur ; il revient en repassant à une page) |
| Plein écran | `F11`, ou menu du zoom ; `F11` ou `Échap` pour revenir |

Un clic sur un **lien** le suit : un renvoi ou une entrée de sommaire montre la page visée ; un lien web ou une adresse de courriel s'ouvre dans votre navigateur ou votre messagerie, après confirmation (Quai PDF affiche l'adresse avant de l'ouvrir). Les adresses écrites en clair dans le texte (« https://… », « www.… ») sont aussi des liens. Un PDF ne peut jamais lancer un programme ni ouvrir un fichier de votre ordinateur. Pour sélectionner le texte d'un lien, appuyez dessus puis faites glisser.

La barre d'état rappelle aussi l'état du document : **Enregistré**, **Modifié, pas encore enregistré** ou **Lecture seule**.

## Volets

Le rail d'icônes, à gauche, ouvre un volet ; un second clic sur la même icône le referme.

| Volet | Contenu |
|---|---|
| **Pages** | vignettes des pages : sélection, glisser-déposer pour changer l'ordre |
| **Plan** | signets du document (chapitres) ; un clic montre la page |
| **Recherche** | occurrences du texte cherché, avec un extrait ; un clic montre la page |
| **Propriétés** | titre, auteur, sujet, mots-clés, nombre de pages, taille, emplacement, droits de modification et de copie ; **Modifier les propriétés…** (`Ctrl+D`) |
| **Formulaire** | les champs à remplir du document (voir plus bas) |

## Rechercher

Tapez un mot ou une expression dans le champ **Rechercher**, en haut à droite (`Ctrl+F`), puis `Entrée`. Les majuscules et les accents ne comptent pas (« ecole » trouve « École »), et une expression coupée en fin de ligne est trouvée. L'occurrence montrée est sélectionnée : `Ctrl+C` la copie.

| Action | Comment |
|---|---|
| Résultat suivant | `F3`, ou `Entrée` de nouveau dans le champ |
| Résultat précédent | `Maj+F3` |

Une page scannée (une simple image) n'a pas de texte : la recherche ne la voit pas, tant que son texte n'a pas été reconnu (voir plus bas). Après une modification (pages pivotées, supprimées, déplacées…), la recherche est relancée d'elle-même.

## Reconnaître le texte des pages scannées (OCR)

**Plus**, **Reconnaître le texte des pages scannées (OCR)** : Windows lit le texte des pages qui n'en ont pas (toutes, ou les pages sélectionnées si vous en avez choisi plusieurs), puis Quai PDF l'ajoute aux pages en texte invisible, comme Acrobat. L'image de la page ne change pas, mais son texte se cherche, se sélectionne et se copie ensuite, ici comme dans tout autre lecteur. La barre d'état montre l'avancement (**Annuler** pour arrêter) ; `Ctrl+Z` retire le texte ajouté, et rien n'est écrit avant **Enregistrer**.

La reconnaissance se fait sur votre ordinateur, sans connexion, dans les langues installées dans Windows (Paramètres, Heure et langue, Langue et région). Les caractères en dehors de l'alphabet latin occidental sont gardés comme « ? ».

## Sélectionner et copier du texte

| Action | Comment |
|---|---|
| Sélectionner | appuyez sur le texte et faites glisser (les pages défilent si vous sortez de la zone de lecture) |
| Un mot | double-clic |
| Étendre la sélection | `Maj+clic` |
| Tout le document | `Ctrl+A`, ou clic droit, **Tout sélectionner** |
| Copier | `Ctrl+C`, ou clic droit, **Copier** |
| Effacer la sélection | un clic ailleurs, ou `Échap` |

Une page scannée (une simple image) n'a pas de texte à sélectionner, tant que son texte n'a pas été reconnu (OCR). Si l'auteur du document a interdit la copie de son texte, Quai PDF le respecte et le dit.

## Modifier

La vignette de la page affichée est sélectionnée (barre de couleur à sa gauche) et suit le défilement. Les modifications s'appliquent aux **pages sélectionnées dans les vignettes** : la page affichée, ou plusieurs pages choisies avec `Ctrl+clic` / `Maj+clic` (une sélection de plusieurs pages reste en place quand les pages défilent). `Échap` dans les vignettes vide la sélection.

| Action | Comment |
|---|---|
| Pivoter à droite / à gauche | `Ctrl+R` / `Ctrl+Maj+R` |
| Changer l'ordre | faites glisser les vignettes, ou **Monter** / **Descendre** |
| Supprimer | `Suppr` dans les vignettes, ou **Supprimer** (une page au moins doit rester) ; les signets et les liens qui menaient à une page supprimée disparaissent avec elle |
| Insérer les pages d'autres PDF | `Ctrl+I` : elles arrivent après la page en cours, avec leurs signets |
| Extraire des pages dans un nouveau PDF | `Ctrl+E` (les signets de ces pages suivent) |
| Insérer une page blanche | **Plus**, **Insérer une page blanche** : après la page en cours, de la même taille |
| Diviser en fichiers d'une page | **Plus**, **Diviser en fichiers d'une page…**, puis un dossier : « nom - page 01.pdf », « nom - page 02.pdf »… |
| Exporter une page en image | **Plus**, **Exporter la page en image…** : un PNG net à l'impression (150 points par pouce) |
| Propriétés (titre, auteur…) | `Ctrl+D` |
| Annuler / rétablir | `Ctrl+Z` / `Ctrl+Y` (30 étapes) |
| Imprimer | `Ctrl+P`, ou **Plus**, **Imprimer…** : imprimante, pages (toutes, page actuelle, plages) et copies dans la boîte d'impression de Windows ; chaque page est ajustée à la feuille et tournée si besoin |
| Enregistrer / enregistrer sous | `Ctrl+S` / `Ctrl+Maj+S`, ou le bouton **Enregistrer** et sa flèche (sur un document en lecture seule, **Enregistrer** en fait une copie) |
| Fermer l'onglet | `Ctrl+W` |

Les commandes de pages les plus courantes (**Pivoter**, **Supprimer**) sont dans la barre ; les autres (**Monter**, **Descendre**, **Insérer**, **Extraire**, **Page blanche**, **Diviser**, **Exporter en image**, **Propriétés**…) dans le menu **Plus**.

Une page supprimée, ou laissée de côté par **Extraire**, ne reste jamais cachée dans le fichier enregistré : même quand un signet, un lien ou un champ de formulaire la désignait, son contenu n'y est plus.

Rien n'est écrit sur le disque avant **Enregistrer**. Un point à côté du nom de l'onglet signale des modifications non enregistrées ; Quai PDF les propose à l'enregistrement, document par document, avant de fermer un onglet ou la fenêtre.

## Zones de texte

Pour écrire sur un PDF (remarque, réponse, correction), comme dans Firefox, Chrome, Edge ou Acrobat :

| Action | Comment |
|---|---|
| Ajouter une zone de texte | bouton **Texte**, puis un clic sur la page ; tapez (`Entrée` va à la ligne), puis cliquez ailleurs ou `Ctrl+Entrée` |
| Modifier le texte | double-clic sur la zone (ou un clic avec l'outil **Texte**, ou `Entrée` sur la zone sélectionnée) |
| Déplacer | faites glisser la zone |
| Supprimer | sélectionnez-la d'un clic, puis `Suppr` (ou videz son texte) |
| Taille et couleur | bouton à droite de **Texte** : pour les prochaines zones et pour la zone sélectionnée |
| Abandonner la saisie | `Échap` |
| Quitter l'outil **Texte** | `Échap`, ou un clic sur **Texte** |

Les zones de texte ajoutées dans Firefox, Chrome, Edge ou Acrobat se modifient, se déplacent et se suppriment de la même façon. Chaque changement s'annule avec `Ctrl+Z`, et rien n'est écrit sur le disque avant **Enregistrer**.

Ce que Quai PDF respecte : une zone que son auteur a verrouillée ne bouge pas (ou son texte ne change pas, selon le verrou) ; une zone avec une flèche de rappel (Acrobat) s'affiche telle quelle mais ne se modifie pas ici. Le texte est toujours gardé tel que tapé, et s'affiche partout en Helvetica : les caractères que cette police ne connaît pas (alphabets non latins, symboles rares) y apparaissent comme « ? », bien que le texte exact soit enregistré.

## Surligner, souligner, barrer

Comme au marqueur ou au stylo sur du papier. Ce sont des annotations, que Chrome, Edge, Firefox et Acrobat affichent à l'identique.

| Action | Comment |
|---|---|
| Choisir : surligner, souligner ou barrer | bouton à droite de l'outil (pastille de couleur) : la sorte, puis la couleur ; le bouton de l'outil prend le nom choisi |
| Marquer en balayant | bouton **Surligner** (ou **Souligner**, **Barrer**), puis balayez le texte à la souris : il est marqué dès que vous relâchez |
| Marquer du texte déjà sélectionné | clic droit, **Surligner** (ou **Souligner**, **Barrer**) |
| Couleur | claires pour surligner (jaune, vert, bleu, rose, orange : le texte reste lisible), franches pour les traits (noir, rouge, bleu, vert, orange) ; pour les prochaines marques et pour celle qui est sélectionnée |
| Sélectionner une marque | un clic dessus (contour affiché) |
| Supprimer | sélectionnez-la, puis `Suppr` (ou clic droit, **Supprimer le surlignage ou le trait**) |
| Quitter l'outil | `Échap`, ou un clic sur l'outil |

Les soulignements ondulés d'Acrobat se recolorent et se suppriment de la même façon. Chaque marque s'annule avec `Ctrl+Z`, et rien n'est écrit sur le disque avant **Enregistrer**.

## Remplir un formulaire

Le volet **Formulaire** (rail de gauche) liste les champs du document : zones de texte, cases à cocher, listes, boutons radio. Remplissez-les là : chaque valeur est écrite dans le document dès que vous quittez le champ (ou cochez, ou choisissez), et le champ concerné est montré sur sa page. La valeur apparaît sur la page, à l'identique dans Chrome, Edge, Acrobat et à l'impression.

`Ctrl+Z` annule la dernière valeur, et rien n'est écrit sur le disque avant **Enregistrer**. Les champs que l'auteur a figés, les signatures et les champs « mot de passe » ne se remplissent pas ici.

## Notes

Le « post-it » d'Acrobat : une petite feuille jaune posée sur la page, qui garde un commentaire. Chrome, Edge, Firefox et Acrobat les affichent aussi.

| Action | Comment |
|---|---|
| Poser une note | bouton **Note**, puis un clic sur la page ; tapez le texte (`Entrée` va à la ligne), puis **Enregistrer** |
| Lire, modifier | un clic sur la note (sans outil choisi) |
| Supprimer | un clic sur la note, puis **Supprimer la note** (ou videz son texte) |
| Quitter l'outil **Note** | `Échap`, ou un clic sur **Note** |

Les notes ajoutées dans Acrobat, Edge ou Firefox s'ouvrent de la même façon ; celles que leur auteur a verrouillées, et toutes celles d'un document en lecture seule, se lisent sans se modifier.

## Mises à jour

Quand une nouvelle version est publiée, un bandeau l'annonce en haut de la fenêtre. **Mettre à jour** :

1. télécharge l'installateur (bouton **Annuler** pendant le téléchargement) et vérifie son empreinte SHA-256 : un fichier qui ne correspond pas à celui publié est supprimé sans être exécuté ;
2. si des documents ont des modifications non enregistrées, propose de les enregistrer (**Annuler** : la mise à jour attend, déjà téléchargée) ;
3. ferme Quai PDF, installe la nouvelle version sans rien demander, puis relance Quai PDF, qui rouvre vos documents, chacun dans son onglet.

Avec la version portable (zip), le bouton ouvre la page de la version sur GitHub.

## Signature ou image

**Plus**, **Signature ou image…** : choisissez une image (votre signature scannée, un logo : PNG, JPEG, BMP, GIF), puis tracez son cadre sur la page à la souris ; un simple clic la pose à une taille par défaut. L'image garde ses proportions et sa transparence (une signature sur fond transparent ne cache pas la page). `Échap` abandonne.

Un clic sur une image posée la sélectionne ; `Suppr` (ou clic droit, **Supprimer l'image**) la retire. Elle s'affiche et s'imprime dans Chrome, Edge et Acrobat. C'est une image de signature, pas une signature électronique à certificat.

## Mot de passe

| Action | Comment |
|---|---|
| Protéger un PDF par mot de passe | **Plus**, **Protéger par mot de passe…** : tapez deux fois le mot de passe (au moins 4 caractères), puis choisissez où enregistrer la **copie protégée** (chiffrement AES-256). Le document ouvert ne change pas. Gardez bien le mot de passe : il ne peut pas être retrouvé. |
| Retirer la protection | sur un document protégé, **Plus**, **Enregistrer une copie sans mot de passe…** : Quai PDF essaie le mot de passe donné à l'ouverture, sinon demande celui du propriétaire du document, puis enregistre une copie libre et propose de l'ouvrir. |

## Lecture seule

Certains documents s'affichent sans pouvoir être modifiés (un bandeau l'indique) :

- **document protégé** par un mot de passe, ou dont l'auteur a interdit la modification : Quai PDF ne retire jamais une protection ;
- **structure que Quai PDF ne sait pas réécrire sans risque** : le document reste lisible, et « Enregistrer sous » en fait une copie identique.

## Vos données

- Réglages : `%LOCALAPPDATA%\QuaiPdf\settings.json` (thème, volet latéral, position de la fenêtre).
- Documents récents : `%LOCALAPPDATA%\QuaiPdf\recent.json` (chemin des dix derniers documents et page où chacun a été laissé), sur cet ordinateur seulement ; effacé quand le réglage **Documents récents** est coupé.
- Journaux : `%LOCALAPPDATA%\QuaiPdf\logs` (7 jours). Ils contiennent les noms des fichiers ouverts, jamais leur contenu ni de mot de passe.
- Au démarrage, Quai PDF demande à GitHub le numéro de la dernière version publiée (rien sur vous ni sur vos documents). Désactivable dans les **Réglages**. C'est sa seule connexion.
- Installateur d'une mise à jour : `%LOCALAPPDATA%\QuaiPdf\updates`, effacé au démarrage suivant.

## Limites actuelles

Quai PDF est un lecteur / éditeur **de base**. Pas encore d'autres annotations que les zones de texte, les notes, le surlignage, le soulignement et le texte barré (dessin, formes…), de signature électronique à certificat ni de modification du texte des pages.
