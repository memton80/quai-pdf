namespace QuaiPdf.Core.Models;

public enum AppTheme
{
    /// <summary>Suit le thème de Windows.</summary>
    System,
    Light,
    Dark,
}

/// <summary>Volets à gauche du document, ouverts par le rail d'icônes.</summary>
public enum SidePanel
{
    /// <summary>Vignettes des pages (sélection, glisser-déposer).</summary>
    Pages,

    /// <summary>Plan du document (signets).</summary>
    Outline,

    /// <summary>Résultats de la recherche dans le texte.</summary>
    Search,

    /// <summary>Propriétés du document et du fichier.</summary>
    Properties,

    /// <summary>Champs du formulaire à remplir.</summary>
    Form,
}

/// <summary>Position et taille de la fenêtre (pixels de l'écran), rétablies au lancement suivant.</summary>
public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized)
{
    public const int MinWidth = 400;
    public const int MinHeight = 300;

    /// <summary>Placement plausible (fichier modifié à la main, écran débranché…) ; sinon on garde la taille par défaut.</summary>
    public bool IsUsable => Width is >= MinWidth and <= 32_768 && Height is >= MinHeight and <= 32_768
        && Math.Abs((long)X) <= 65_536 && Math.Abs((long)Y) <= 65_536;
}

/// <summary>Réglages de l'application (fichier <c>settings.json</c>).</summary>
public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>
    /// Volet latéral ouvert à gauche du document (nom historique : le volet n'avait que les vignettes).
    /// </summary>
    public bool ShowThumbnails { get; set; } = true;

    /// <summary>Dernier volet choisi dans le rail : celui des nouveaux onglets.</summary>
    public SidePanel SidePanel { get; set; } = SidePanel.Pages;

    /// <summary>Au démarrage, demander à GitHub si une version plus récente est publiée (comme Quai).</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Garder la liste des documents récents (accueil) et la page où chacun a été laissé.</summary>
    public bool RememberRecentFiles { get; set; } = true;

    /// <summary>Dernière position de la fenêtre principale, ou <c>null</c>.</summary>
    public WindowPlacement? Window { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    /// <summary>Ramène les valeurs dans leurs bornes (fichier modifié à la main, ancienne version…).</summary>
    public void Normalize()
    {
        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.System;
        }

        if (!Enum.IsDefined(SidePanel))
        {
            SidePanel = SidePanel.Pages;
        }

        if (Window is { IsUsable: false })
        {
            Window = null;
        }
    }
}
